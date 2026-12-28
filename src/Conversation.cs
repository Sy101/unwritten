using System.Diagnostics;

namespace Unwritten;

public sealed record PlannedEvent(Phrase Title, float InHours, JsonArray Steps, string Why);
public sealed record WeatherChoice(string Name, float Hours);
public sealed record RollChoice(int Id, string Action, float Hours, JsonObject Step, string Why);

public sealed class Plan
{
    public int MapId = -1;
    public Action Extra;
    public readonly List<PlannedEvent> Events = [];
    public readonly List<WeatherChoice> Weather = [];
    public readonly List<RollChoice> Rolls = [];
    public HashSet<int> Cancel = [];
    public string Reason = "", Notes = "", ChronicleAdd = "", ChronicleRewrite = "";
    public int CondensedUntil, Asked;
    public StorytellerDef Teller;
    public float Feeling;
    public string Because = "";
    public IReadOnlyList<Plea> Heard = [];
    public JsonObject Answer;

    // A quiet day still has a reason. Taken as a plan, an empty answer would only wipe the notes.
    public bool Empty => Extra == null && Answer == null && Events.Count + Weather.Count + Rolls.Count + Cancel.Count == 0 && Reason + Notes + ChronicleAdd + ChronicleRewrite == "";
}

public sealed class Conversation
{
    private const int MaxLookupRounds = 2;
    internal const int MaxWaiting = 6;
    private const int MaxTicksForClick = GenDate.TicksPerDay / 2;

    private readonly GameMaster master;
    private readonly Scan scan;
    private readonly Map map;
    private readonly List<string> talk = [];
    private readonly CancellationTokenSource cancel = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly int condensedUntil, askedAt = Now;
    private readonly StorytellerDef teller = Find.Storyteller.def;
    private Task<AiReply> waiting;
    private Exchange asked;
    private int lookupRounds;
    private bool corrected;
    private bool clicked;
    private int giveUpTick;
    private JsonObject firstAnswer; // Read only if no correction comes, because the checks are for that moment.

    // Fixed for the whole talk, because the player may be changing the settings meanwhile.
    private readonly Service service = Settings.Current.Service;
    private readonly Phrase missing = Settings.Current.Missing;
    private readonly Access planning = Settings.Current.With(Settings.Current.Planning), correcting;
    private readonly List<Plea> heard = GameMaster.Current.Prayers.Next;
    private readonly string rules, schema;

    public Plan Result { get; private set; }
    public Phrase Problem { get; private set; }
    public bool HitLimit { get; private set; }
    public bool Unsent { get; private set; }
    public bool AwaitsClick { get; private set; }

    public Conversation(GameMaster master, Scan scan, Map map)
    {
        bool weather = !Settings.Current.leftToGame.Contains("weather");
        (this.master, this.scan, this.map, rules, schema) = (master, scan, map, Protocol.RulesFor(master.Personality, weather, Settings.Current.unusualEvents), Protocol.SchemaFor(weather));
        correcting = planning with { How = Settings.Current.Correcting };
        master.AddOn.Offer(ref rules, ref schema);
        if (heard.Count > 0) (rules, schema) = (rules + Protocol.AnswerRulesFor(heard.Any(plea => !plea.Direct), heard.Any(plea => plea.Direct)), Protocol.WithAnswer(schema));
        talk.Add(Briefing.Write(master, scan, map, out condensedUntil) + master.Prayers.Report(heard) + (service.Local ? Briefing.Reminder(master, map) : ""));
        Send();
    }

    public void Cancel() => cancel.Cancel();
    public void Click() => clicked = true;

    public bool Poll()
    {
        if (Problem != null) return true;
        if (AwaitsClick)
        {
            var over = service != Settings.Current.Service ? OtherService : !clicked && Now > giveUpTick ? new Phrase("Unwritten.NotSentInTime") : null;
            if (over == null && Settings.Current.AskFirst && !clicked) return false;
            AwaitsClick = clicked = false;
            clock.Start();
            if (over != null) (Problem, Unsent) = (over, true);
            else Send();
        }
        else if (!waiting.IsCompleted) return false;
        else try
        {
            var reply = waiting.Result;
            Settings.Current.Answered(service, reply);
            if (reply.Answer == null) (Problem, Unsent) = (reply.Error, reply.Unsent);
            else Handle(reply.Answer);
        }
        catch (Exception e)
        {
            Log.Warning("[Unwritten] Could not use the AI's answer. " + e);
            Problem = new("Unwritten.AnswerUnusable", Text.Clean(e.GetBaseException().Message, 120));
        }
        if (Problem != null) asked?.Problem = Problem;
        if (Problem != null && firstAnswer != null && Read(firstAnswer, [], replaceBroken: true) is { Empty: false } rest)
        {
            Log.Message("[Unwritten] No correction, so only the good parts of the plan are used: " + Problem);
            (Problem, HitLimit, Result) = (null, false, rest);
        }
        return Problem != null || Result != null;
    }

