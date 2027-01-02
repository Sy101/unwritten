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
    public Plot Plot; // Null if the old one stays.
    public StorytellerDef Teller;
    public float Feeling;
    public string Because = "";
    public Dictionary<string, string> Remarks = [];
    public IReadOnlyList<Plea> Heard = [];
    public JsonObject Answer;
    public Phrase ByBackupAi; // Null if the first AI made it.

    // A quiet day still has a reason. Taken as a plan, an empty answer would only wipe the notes.
    public bool Empty => Extra == null && Answer == null && Events.Count + Weather.Count + Rolls.Count + Cancel.Count == 0 && Reason + Notes + ChronicleAdd + ChronicleRewrite == "";
}

public sealed class Conversation
{
    private const int MaxLookupRounds = 2;
    internal const int MaxWaiting = 6;
    internal const int MomentHours = 6;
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
    private bool clicked; // Counts for everything the AI that is asked now still needs for this plan.
    private int giveUpTick;
    private (JsonObject answer, Service from, Phrase byBackupAi) first; // Read only if no correction comes, because the checks are for that moment.

    // Fixed until the next AI is asked, because the player may be changing the settings meanwhile.
    private Service service;
    private Access planning, correcting;
    private TimeSpan longest = Settings.Current.Timeout;
    private readonly List<(Service service, string model)> tried = [];
    private readonly object firstSetup = Settings.Current.Setup;
    private object setup;
    private bool over; // Another AI would not help, or must not be asked.
    private bool sent;

    private readonly List<Plea> heard = GameMaster.Current.Prayers.Next;
    private readonly List<LogLine> untold = GameMaster.Current.AwaitingLetter([.. GameMaster.Current.Plans.Select(item => item.id)]);
    private readonly string rules, schema, report;

    public Plan Result { get; private set; }
    public Phrase Problem { get; private set; }
    public bool HitLimit { get; private set; }
    public bool Unsent { get; private set; }
    public bool AwaitsClick { get; private set; }
    public bool AwaitsAnswer => waiting is { IsCompleted: false };
    public Phrase WhyBackupAi { get; private set; } // Null while the first AI is asked.
    public Service Service => service;
    public bool OtherChosen => !Settings.Current.Setup.Equals(firstSetup);
    public Phrase Asks => new("Unwritten.List", service.Label, service.NameOf(tried[^1].model));

    public Conversation(GameMaster master, Scan scan, Map map)
    {
        bool weather = !Settings.Current.leftToGame.Contains("weather");
        (this.master, this.scan, this.map, rules, schema) = (master, scan, map, Protocol.RulesFor(master.Personality, weather, Settings.Current.unusualEvents, Settings.Current.remarks, Settings.Current.remindOfQuests), Protocol.SchemaFor(weather, Settings.Current.remarks));
        master.AddOn.Offer(ref rules, ref schema);
        rules += Protocol.ToKnowRulesFor(master.ToKnow);
        if (heard.Count > 0) (rules, schema) = (rules + Protocol.AnswerRulesFor(heard.Any(plea => !plea.Direct), heard.Any(plea => plea.Direct)), Protocol.WithAnswer(schema));
        report = Briefing.Write(master, scan, map, out condensedUntil) + Briefing.ToKnow(master) + master.Prayers.Report(heard);
        talk.Add(report);
        if (!Use(Settings.Current)) return;
        clicked = scan.Clicked;
        Send();
    }

    private bool Use(Settings ai)
    {
        tried.Add(ai.Ai);
        (setup, clicked) = (ai.Setup, false);
        (service, planning) = (ai.Service, ai.With(ai.Planning));
        correcting = planning with { How = ai.Correcting };
        talk[0] = report + (service.Local ? Briefing.Reminder(master, map) : "");
        if (ai.Missing is not { } missing) return true;
        (Problem, Unsent) = (new("Unwritten.SeeSettings", missing), true);
        return false;
    }

    public void Cancel() => cancel.Cancel();
    public void Click() => clicked = true;

    public bool Poll()
    {
        if (Problem == null && !Hear()) return false;
        // The player may be in the middle of adding one or typing its model.
        if (Problem != null && !over && Settings.Current.backupAis.Count > 0 && Find.WindowStack.IsOpen<Dialog_ModSettings>())
        {
            clock.Stop();
            return false;
        }
        clock.Start();
        while (Problem != null && AskNext()) { }
        if (Problem != null && first.answer != null)
        {
            service = first.from;
            if (Read(first.answer, [], replaceBroken: true) is { Empty: false } rest)
            {
                Log.Message("[Unwritten] No correction, so only the good parts of the plan are used: " + Problem);
                rest.ByBackupAi = first.byBackupAi;
                (Problem, HitLimit, Result) = (null, false, rest);
            }
        }
        return Problem != null || Result != null;
    }

