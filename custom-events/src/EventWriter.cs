using System.Text;
using System.Text.RegularExpressions;

namespace Unwritten;

public sealed class EventWriter
{
    private const int MaxLookups = 5, MaxFixes = 6, MaxTries = 2;

    private readonly List<string> talk = [];
    private readonly CancellationTokenSource cancel = new();
    private readonly string rules = EventProtocol.WriterRules.Replace("[TYPES]", EventReference.TypeList) + Protocol.ToKnowRulesFor(GameMaster.Current.ToKnow);
    private readonly Draft draft;
    private Task<AiReply> asking;
    private Exchange asked;
    private Task<Built> finished;
    private Task<Built> building;
    private RehearsalRun rehearsal;
    private int lookups, fixes, failures;
    private Access used;
    private bool sent, clicked;
    private Action next;
    private int waitUntil;
    private string waitWhy;

    public string Key { get; }
    public string Source { get; private set; } = "";
    public bool Threat { get; private set; }
    public string Problem
    {
        get;
        private set
        {
            field = value;
            if (asked != null) asked.Problem = value;
        }
    }
    public bool AwaitsClick { get; private set; }
    public string Status => AwaitsClick ? "waiting for you to send a request" : next != null ? "waiting: " + waitWhy : rehearsal != null ? "in rehearsal" : fixes > 0 ? "being corrected" : "being written";

    public EventWriter(Draft draft, Map map)
    {
        this.draft = draft;
        talk.Add($"=== IDEA ===\n{draft.title}: {draft.idea}\n\n=== WHO TELLS THE STORY (only for the voice of the letters) ===\n{GameMaster.Current.Personality}\n\n{Report(map)}{Briefing.ToKnow(GameMaster.Current)}\n=== YOUR TURN ===\nLook things up or send the code. {Briefing.Language}");
        (next, waitWhy) = (Begin, "about to start");
        Key = EventBuilder.KeyOf(draft);
        if (EventBuilder.Finished(Key) is not var (source, threat)) return;
        (Source, Threat) = (source, threat);
        finished = EventBuilder.Build(source);
    }

    private static string Report(Map map)
    {
        var text = new StringBuilder();
        Briefing.Colonies(text, map);
        text.Append(Briefing.Safely("THREATS", () => Briefing.HowHard(map))).Append('\n');
        Briefing.People(text);
        Briefing.Part(text, "FACTIONS (goodwill from -100 to 100, and what they could come for now)", Briefing.Factions(map), 2000, 100, Settings.Current.factionsListed);
        return text.ToString();
    }

    private void Begin()
    {
        if (draft.tries >= MaxTries) Problem = "it was interrupted too often";
        else if (RehearsalRun.Refusal(Path.GetTempPath()) is { } never) Problem = never;
        else if (RehearsalRun.EnoughMemory(out string memory)) Send();
        else Wait(memory, Begin);
    }

    private void Rehearse()
    {
        if (RehearsalRun.EnoughMemory(out string memory)) rehearsal = new RehearsalRun(Source, draft.title, draft.mapId);
        else Wait(memory, Rehearse);
    }

    private void Wait(string why, Action then)
    {
        (next, waitWhy, waitUntil) = (then, why, Now + 6 * GenDate.TicksPerHour);
        Log.Message($"[Unwritten] The custom event \"{draft.title}\" waits: {why}");
    }

    // The player may correct these or choose another service at any time. Every request has the whole talk in it, so any service can go on.
    private Access Chosen => Settings.Current.With(fixes > 0 ? CustomEventsSettings.Current.Repairing : CustomEventsSettings.Current.Writing);

    public void Click() => clicked = true;

    public void Cancel()
    {
        cancel.Cancel();
        rehearsal?.Dispose();
    }

    public bool Poll()
    {
        if (Problem != null) return true;
        try { return Step(); }
        catch (Exception e)
        {
            Log.Warning("[Unwritten] Preparing a custom event failed. " + e);
            Cancel();
            Problem = "something went wrong while preparing it";
            return true;
        }
    }