    private static Phrase OtherService => new("Unwritten.OtherService");

    private void SendNext()
    {
        if (service != Settings.Current.Service) { (Problem, Unsent) = (OtherService, true); return; } // The player may have left it because of the risk.
        AwaitsClick = Settings.Current.AskFirst;
        if (!AwaitsClick) { Send(); return; }
        clock.Stop();
        giveUpTick = Now + MaxTicksForClick;
    }

    private void Send()
    {
        if (clock.Elapsed > 2.5 * planning.How.timeout) { Problem = new("Unwritten.TookTooLong"); return; }
        if (missing != null) { (Problem, Unsent) = (new("Unwritten.SeeSettings", missing), true); return; }
        if (!Settings.Current.TryUseCall()) { (Problem, HitLimit) = (GameMaster.LimitText, true); return; }
        asked = Exchange.Start(corrected ? "Correcting a plan" : lookupRounds > 0 ? "Planning, after a lookup" : "Planning",
            corrected ? correcting : planning, rules, schema, [.. talk], cancel.Token);
        waiting = asked.Reply;
    }

    private void Handle(JsonObject answer)
    {
        var lookups = answer.List("lookups").Take(4).ToList();
        if (lookups.Count > 0 && !answer.List("events").Any())
        {
            if (lookupRounds++ == MaxLookupRounds) { Problem = new("Unwritten.KeptAsking"); return; }
            talk.Add("\n\n=== YOU ASKED, HERE ARE THE RESULTS ===" + string.Concat(lookups.Select(lookup => "\n" + Briefing.Lookup(lookup, master, scan)))
                + (lookupRounds == MaxLookupRounds ? "\n\nNo more lookups now. Answer with a plan." : "\n\nAnswer with a plan, or look up more."));
            SendNext();
            return;
        }

        var errors = new List<string>();
        var plan = Read(answer, errors, corrected);
        if (errors.Count > 0 && !corrected)
        {
            corrected = true;
            firstAnswer = answer;
            talk.Add($"\n\n=== YOUR PLAN ===\n{answer.ToJsonString(Json.Readable)}\n\n=== MISTAKES ===\n- {string.Join("\n- ", errors.Take(15))}"
                + "\n\nSend the whole plan again with these fixed. This is the last chance: events that are still wrong are replaced by an ordinary one.");
            SendNext();
            return;
        }
        foreach (string error in errors) Log.Message("[Unwritten] Left out of the plan: " + error);
        if (plan.Empty) Problem = new("Unwritten.EmptyPlan");
        else Result = plan;
    }