    private bool AskNext()
    {
        var next = over || OtherChosen ? null : Settings.Current.BackupAis.FirstOrDefault(each => !tried.Contains(each.Ai));
        if (next == null && WhyBackupAi == null) return false;
        var why = over ? Problem : new("Unwritten.TitleAndWhy", service.NameOf(tried[^1].model), Problem);
        if (WhyBackupAi != null) why = new("Unwritten.NextLine", WhyBackupAi, why);
        sent |= !Unsent;
        if (next == null) { (Problem, Unsent) = (why, !sent); return false; }
        (WhyBackupAi, Problem, Unsent, asked) = (why, null, false, null);
        if (Use(next)) SendNext();
        return true;
    }

    private bool Hear()
    {
        if (AwaitsClick)
        {
            var late = Left ? OtherService : !clicked && Now > giveUpTick ? new Phrase("Unwritten.NotSentInTime") : null;
            if (late == null && Settings.Current.AskFirst && !clicked) return false;
            AwaitsClick = false;
            clock.Start();
            if (late != null) (Problem, Unsent, over) = (late, true, true);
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
        return Problem != null || Result != null;
    }

    private static Phrase OtherService => new("Unwritten.OtherService");

    // The player may have left it because of the risk or the cost.
    private bool Left => OtherChosen || WhyBackupAi != null && !Settings.Current.BackupAis.Any(each => each.Setup.Equals(setup));

    private void SendNext()
    {
        if (Left) { (Problem, Unsent, over) = (OtherService, true, true); return; }
        AwaitsClick = Settings.Current.AskFirst && !clicked;
        if (!AwaitsClick) { Send(); return; }
        clock.Stop();
        giveUpTick = Now + MaxTicksForClick;
    }

    private void Send()
    {
        // For all AIs together, so a slow one can't make the player wait longer for each backup.
        if (clock.Elapsed > 2.5 * longest) { (Problem, over) = (new("Unwritten.TookTooLong"), true); return; }
        if (planning.How.timeout > longest) longest = planning.How.timeout;
        if (!Settings.Current.TryUseCall()) { (Problem, HitLimit, over) = (GameMaster.LimitText, true, true); return; }
        asked = Exchange.Start(corrected ? "Correcting a plan" : lookupRounds > 0 ? "Planning, after a lookup" : "Planning",
            corrected ? correcting : planning, rules, schema, [.. talk], cancel.Token);
        waiting = asked.Reply;
    }

    private void Handle(JsonObject answer)
    {
        var lookups = answer.List("lookups").Take(4).ToList();
        if (lookups.Count > 0 && !answer.List("events").Any())
        {
            if (lookupRounds == MaxLookupRounds) { Problem = new("Unwritten.KeptAsking"); return; }
            lookupRounds++;
            talk.Add("\n\n=== YOU ASKED, HERE ARE THE RESULTS ===" + string.Concat(lookups.Select(lookup => "\n" + Briefing.Lookup(lookup, master, scan)))
                + (lookupRounds == MaxLookupRounds ? "\n\nNo more lookups now. Answer with a plan." : "\n\nAnswer with a plan, or look up more."));
            SendNext();
            return;
        }

        var errors = new List<string>();
        var plan = Read(answer, errors, corrected);
        if (WhyBackupAi != null) plan.ByBackupAi = new("Unwritten.ByOtherAi", Asks, WhyBackupAi);
        if (errors.Count > 0 && !corrected)
        {
            corrected = true;
            first = (answer, service, plan.ByBackupAi);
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
            Plot = Plot.Read(answer, master.Plot),
            ChronicleAdd = answer.Said("chronicle_add", 400),
            ChronicleRewrite = answer.Said("chronicle_rewrite", 2000, lines: true),
            CondensedUntil = condensedUntil,
            Asked = askedAt,
            Teller = teller,
            Remarks = Briefing.Safely("the remarks", () => Unwritten.Remarks.Read(answer)) ?? [],
            Cancel = (answer["cancel"] as JsonArray ?? []).Select(node => Json.Num(node) is { } id && id == (int)id ? (int)id : -1)
                .Where(id => !master.Plans.Any(item => item.id == id && item.promised)).ToHashSet(),
        };

        var rares = master.RareTicks(map, plan.Cancel);
        var kept = master.Plans.Where(item => !plan.Cancel.Contains(item.id)).ToList();
        bool worldMoves = kept.Any(item => Steps.MovesWorld(item.steps));
        var keptSteps = kept.SelectMany(item => Json.Array(item.steps).OfType<JsonObject>()).ToList();
        var (swayed, claimed) = (Steps.Swayed(keptSteps).ToHashSet(), Steps.Claims(keptSteps).ToHashSet());
        kept.RemoveAll(item => item.rollKey != "");
        int waiting = kept.Count;
        var planned = kept.SelectMany(item => Steps.Times(Json.Array(item.steps), item.tick)).ToList();
        int number = 0;
        var moments = master.AwaitingLetter(plan.Cancel).Intersect(untold).ToList();
        var soon = new HashSet<LogLine>();
        foreach (var item in answer.List("events").Take(4))
        {
            Phrase title = item.Said("title", 60) is { Length: > 0 } named ? named : new Phrase("Unwritten.Event");
            var check = new Check(scan, map) { Local = service.Local, At = $"event {++number} \"{title}\"" };
            float hours = item.Num("in_hours") ?? 0;
            int tick = check.StartTick + Steps.Hours(hours), latest = tick;
            (check.Tick, check.Latest, check.Rares, check.WorldMoves, check.Swayed, check.Claimed) = (tick, latest, rares, worldMoves, swayed, claimed);
            var steps = (item["steps"] as JsonArray)?.DeepClone() as JsonArray;
            var about = moments.Where(moment => Steps.TellsOf(moment, steps)).ToList();
            if (hours <= MomentHours) soon.UnionWith(about);
            if (about.Count == 0 && waiting + plan.Events.Count >= MaxWaiting) check.Fail($"too many events are already waiting, at most {MaxWaiting}. Cancel some or leave this out");
            if (hours < 0 || hours > Horizon) check.Fail($"in_hours must be from 0 to {Horizon:0}");
            if (steps != null && Steps.Repeats(steps, tick, planned) is { Count: > 0 } repeats)
            {
                if (about.Count == 0 && Steps.OnlyTells(steps.OfType<JsonObject>().Except(repeats))) { Log.Message($"[Unwritten] Left out, because it is already planned: {title}"); continue; }
                if (replaceBroken) foreach (var step in repeats) steps.Remove(step);
                else check.Fail($"{string.Join(" and ", repeats.Select(step => step.Str("name")).Distinct())} is already planned for that time. Leave it out here, and don't announce it again");
            }
            if (steps is not { Count: > 0 }) check.Fail("has no steps");
            else Steps.CheckList(steps, check);
            if (check.Errors.Count > 0 && replaceBroken && about.Count > 0 && steps[0]["choices"] == null)
            {
                errors.AddRange(check.Errors);
                check.Errors.Clear();
                (steps, check.Steps) = ([steps[0].DeepClone()], 0);
                Steps.CheckList(steps, check);
            }
            worldMoves = check.WorldMoves;
            if (check.Errors.Count == 0)
            {
                if (about.Count > 0) steps[0]["tells_of"] = new JsonArray([.. about.Select(moment => (JsonNode)moment.text)]);
                plan.Events.Add(new PlannedEvent(title, hours, steps, item.Said("why", 200)));
                rares.AddRange(Steps.RareTicks(steps, ref tick, ref latest));
                claimed.UnionWith(Steps.Claims(steps.OfType<JsonObject>()));
                continue;
            }
            errors.AddRange(check.Errors);
            if (replaceBroken && waiting + plan.Events.Count < MaxWaiting && scan.NormalEvent() is { } normal)
                plan.Events.Add(new PlannedEvent((string)normal.LabelCap, Math.Clamp(hours, 0, Horizon), [new JsonObject { ["do"] = "event", ["name"] = normal.defName, ["target"] = "home", ["strength"] = 1 }], ""));
        }

        // Only the first plan since then is sent back for it: the player may not want such letters, and each time costs a request.
        foreach (var moment in moments.Where(moment => moment.tick >= master.JudgedUntil && !soon.Contains(moment)))
            errors.Add($"no event starts with a letter about \"{moment.text}\" that names everybody in it and comes within {MomentHours} hours. See {Briefing.MomentsTitle}");

        foreach (var entry in Settings.Current.leftToGame.Contains("weather") ? [] : answer.List("weather").Take(5))
        {
            var found = Colony.Match(entry.Str("name"), Unwritten.Rolls.PossibleWeather(map), out string hint);
            if (found != null) plan.Weather.Add(new WeatherChoice(found.defName, Math.Clamp(entry.Num("hours") ?? 12, 1, 72)));
            else if (map.weatherDecider.ForcedWeather is not { } forced || Colony.Match(entry.Str("name"), [forced], out _) == null) errors.Add($"weather: \"{entry.Said("name", 40)}\" does not fit this place and season.{hint}");
        }

        plan.Extra = master.AddOn.Read(answer, map.uniqueID);
        if (answer["feeling"] is JsonObject feeling && feeling.Said("because", 120).Trim('"', '“', '”', '„', '«', '»') is { Length: > 0 } because)
            (plan.Feeling, plan.Because) = (Math.Clamp(feeling.Num("change") ?? 0, -Attitude.MostAtOnce, Attitude.MostAtOnce), because);

        foreach (var entry in answer.List("rolls").Take(30)) ReadRoll(entry, plan, errors);
        if (heard.Count > 0) ReadAnswer(answer["answer"] as JsonObject ?? [], plan, claimed, errors);
        return plan;
    }

    private void ReadAnswer(JsonObject said, Plan plan, HashSet<string> claimed, List<string> errors)
    {
        plan.Heard = heard;
        if (said.Bool("ignore")) { plan.Answer = []; return; }
        string text = said.Said("text", 900, lines: true);
        if (text == "") { errors.Add("answer: has no text, but somebody spoke to you. Set ignore to true if you mean to ignore them"); return; }
        plan.Answer = new JsonObject { ["do"] = "letter", ["title"] = "Answer", ["text"] = text, ["choices"] = said["choices"]?.DeepClone() };
        var check = new Check(scan, map) { Local = service.Local, At = "answer", Claimed = claimed };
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
