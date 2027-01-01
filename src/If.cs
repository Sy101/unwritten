using static Unwritten.Phrase;

namespace Unwritten;

public static partial class Steps
{
    private const int MostDaysAhead = 15;

    private static IEnumerable<ThingDef> Buildings => DefDatabase<ThingDef>.AllDefs.Where(def => def.category == ThingCategory.Building && def.BuildableByPlayer);

    private static void CheckIf(JsonObject step, Check check)
    {
        int before = check.Errors.Count;
        step.Remove("until");
        if (step.Num("hours") is null or 0) step.Remove("hours");
        else Range(step, check, "hours", 1, 240, 24);
        bool waits = step["hours"] != null;
        if (waits && TimeUp(step, check.Tick, check.Latest).latest > check.StartTick + MostDaysAhead * GenDate.TicksPerDay) check.Fail($"with the delays and waits before it, this could still be waiting in {MostDaysAhead} days. Make them shorter");
        string goal = Text.Clean(step.Str("goal"), 60);
        if (goal == "" || !waits) step.Remove("goal");
        else step["goal"] = goal;
        if (!Branches(step).Any()) check.Fail("needs steps, otherwise or both");
        else if (step["goal"] != null && !(step.List("steps").Any() && step.List("otherwise").Any())) check.Fail("a goal needs both steps and otherwise, so that the player hears how it ended");

        string what = step.Str("is"), who = step.Str("who");
        switch (what)
        {
            case "healthy" or "gone":
                if (Text.Plain(who) is "random" or "") check.Fail("needs who: one person by name or #number");
                else CheckPerson(step, check, _ => true, "");
                break;
            case "joined":
                if (Colony.Anyone(who) is not [{ RaceProps.Humanlike: true } person]) check.Fail($"nobody is called \"{Text.Clean(who, 40)}\", or several are. Use #number");
                else if (person.Dead) check.Fail($"{Colony.Tag(person)} is dead");
                else step["who"] = "#" + person.thingIDNumber;
                break;
            case "has":
                Name(step, check, Items, "not an item");
                Range(step, check, "amount", 1, 100_000, 1);
                break;
            case "built":
                Name(step, check, Buildings, "not a building the player can build");
                Range(step, check, "amount", 1, 1000, 1);
                break;
            case "goodwill":
                var faction = Colony.Faction(step.Str("name"), out var problem);
                if (faction == null) check.Fail(problem.English);
                else if (!faction.CanEverGiveGoodwillRewards) check.Fail($"{CleanName(faction.Name)} never changes its mind about anyone");
                else step["name"] = faction.Name;
                Range(step, check, "amount", -100, 100, 0);
                break;
            case "calm" or "night": return;
            default: check.Fail("\"is\" must be healthy, joined, gone, has, built, goodwill, calm or night"); return;
        }
        if (waits && check.Errors.Count == before && check.Today && Holds(step, check.Map))
            check.Fail($"\"{About(step)}\" is already true{(what is "has" or "built" or "goodwill" ? $", it is {Count(step, check.Map)} now" : "")}, so there is nothing to wait for. To look later, leave hours out and put a delay step before it");
    }

    private static bool Waits(JsonObject step) => (Kind(step) == "if" && step.Num("hours") > 0) || Branches(step).Any(Waits);

    // Not Json.Num, which stops at a million.
    private static int? Until(JsonObject step) => step["until"] is JsonValue value && int.TryParse(value.ToJsonString(), out int tick) ? tick : null;

    private static (int soonest, int latest) TimeUp(JsonObject step, int tick, int latest)
    {
        if (Kind(step) != "if") return (tick, latest);
        if (Until(step) is { } until) return (Math.Max(tick, until), Math.Max(latest, until));
        int wait = Hours(step.Num("hours") ?? 0);
        return (tick + wait, latest + wait);
    }

    // One for every day, so that nothing fits in between.
    public static IEnumerable<(Rare what, int tick)> Throughout(Rare what, int from, int to)
    {
        for (int tick = from; tick < to; tick += GenDate.TicksPerDay) yield return (what, tick);
        yield return (what, to);
    }

    private static int Count(JsonObject step, Map map)
    {
        string name = step.Str("name"), what = step.Str("is");
        if (what == "goodwill") return Colony.Faction(name)?.PlayerGoodwill ?? int.MinValue;
        if (DefDatabase<ThingDef>.GetNamedSilentFail(name) is not { } def) return 0;
        return what == "has" ? Colony.Stock(map, def).Sum(thing => thing.stackCount) : map.listerBuildings.AllBuildingsColonistOfDef(def).Count;
    }

