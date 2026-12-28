using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;

namespace Unwritten;

public static class WebAi
{
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 16 << 20 };

    public static async Task<AiReply> Ask(Service service, string address, string key, string model, string effort, string rules, string schema, IReadOnlyList<string> talk, TimeSpan timeout, CancellationToken cancel, Action<string> heard = null)
    {
        var name = service.Name;
        // Claude reuses only what ends at a mark, GPT only what ends with a message.
        bool claude = service.Id == "openrouter" && model.Contains("anthropic/"), gpt = service.Id == "openai" || service.Id == "openrouter" && model.Contains("openai/");
        // Only for these, because some open models refuse two messages in a row from the same side. For the line breaks see Programs.Ask.
        string[] parts = claude || gpt ? [.. talk.Select(part => part.TrimEnd('\n'))] : [string.Concat(talk)];
        // Errors end up in the save file, so the key must never be in them.
        string WithoutKey(string text) => key == "" ? text : text.Replace(key, "(key)");
        string Clean(string text) => Text.Clean(WithoutKey(text), 200);
        // Ollama's default context is only 4,000 tokens on most computers, and what comes back then is often nonsense or an error.
        bool local = Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.IsLoopback;
        Phrase WithHint(Phrase problem) => local ? new("Unwritten.NextSentence", problem, new Phrase("Unwritten.SetContextLength")) : problem;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(timeout);
        try
        {
            // Not every model knows every reasoning level or JSON mode, and some refuse what they don't know. So ask again with less.
            // LM Studio knows no JSON mode, but may know the level.
            var attempts = new List<(string effort, bool json)> { (effort, true), (null, true), (effort, false), (null, false) };
            if (effort is "xhigh" or "max") attempts.Insert(1, ("high", true));
            Phrase refused = null;
            foreach (var attempt in attempts)
            {
                string system = Protocol.InText(rules, schema);
                var messages = new JsonArray(new JsonObject
                {
                    ["role"] = "system",
                    ["content"] = claude ? Marked(system, """{"type":"ephemeral","ttl":"1h"}""") : system,
                });
                foreach (string part in parts) messages.Add(new JsonObject { ["role"] = "user", ["content"] = part });
                if (claude) messages[^1]["content"] = Marked(parts[^1], """{"type":"ephemeral"}""");
                var body = new JsonObject { ["model"] = model, ["messages"] = messages };
                // The same for everybody, because each account has its own cache.
                if (service.Id == "mistral") body["prompt_cache_key"] = "unwritten";
                if (service.Id == "openrouter") body["session_id"] = "unwritten";
                if (attempt.effort != null) body["reasoning_effort"] = attempt.effort;
                if (attempt.json) body["response_format"] = new JsonObject { ["type"] = "json_object" };
                using var request = new HttpRequestMessage(HttpMethod.Post, address.TrimEnd('/') + "/chat/completions") { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
                if (key != "") request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                using var response = await Http.SendAsync(request, limit.Token);
                string text = await response.Content.ReadAsStringAsync(limit.Token);
                heard?.Invoke($"({(int)response.StatusCode}) {WithoutKey(text)}");
                if (response.IsSuccessStatusCode)
                {
                    var used = UsedIn(text, model);
                    // Ollama silently drops the start of a report that is too long. A token is 3 to 5 characters, so with more than 7 something is missing.
                    if (used?.Read > 0 && rules.Length + schema.Length + parts.Sum(part => part.Length) > 7 * used.Read) return new AiReply(null, WithHint(new("Unwritten.ReadOnlyPart", name)), Used: used);
                    var unusable = new Phrase("Unwritten.NoUsableAnswer", name);
                    return Read(text) is { } answer ? new AiReply(answer, null, Used: used) : new AiReply(null, ErrorIn(text) is { Length: > 0 } error ? new("Unwritten.NextSentence", unusable, Clean(error)) : WithHint(unusable), Used: used);
                }
                refused = new("Unwritten.WebServiceSaid", name, $"{(int)response.StatusCode}", Clean(ErrorIn(text) is { Length: > 0 } why ? why : response.ReasonPhrase ?? ""));
                if (response.StatusCode == HttpStatusCode.InternalServerError) refused = WithHint(refused);
                if (response.StatusCode is not (HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity)) break;
            }
            return new AiReply(null, refused);
        }
        catch (OperationCanceledException)
        {
            return new AiReply(null, Programs.TimedOut(name, timeout, cancel));
        }
        catch (Exception e)
        {
            return new AiReply(null, new("Unwritten.CouldNotReach", name, Clean(e.Message)));
        }
    }

    private static JsonArray Marked(string text, string how) => [new JsonObject { ["type"] = "text", ["text"] = text, ["cache_control"] = JsonNode.Parse(how) }];

    public static JsonObject Read(string output)
    {
        if (Json.Parse<JsonObject>(output) is not { } root || root.List("choices").FirstOrDefault()?["message"] is not JsonObject message) return null;
        // Mistral sends a list of parts when it has been reasoning.
        return Json.Inside(message["content"] is JsonArray ? string.Concat(message.List("content").Select(part => part.Str("text"))) : message.Str("content"));
    }

    private static Used UsedIn(string output, string model)
    {
        try { return Costs.OfWeb(Json.Parse<JsonObject>(output), model, DateTime.UtcNow); }
        catch (ArgumentException) { return null; } // A field that is there twice.
    }

    public static async Task<List<string>> Models(string address, string key) =>
        [.. (await Listed(address, key)).Select(each => each.Str("id")).Where(id => id != "").Order().Take(100)];

    public static async Task<List<JsonObject>> Listed(string address, string key)
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var request = new HttpRequestMessage(HttpMethod.Get, address.TrimEnd('/') + "/models");
            if (key != "") request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var response = await Http.SendAsync(request, limit.Token);
            var root = Json.Parse<JsonObject>(await response.Content.ReadAsStringAsync(limit.Token)) ?? [];
            // Jan also lists the models of online services, and with a local model nothing may leave the computer.
            return root.List("data").Where(each => each.Str("owned_by") != "remote").ToList();
        }
        catch (Exception) { return []; }
    }

    private static string ErrorIn(string output)
    {
        var found = Regex.Match(output, @"""(?:message|detail|error)""\s*:\s*(""(?:[^""\\]|\\.)*"")");
        return found.Success ? (string)Json.Parse<JsonValue>(found.Groups[1].Value) ?? "" : "";
    }
}
