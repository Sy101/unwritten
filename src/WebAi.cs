using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;

namespace Unwritten;

public static class WebAi
{
    // Two handlers, because with an IWebProxy of our own .NET no longer tries the next proxy when Windows lists several and one is down.
    private sealed class NoProxyToThisComputer() : DelegatingHandler(new HttpClientHandler())
    {
        private readonly HttpMessageInvoker direct = new(new HttpClientHandler { UseProxy = false });

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) =>
            request.RequestUri.IsLoopback ? direct.SendAsync(request, cancel) : base.SendAsync(request, cancel);
    }

    internal static readonly HttpClient Http = new(new NoProxyToThisComputer()) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 16 << 20 };

    // Best first. The names stay when a newer model of the family comes. Both hosts say that they don't train on what is sent (28 December 2026).
    private static readonly string[] FreeModels = ["~z-ai/glm-latest:free", "~recursive/flint-latest:free"];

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
        string ollama = null;
        // With a short context, what comes back is often nonsense or an error.
        bool onThisComputer = Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.IsLoopback;
        Phrase WithHint(Phrase problem) => onThisComputer && ollama == null ? new("Unwritten.NextSentence", problem, new Phrase("Unwritten.SetContextLength")) : problem;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(timeout);
        HttpRequestMessage To(string url, JsonObject body = null)
        {
            var request = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, url);
            if (body != null) request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            if (key != "") request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            return request;
        }
        try
        {
            if (service.Local) ollama = await OllamaAt(address, To, limit.Token);
            bool onOff = ollama != null && await OnlyThinksOrNot(ollama, model, To, limit.Token);
            // Not every model knows every reasoning level or JSON mode, and some refuse what they don't know. So ask again with less.
            // LM Studio knows no JSON mode, only a schema, and may know the level.
            string[] formats = service.Local ? ["json_schema", "json_object", null] : ["json_object", null];
            var attempts = formats.SelectMany(format => new[] { (effort, format), (effort: null, format) }).ToList();
            if (effort is "xhigh" or "max") attempts.Insert(1, ("high", formats[0]));
            Phrase refused = null;
            string[] free = service.Id == "openrouter" && model == Service.FreeModels ? await FreeNow(address) : [];
            bool brokeOnSchema = false;
            foreach (var attempt in attempts)
            {
                if (brokeOnSchema && attempt.format == "json_schema") continue;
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
                if (free.Length > 0)
                {
                    body["model"] = free[0];
                    if (free.Length > 1) body["models"] = new JsonArray([.. free.Skip(1)]);
                    body["provider"] = new JsonObject { ["data_collection"] = "deny" }; // Leaves out hosts that may train on it. Without it that depends on the player's account.
                }
                if (ollama != null)
                {
                    body["stream"] = false;
                    body["options"] = new JsonObject { ["num_ctx"] = OllamaContext };
                    if (attempt.effort != null) body["think"] = onOff ? true : attempt.effort;
                    if (attempt.format != null) body["format"] = attempt.format == "json_schema" ? JsonNode.Parse(schema) : "json";
                }
                else
                {
                    if (attempt.effort != null) body["reasoning_effort"] = attempt.effort;
                    if (attempt.format != null) body["response_format"] = new JsonObject { ["type"] = attempt.format };
                    if (attempt.format == "json_schema") body["response_format"]["json_schema"] = new JsonObject { ["name"] = "answer", ["strict"] = true, ["schema"] = JsonNode.Parse(schema) };
                }
                using var request = To(ollama != null ? ollama + "/api/chat" : address.TrimEnd('/') + "/chat/completions", body);
                using var response = await Http.SendAsync(request, limit.Token);
                string text = await response.Content.ReadAsStringAsync(limit.Token);
                heard?.Invoke($"({(int)response.StatusCode}) {WithoutKey(text)}");
                if (ollama != null) text = LikeTheOthers(text);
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
                // Another program may break on a schema that holds itself. Ollama's 500 is about memory, and trying again would load the model again.
                brokeOnSchema = response.StatusCode == HttpStatusCode.InternalServerError && attempt.format == "json_schema" && ollama == null;
                if (!brokeOnSchema && response.StatusCode is not (HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity)) break;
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

    private const int OllamaContext = 32768;

    // Ollama ignores a context length at the address it shares with the others, and its default is 4,096 tokens on most computers. https://docs.ollama.com/api/openai-compatibility
    // KoboldCpp and llama.cpp answer at some of Ollama's own addresses too, but not with these words.
    private static async Task<string> OllamaAt(string address, Func<string, JsonObject, HttpRequestMessage> to, CancellationToken cancel)
    {
        string root = address.TrimEnd('/');
        if (!root.EndsWith("/v1")) return null;
        root = root[..^3];
        return await Small(to(root + "/", null), cancel) == "Ollama is running" ? root : null;
    }

    // For a model without levels, Ollama's own address takes one to mean "as usual", and for some that is no thinking at all.
    private static async Task<bool> OnlyThinksOrNot(string ollama, string model, Func<string, JsonObject, HttpRequestMessage> to, CancellationToken cancel) =>
        Json.Parse<JsonObject>(await Small(to(ollama + "/api/show", new JsonObject { ["model"] = model }), cancel))?["thinking"] is JsonObject thinking
            && thinking["values"]?.ToJsonString() is { } values && values.Contains("true") && !values.Contains('"');

    private static async Task<string> Small(HttpRequestMessage request, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            using var response = await Http.SendAsync(request, limit.Token);
            return await response.Content.ReadAsStringAsync(limit.Token);
        }
        catch (Exception) when (!cancel.IsCancellationRequested) { return ""; }
        finally { request.Dispose(); }
    }

    private static string LikeTheOthers(string ollamas) => Json.Parse<JsonObject>(ollamas) is not { } root || root["message"] is not JsonObject message ? ollamas
        : new JsonObject
        {
            ["choices"] = new JsonArray(new JsonObject { ["message"] = message.DeepClone() }),
            ["usage"] = new JsonObject { ["prompt_tokens"] = root["prompt_eval_count"]?.DeepClone(), ["completion_tokens"] = root["eval_count"]?.DeepClone() },
        }.ToJsonString();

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

    // A free model can be gone tomorrow, and a name that is gone could fail the whole request.
    private static async Task<string[]> FreeNow(string address)
    {
        var listed = await Models(address, "", "?max_price=0");
        return listed.Count == 0 ? FreeModels : FreeModels.Where(listed.Contains).ToArray() is { Length: > 0 } known ? known : [Service.FreeModels];
    }

    public static bool CanBeKey(string text) => text.Length is > 0 and <= 500 && text.All(c => c is > ' ' and <= '~');

    public static async Task<List<string>> Models(string address, string key, string filter = "") =>
        [.. (await Listed(address, key, filter)).Select(each => each.Str("id")).Where(id => id != "").Order().Take(100)];

    public static async Task<List<JsonObject>> Listed(string address, string key, string filter = "")
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var request = new HttpRequestMessage(HttpMethod.Get, address.TrimEnd('/') + "/models" + filter);
            if (key != "") request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var response = await Http.SendAsync(request, limit.Token);
            var root = Json.Parse<JsonObject>(await response.Content.ReadAsStringAsync(limit.Token)) ?? [];
            // Jan also lists the models of online services, and with a local model nothing may leave the computer.
            return root.List("data").Where(each => each.Str("owned_by") != "remote").ToList();
        }
        catch (Exception) { return []; }
    }

    internal static string ErrorIn(string output)
    {
        var found = Regex.Match(output, @"""(?:message|detail|error)""\s*:\s*(""(?:[^""\\]|\\.)*"")");
        return found.Success ? (string)Json.Parse<JsonValue>(found.Groups[1].Value) ?? "" : "";
    }
}