    private static bool Holds(JsonObject step, Map map)
    {
        string what = step.Str("is");
        if (what == "calm") return map.dangerWatcher.DangerRating == StoryDanger.None;
        if (what == "night") return GenLocalDate.HourInteger(map) is >= 22 or < 6; // When colonists sleep if the player changes nothing (Pawn_TimetableTracker).
        if (what is "has" or "built" or "goodwill") return Count(step, map) >= (step.Num("amount") ?? 1);
        var person = Colony.Anyone(step.Str("who")).FirstOrDefault();
        bool withUs = Recorder.IsWithUs(person);
        return what switch
        {
            "gone" => !withUs,
            "joined" => withUs && person.IsFreeNonSlaveColonist && !person.IsQuestLodger(),
            _ => withUs && !HealthAIUtility.ShouldSeekMedicalRest(person),
        };
    }

    private static string About(JsonObject step)
    {
        string about = $"{step.Str("is")} {step.Str("who")}{step.Str("name")}".Trim();
        return step.Str("is") is "has" or "built" or "goodwill" ? $"{about} {(step.Str("is") == "goodwill" ? "at least " : "x")}{step.Num("amount"):0}" : about;
    }

    private static string IfOrWait(JsonObject step)
    {
        int now = Now, left = TimeUp(step, now, now).latest - now;
        return left > 0 ? $"wait up to {Conversation.Hours(left)}h for {About(step)}" : $"if {About(step)}";
    }

    private static bool KeepsWaiting(JsonObject step, List<JsonObject> left, Scene scene)
    {
        int now = Now, until = TimeUp(step, now, now).latest;
        bool holds = Holds(step, scene.Map);
        if (!holds && now < until)
        {
            step["until"] = until;
            left.Insert(0, step);
            scene.Item.giveUpTick = until + GenDate.TicksPerDay / 2;
            scene.Master.PlanRest(scene.Item, left, Math.Min(Hours(1), until - now), retry: true);
            return true;
        }
        scene.Item.giveUpTick = now + GenDate.TicksPerDay / 2;
        scene.Master.Record($"\"{scene.Item.title}\" asked for \"{About(step)}\": {(holds ? "it was true" : "it was not")}");
        left.InsertRange(0, step.List(holds ? "steps" : "otherwise"));
        Excuse(scene.Item.title, step.Str("if_not"), left);
        return false;
    }

    // A goal is never held back for a check, because it could be missed again meanwhile, after the player has reached it.
    public static bool CheckedLater(Planned item, Map map) => Json.Array(item.steps) is [JsonObject step, ..]
        && (Kind(step) == "delay" || step["goal"] != null || (Kind(step) == "if" && Now < TimeUp(step, Now, Now).latest && !Holds(step, map)));

    private static bool StripIf(JsonObject step, Pawn gone)
    {
        bool asksForThem = Names(step.Str("who"), gone);
        string foretold = !asksForThem ? "" : step.Str("is") switch { "gone" => "steps", "joined" when !gone.Dead => "otherwise", _ => "" };
        bool changed = foretold == "" && (asksForThem || Names(step.Str("goal"), gone)) && step.Remove("goal");
        foreach (string inner in (string[])["steps", "otherwise"]) if (inner != foretold && step[inner] is JsonArray list) changed |= Strip(list, gone);
        return changed;
    }

    public static int? WaitsUntil(Planned item) => item.steps.Contains("\"until\"") && Json.Array(item.steps) is [JsonObject step, ..] ? Until(step) : null;

    public static List<string> Goals(GameMaster master) => master.Plans.Where(item => (master.Active || item.promised) && item.steps.Contains("\"goal\"") && WaitsUntil(item) != null)
        .Select(item => (goal: Json.Str((JsonObject)Json.Array(item.steps)[0], "goal"), left: WaitsUntil(item).Value - Now))
        .Where(each => each.goal != "" && each.left > 0).OrderBy(each => each.left).Select(each => $"{Colony.ForPlayer(each.goal)} ({each.left.ToStringTicksToPeriod()})").ToList();
}

public class Alert_Goal : Alert
{
    private List<string> goals = [];

    public Alert_Goal() => defaultPriority = AlertPriority.Medium;

    public override string GetLabel() => string.Join("\n", goals);

    public override TaggedString GetExplanation() => $"{GetLabel()}\n\n{Say("Unwritten.Goal.Tip")}";

    public override AlertReport GetReport()
    {
        goals = GameMaster.Current is { } master ? Steps.Goals(master) : [];
        return goals.Count > 0;
    }
}