    private Plan Read(JsonObject answer, List<string> errors, bool replaceBroken)
    {
        var plan = new Plan
        {
            MapId = map.uniqueID,
            Reason = answer.Said("reason", 400),
            Notes = answer.Said("notes", GameMaster.MaxNotes, lines: true),
            ChronicleAdd = answer.Said("chronicle_add", 400),
            ChronicleRewrite = answer.Said("chronicle_rewrite", 2000, lines: true),
            CondensedUntil = condensedUntil,
            Asked = askedAt,
            Teller = teller,
            Cancel = (answer["cancel"] as JsonArray ?? []).Select(node => Json.Num(node) is { } id && id == (int)id ? (int)id : -1)
                .Where(id => !master.Plans.Any(item => item.id == id && item.promised)).ToHashSet(),
        };

        var rares = master.RareTicks(map, plan.Cancel);
        var kept = master.Plans.Where(item => !plan.Cancel.Contains(item.id)).ToList();
        bool worldMoves = kept.Any(item => Steps.MovesWorld(item.steps));
        var swayed = Steps.Swayed(kept.SelectMany(item => Json.Array(item.steps).OfType<JsonObject>())).ToHashSet();
        kept.RemoveAll(item => item.rollKey != "");
        int waiting = kept.Count;
        var planned = kept.SelectMany(item => Steps.Times(Json.Array(item.steps), item.tick)).ToList();
        int number = 0;
        foreach (var item in answer.List("events").Take(4))
        {
            Phrase title = item.Said("title", 60) is { Length: > 0 } named ? named : new Phrase("Unwritten.Event");
            var check = new Check(scan, map) { At = $"event {++number} \"{title}\"" };
            float hours = item.Num("in_hours") ?? 0;
            int tick = check.StartTick + Steps.Hours(hours), latest = tick;
            (check.Tick, check.Latest, check.Rares, check.WorldMoves, check.Swayed) = (tick, latest, rares, worldMoves, swayed);
            if (waiting + plan.Events.Count >= MaxWaiting) check.Fail($"too many events are already waiting, at most {MaxWaiting}. Cancel some or leave this out");
            if (hours < 0 || hours > Horizon) check.Fail($"in_hours must be from 0 to {Horizon:0}");
            var steps = (item["steps"] as JsonArray)?.DeepClone() as JsonArray;
            if (steps != null && Steps.Repeats(steps, tick, planned) is { Count: > 0 } repeats)
            {
                if (Steps.OnlyTells(steps.OfType<JsonObject>().Except(repeats))) { Log.Message($"[Unwritten] Left out, because it is already planned: {title}"); continue; }
                if (replaceBroken) foreach (var step in repeats) steps.Remove(step);
                else check.Fail($"{string.Join(" and ", repeats.Select(step => step.Str("name")).Distinct())} is already planned for that time. Leave it out here, and don't announce it again");
            }
            if (steps is not { Count: > 0 }) check.Fail("has no steps");
            else Steps.CheckList(steps, check);
            worldMoves = check.WorldMoves;
            if (check.Errors.Count == 0)
            {
                plan.Events.Add(new PlannedEvent(title, hours, steps, item.Said("why", 200)));
                rares.AddRange(Steps.RareTicks(steps, ref tick, ref latest));
                continue;
            }
            errors.AddRange(check.Errors);
            if (replaceBroken && waiting + plan.Events.Count < MaxWaiting && scan.NormalEvent() is { } normal)
                plan.Events.Add(new PlannedEvent((string)normal.LabelCap, Math.Clamp(hours, 0, Horizon), [new JsonObject { ["do"] = "event", ["name"] = normal.defName, ["target"] = "home", ["strength"] = 1 }], ""));
        }

        foreach (var entry in Settings.Current.leftToGame.Contains("weather") ? [] : answer.List("weather").Take(5))
        {
            var found = Colony.Match(entry.Str("name"), Unwritten.Rolls.PossibleWeather(map), out string hint);
            if (found != null) plan.Weather.Add(new WeatherChoice(found.defName, Math.Clamp(entry.Num("hours") ?? 12, 1, 72)));
            else errors.Add($"weather: \"{entry.Said("name", 40)}\" does not fit this place and season.{hint}");
        }

        plan.Extra = master.AddOn.Read(answer, map.uniqueID);
        if (answer["feeling"] is JsonObject feeling && feeling.Said("because", 120).Trim('"', '“', '”', '„', '«', '»') is { Length: > 0 } because)
            (plan.Feeling, plan.Because) = (Math.Clamp(feeling.Num("change") ?? 0, -Attitude.MostAtOnce, Attitude.MostAtOnce), because);

        foreach (var entry in answer.List("rolls").Take(30)) ReadRoll(entry, plan, errors);
        if (heard.Count > 0) ReadAnswer(answer["answer"] as JsonObject ?? [], plan, errors);
        return plan;
    }

    private void ReadAnswer(JsonObject said, Plan plan, List<string> errors)
    {
        plan.Heard = heard;
        if (said.Bool("ignore")) { plan.Answer = []; return; }
        string text = said.Said("text", 900, lines: true);
        if (text == "") { errors.Add("answer: has no text, but somebody spoke to you. Set ignore to true if you mean to ignore them"); return; }
        plan.Answer = new JsonObject { ["do"] = "letter", ["title"] = "Answer", ["text"] = text, ["choices"] = said["choices"]?.DeepClone() };
        var check = new Check(scan, map) { At = "answer" };
        Steps.CheckList([plan.Answer], check);
        if (check.Errors.Count == 0) return;
        errors.AddRange(check.Errors);
        plan.Answer.Remove("choices");
    }

    private void ReadRoll(JsonObject entry, Plan plan, List<string> errors)
    {
        var roll = master.Held.FirstOrDefault(roll => roll.id == (entry.Num("id") ?? -1));
        if (roll == null) return;
        string action = entry.Str("action");
        var step = JsonNode.Parse(roll.step) as JsonObject;
        if (action == "change")
        {
            var pawn = Colony.Person(step.Str("who"));
            var to = roll.kind != "mental_break" || pawn == null ? null : Colony.Match(entry.Str("to"), DefDatabase<MentalBreakDef>.AllDefs, out _);
            if (to == null || !Steps.BreakFits(pawn, to))
            {
                errors.Add($"roll {roll.id}: can't change to \"{entry.Said("to", 40)}\"." + (roll.kind == "mental_break" && pawn != null ? " " + Steps.PossibleBreaks(pawn) : " Only mental breaks can change."));
                return;
            }
            step["name"] = to.defName;
        }
        else if (action is not ("release" or "delay" or "drop")) { errors.Add($"roll {roll.id}: unknown action"); return; }
        plan.Rolls.Add(new RollChoice(roll.id, action, Math.Clamp(entry.Num("hours") ?? 12, 1, 48), step, entry.Said("why", 200)));
    }

    public static float Horizon => Settings.Current.planDays * 24 + 12;

    public static int Hours(int ticks) => (int)Math.Ceiling(ticks / (float)GenDate.TicksPerHour);
}
