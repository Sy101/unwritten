namespace Unwritten;

public sealed class LetterCheck(Planned item)
{
    public const int MaxTicks = GenDate.TicksPerDay / 4;

    // Every text of an event that the player can read, and how long it may be.
    private static readonly Dictionary<string, int> Longest = new() { ["title"] = 60, ["why"] = 200, ["text"] = 900, ["label"] = 120, ["if_not"] = 400, ["goal"] = 60 };

    public readonly Planned Item = item;
    private readonly Service service = Settings.Current.Service;
    private readonly CancellationTokenSource cancel = new();
    private List<string> texts;
    private Exchange asked;
    private bool clicked;

    public bool AwaitsClick => asked == null && Settings.Current.AskFirst && !clicked;
    public bool Drop { get; private set; }

    // Half of the limit stays for plans and chapters.
    public static bool Possible => Settings.Current is { checkLetters: true, Missing: null } settings && settings.CallsUsed * 2 < settings.callLimit;

    public void Cancel() => cancel.Cancel();
    public void Click() => clicked = true;

    // False once the event may come, with or without an answer.
    public bool Waits(GameMaster master, Map map)
    {
        if (service != Settings.Current.Service || Now > Item.tick + MaxTicks) Cancel();
        else if (AwaitsClick || asked is { Reply.IsCompleted: false }) return true;
        else if (asked == null) return Send(master, map);
        else
        {
            var reply = asked.Reply.Result; // Ask never throws.
            Settings.Current.Answered(service, reply);
            if (reply.Answer == null) asked.Problem = reply.Error;
            else if (!(Drop = reply.Answer.Bool("drop") && !Item.promised) && Correct(reply.Answer)) master.Decide(new("Unwritten.TextsCorrected", Item.title));
        }
        return false;
    }

    private bool Send(GameMaster master, Map map)
    {
        if (!Possible || !Settings.Current.TryUseCall()) return false;
        var whole = Whole();
        texts = Longest.Keys.SelectMany(key => Steps.Texts(whole, key)).Distinct().ToList();
        string data = $"{Briefing.ForCheck(master, map, string.Join("\n", texts))}\n\n--- THE EVENT ---\n{Steps.Summary(Json.Array(Item.steps))}{(Item.promised ? "\nThe player chose this, so it can't be dropped." : "")}"
            + $"\n\n--- ITS TEXTS (check these) ---\n{string.Join("\n", texts.Select((text, i) => $"{i + 1}: {text}"))}\n\n=== YOUR TURN ===\nList the corrections. ";
        asked = Exchange.Start("Checking an event", Settings.Current.With(Settings.Current.Correcting), Protocol.LetterCheckRules, Protocol.LetterCheckSchema, [data], cancel.Token);
        return true;
    }

    private JsonObject Whole() => new() { ["title"] = Item.title.English, ["why"] = Item.why, ["steps"] = Json.Array(Item.steps) };

    // By their words, because the steps can have changed while the AI was thinking.
    private bool Correct(JsonObject answer)
    {
        var better = new Dictionary<string, string>();
        foreach (var entry in answer.List("texts"))
            if (entry.Num("number") is { } number && number >= 1 && number <= texts.Count && texts[(int)number - 1] is var old && Text.Clean(entry.Str("corrected"), 1000, lines: old.Contains('\n')) is { Length: > 0 } text && text != old) better[old] = text;
        var whole = Whole();
        if (!Replace(whole, better)) return false;
        if (whole.Str("title") != Item.title.English) Item.title = whole.Str("title");
        (Item.why, Item.steps) = (whole.Str("why"), whole["steps"].ToJsonString());
        return true;
    }

    private static bool Replace(JsonNode node, Dictionary<string, string> better)
    {
        bool changed = false;
        if (node is JsonArray list) foreach (var each in list) changed |= Replace(each, better);
        if (node is not JsonObject step) return changed;
        foreach (string key in step.Select(each => each.Key).ToList())
            if (step[key] is not JsonValue) changed |= Replace(step[key], better);
            else if (Longest.TryGetValue(key, out int most) && better.TryGetValue(step.Str(key), out string text) && text.Length <= most) (step[key], changed) = (text, true);
        return changed;
    }
}