    private bool Step()
    {
        if (finished != null)
        {
            if (!finished.IsCompleted) return false;
            var built = finished.Result;
            finished = null;
            return built.Type != null && EventBuilder.Missing(built).Count == 0;
        }
        if (AwaitsClick)
        {
            if (clicked || !Settings.Current.AskFirst) Send();
        }
        else if (next != null)
        {
            if (Now < waitUntil) return false;
            var now = next;
            next = null;
            now();
        }
        else if (asking is { IsCompleted: true })
        {
            var reply = asking.Result;
            asked.Problem = reply.Error;
            asking = null;
            sent |= !reply.Unsent;
            if (!sent) draft.tries--;
            Settings.Current.Answered(used.Service, reply);
            if (reply.Answer != null) { failures = 0; Handle(reply.Answer); }
            else if (!reply.Unsent && used == Chosen && ++failures > 2) Problem = reply.Error.English;
            else Wait(reply.Error.English, Send);
        }
        else if (building is { IsCompleted: true })
        {
            var built = building.Result;
            building = null;
            List<string> problems = [.. built.Problems, .. EventBuilder.Missing(built)];
            if (built.Broken != null) Problem = built.Broken;
            else if (problems.Count > 0) SendBack("DOES NOT WORK YET", problems);
            else Rehearse();
        }
        else if (rehearsal != null && rehearsal.Poll())
        {
            var done = rehearsal;
            rehearsal = null;
            done.Dispose();
            if (done.Broken != null) Problem = done.Broken;
            else if (done.Problems.Count > 0) SendBack("PROBLEMS IN THE REHEARSAL", done.Problems);
            else
            {
                Threat = done.Threat;
                return true;
            }
        }
        return Problem != null;
    }

    private void Send()
    {
        AwaitsClick = false;
        if (Settings.Current.Missing is { } missing) { clicked = false; Wait(missing.English.TrimEnd('.'), Send); return; }
        // The other half is for planning the days, which can't wait.
        bool room = Settings.Current.CallsUsed * 2 < Settings.Current.callLimit;
        if (room && !clicked && Settings.Current.AskFirst) { AwaitsClick = true; return; }
        clicked = false;
        if (!room || !Settings.Current.TryUseCall()) { Wait("half of the request limit is used", Send); return; }
        if (!sent) draft.tries++; // Before the answer, so that a request cut off by loading or closing the game counts too.
        string[] parts = [.. talk];
        if (used != Chosen) failures = 0;
        used = Chosen;
        asked = Exchange.Start(fixes > 0 ? "Correcting a custom event" : "Writing a custom event", used, rules, EventProtocol.WriterSchema, parts, cancel.Token);
        asking = asked.Reply;
    }

    private void Handle(JsonObject answer)
    {
        string code = answer.Str("code").Trim();
        var wanted = (answer["look_up"] as JsonArray ?? []).OfType<JsonValue>().Select(value => value.TryGetValue(out string text) ? text : "").Where(text => text != "").Take(10).ToList();
        if (code == "" && wanted.Count > 0 && lookups++ < MaxLookups)
        {
            talk.Add("\n\n=== YOU LOOKED UP ===\n" + string.Join("\n", wanted.Select(query => EventReference.Look(query)))
                + (lookups == MaxLookups ? "\n\nNo more lookups now. Send the code." : $"\n\nSend the code, or look up more. You can do that {MaxLookups - lookups} more times."));
            Send();
        }
        else if (code == "") Problem = "the AI sent no code";
        else
        {
            Source = Regex.Replace(code, @"^```\w*\s*|\s*```$|^using [\w.]+;\s*$", "", RegexOptions.Multiline).Trim();
            building = EventBuilder.Build(Source);
        }
    }

    private void SendBack(string what, List<string> problems)
    {
        Log.Message($"[Unwritten] Custom event \"{draft.title}\": {what.ToLowerInvariant()}: {string.Join(" | ", problems.Take(6))}");
        if (fixes++ >= MaxFixes) { Problem = "it never got through the checks"; return; }
        string text = $"\n\n=== YOUR CODE ===\n{Source}\n\n=== {what} ===\n- {string.Join("\n- ", problems.Take(20))}";
        var types = problems.SelectMany(problem => Regex.Matches(problem, @"'(\w+)[.'(]").Select(match => match.Groups[1].Value)).Distinct().Where(name => Allowed.GameTypes.Any(full => full.EndsWith("." + name))).Take(3).ToList();
        if (types.Count > 0) text += "\n\n=== WHAT THE GAME OFFERS ===\n" + string.Join("\n", types.Select(name => EventReference.Look(name)));
        talk.Add(text + "\n\nSend the whole class again with this fixed.");
        Send();
    }
}
