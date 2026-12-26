using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Unwritten;

// The player reads it in their own language. The AI, the log and the problem report get it in English.
public sealed class Phrase
{
    // From the game's language files. The tests without the game read the English file themselves.
    public static Func<string, string> EnglishOf = key => key, ShownOf = key => key, Finish = text => text;

    private readonly string key, words;
    private readonly Phrase[] parts = [];

    // Not the game's own formatter: that one works on one thread only, and writes a capital after every colon, also in an address.
    public Phrase(string key, params Phrase[] parts) => (this.key, this.parts) = (key, parts);

    private Phrase(string words, bool _) => this.words = words;

    public static implicit operator Phrase(string words) => words == null ? null : new Phrase(words, true);

    public static string Say(string key, params Phrase[] parts) => new Phrase(key, parts).Shown;

    public string English => Write(EnglishOf);

    // Only on the main thread.
    public string Shown => Finish(Text.ForPlayer(Write(ShownOf)));

    public override string ToString() => English;

    private string Write(Func<string, string> find) => key == null ? words
        : Regex.Replace(find(key), @"\{(\d+)\}", match => int.Parse(match.Groups[1].Value) is var at && at < parts.Length ? parts[at]?.Write(find) ?? "" : match.Value);

    // Empty for plain words, which are the same in every language.
    public string Saved => key == null ? "" : Node.ToJsonString(Json.Readable);

    private JsonNode Node => key == null ? words : new JsonArray([key, .. parts.Select(part => part?.Node)]);

    public static Phrase Load(string saved, string english) => Json.Array(saved) is { Count: > 0 } node && Read(node) is { key: not null, Known: true } phrase ? phrase : english ?? "";

    private bool Known => key == null || EnglishOf(key) != key && parts.All(part => part.Known);

    private static Phrase Read(JsonNode node) => node is JsonArray { Count: > 0 } array ? new Phrase(Read(array[0]).words, [.. array.Skip(1).Select(Read)]) : node is JsonValue value && value.TryGetValue(out string words) ? words : "";
}
