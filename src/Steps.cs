using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using static Unwritten.Phrase;

namespace Unwritten;

public enum Outcome { Done, Later, Failed }

public enum Rare { BigThreat, Settlement }

public sealed class Check(Scan scan, Map map)
{
    public readonly Scan Scan = scan;
    public readonly Map Map = map;
    public readonly List<string> Errors = [];
    public string At = "";
    public int Steps;
    public bool InChoice, InChance, Paid;
    public string WhyNot = "";
    public float GiftValue, PaidFor;
    public readonly int StartTick = Now;
    public int Tick = Now, Latest = Now;
    public List<(Rare what, int tick)> Rares = [];
    public (int threat, int settlement) Since = (LongAgo, LongAgo);
    public const int LongAgo = int.MaxValue / 2; // Half, so that delays can be added.
    public bool WorldMoves;
    public bool Unsure; // Behind an "if": it may come later, or not at all.
    public HashSet<string> Swayed = [];
    public HashSet<string> Claimed = [];
    public bool Local = Settings.Current.Service.Local;

    // Later steps and choices meet a changed colony, so only what comes soon has to be possible now.
    public bool Soon => !InChoice && Today;
    public bool Today => !Unsure && Tick < StartTick + GenDate.TicksPerDay;

    public void Fail(string problem) => Errors.Add($"{At}: {problem}");
}

public sealed class Scene(GameMaster master, Map map, Planned item)
{
    public readonly GameMaster Master = master;
    public readonly Map Map = map;
    public readonly Planned Item = item;
    public Phrase WaitsFor;

    public bool NoBigThreatNow(IIncidentTarget target)
    {
        if (!Catalog.NoBigThreatNow(target) && (Item.promised || !Master.TooSoon(Map))) return false;
        WaitsFor = new("Unwritten.TooCloseToThreat");
        return true;
    }

    public Outcome Fail(Phrase why)
    {
        Master.Note(new("Unwritten.EventProblem", Item.title, why));
        return Outcome.Failed;
    }
}

public static partial class Steps
{
    private const int MaxSteps = 20;
    private const int MaxDepth = 6;

    // Label is only for steps of an add-on. Those say with "threat" whether they are a big one.
    internal sealed record Block(Action<JsonObject, Check> Check, Func<JsonObject, Scene, Outcome> Run, string Label = null);

    internal static readonly Dictionary<string, Block> Blocks = new()
    {
        ["event"] = new(CheckEvent, RunEvent),
        ["quest"] = new(CheckQuest, RunQuest),
        ["letter"] = new(CheckLetter, RunLetter),
        ["items"] = new(CheckItems, RunItems),
        ["take_items"] = new(CheckTakeItems, RunTakeItems),
        ["hand_over"] = new(CheckHandOver, RunHandOver),
        ["illness"] = new(CheckIllness, RunIllness),
        ["goodwill"] = new(CheckGoodwill, RunGoodwill),
        ["relations"] = new(CheckRelations, RunRelations),
        ["settlement"] = new(CheckSettlement, RunSettlement),
        ["camp"] = new(CheckCamp, RunCamp),
        ["truce"] = new(CheckTruce, RunTruce),
        ["person"] = new(CheckNewcomer, RunNewcomer),
        ["theft"] = new(CheckTheft, RunTheft),
        ["mood"] = new(CheckMood, RunMood),
        ["weather"] = new(CheckWeather, RunWeather),
        ["end_condition"] = new(CheckEndCondition, RunEndCondition),
        ["change"] = new(CheckChange, RunChange),
        ["mental_break"] = new(CheckBreak, RunBreak),
        ["inspiration"] = new(CheckInspiration, RunInspiration),
        ["party"] = new((_, _) => { }, RunParty),
        ["prison_break"] = new((step, check) => CheckPerson(step, check, pawn => pawn.IsPrisonerOfColony && (!check.Soon || CanBreakOut(pawn)), "a prisoner who can break out"), RunPrisonBreak),
        ["slave_rebellion"] = new((step, check) => CheckPerson(step, check, pawn => pawn.IsSlaveOfColony && (!check.Soon || CanRebel(pawn)), "a slave who can rebel"), RunSlaveRebellion),
        ["social_fight"] = new(CheckFight, RunFight),
        ["breakdown"] = new((step, _) => step.Remove("name"), RunBreakdown),
        ["delay"] = new((step, check) => Range(step, check, "hours", 0.5f, 240, 6), (_, _) => Outcome.Done), // RunList handles this, chance and if.
        ["chance"] = new(CheckChance, (_, _) => Outcome.Done),
        ["if"] = new(CheckIf, (_, _) => Outcome.Done),
    };

    public static void CheckList(JsonArray steps, Check check, int depth = 0)
    {
        if (depth > MaxDepth) { check.Fail("steps are nested too deeply"); return; }
        if (depth == 0 && Most("person", steps.OfType<JsonObject>()) > 1) check.Fail("only one person may come in one event");
        if (depth == 0 && Most("change", steps.OfType<JsonObject>()) > 1) check.Fail("only one change step can happen in one event");
        if (depth == 0 && Most("theft", steps.OfType<JsonObject>()) > 1) check.Fail("only one theft can happen in one event");
        string at = check.At;
        for (int i = 0; i < steps.Count; i++)
        {
            check.At = $"{at} step {i + 1}";
            if (steps[i] is not JsonObject step) { check.Fail("not a step"); continue; }
            EventNotQuest(step);
            string kind = Kind(step);
            if (++check.Steps > MaxSteps) { check.Fail($"more than {MaxSteps} steps in one event"); break; }
            if (!Blocks.TryGetValue(kind, out var block)) { check.Fail($"unknown step \"{Text.Clean(kind, 30)}\""); continue; }
            check.At += $" ({kind})";
            block.Check(step, check);
            step.Remove("if_not");
            step.Remove("tells_of"); // Only the mod may write it.
            if (check.WhyNot != "" && kind is "event" or "quest" or "goodwill" or "relations" or "settlement" or "camp" or "truce" or "person" or "end_condition" or "change" or "theft") step["if_not"] = check.WhyNot;
            if (i < steps.Count - 1 && CanAsk(step))
                check.Fail($"a{(kind == "chance" ? " chance that can end in a" : kind == "if" ? "n if that can end in a" : "")} letter with choices must be the last step in its list. Move the later steps into the choices");
            if (kind == "delay")
            {
                int wait = Hours(step);
                (check.Tick, check.Latest, check.Since) = (check.Tick + wait, check.Latest + wait, (check.Since.threat + wait, check.Since.settlement + wait));
            }
            // Only one branch happens, so they don't count against each other. What follows has to be fine after either.
            var (tick, latest, since, inChance, unsure) = (check.Tick, check.Latest, check.Since, check.InChance, check.Unsure);
            int waits = TimeUp(step, 0, 0).latest;
            bool holds = kind == "if" && Holds(step, check.Map);
            var (first, last, least) = (int.MaxValue, latest, (threat: int.MaxValue, settlement: int.MaxValue));
            var (gifts, mostGifts, paid, leastPaid) = (check.GiftValue, check.GiftValue, check.PaidFor, check.PaidFor);
            check.InChance = true;
            foreach (string inner in BranchNames)
            {
                int sure = inner == "otherwise" ? waits : 0;
                (check.At, check.Tick, check.Latest, check.Since, check.GiftValue, check.PaidFor) = ($"{at} step {i + 1} {inner}", tick + sure, latest + waits, (since.threat + sure, since.settlement + sure), gifts, paid);
                check.Unsure = unsure || (kind == "if" && (inner == "steps" ? waits > 0 || !holds : holds));
                if (kind is "chance" or "if" && step[inner] is JsonArray list) CheckList(list, check, depth + 1);
                else step.Remove(inner);
                (first, last, least) = (Math.Min(first, check.Tick), Math.Max(last, check.Latest), (Math.Min(least.threat, check.Since.threat), Math.Min(least.settlement, check.Since.settlement)));
                (mostGifts, leastPaid) = (Math.Max(mostGifts, check.GiftValue), Math.Min(leastPaid, check.PaidFor));
            }
            (check.Tick, check.Latest, check.Since, check.InChance, check.PaidFor, check.Unsure) = (first, last, least, inChance, leastPaid, unsure || Waits(step));
            if (kind == "letter")
                foreach (var choice in step.List("choices"))
                {
                    check.At = $"{at} step {i + 1} choice \"{choice.Str("label")}\"";
                    // What the player brings on themselves may come on top of others, but not several at once.
                    var before = (check.InChoice, check.InChance, check.Paid, check.Tick, check.Latest, check.Since, check.Rares, check.WhyNot, check.PaidFor, check.Unsure);
                    string whyNot = choice.Said("if_not", 400, lines: true);
                    check.WhyNot = whyNot != "" ? whyNot : Costs(choice).Any() ? WhyNot : "";
                    (check.InChoice, check.InChance, check.Paid, check.Since, check.Rares, check.GiftValue, check.PaidFor) = (true, false, check.Paid || HasCatch(choice), (Check.LongAgo, Check.LongAgo), [], gifts, PriceWorth(choice, check.Map));
                    if (choice["steps"] is JsonArray list) CheckList(list, check, depth + 1);
                    (check.InChoice, check.InChance, check.Paid, check.Tick, check.Latest, check.Since, check.Rares, check.WhyNot, check.PaidFor, check.Unsure) = before;
                    mostGifts = Math.Max(mostGifts, check.GiftValue);
                }
            check.GiftValue = mostGifts;
        }
        check.At = at;
        CheckTrucesKept(steps, check);
    }

    public static void RunList(JsonArray steps, Scene scene)
    {
        var left = new List<JsonObject>(steps.OfType<JsonObject>());
        while (left.Count > 0)
        {
            var step = left[0];
            left.RemoveAt(0);
            string kind = Kind(step);
            if (kind == "delay")
            {
                if (left.Count > 0) scene.Master.PlanRest(scene.Item, left, Hours(step), retry: false);
                return;
            }
            if (kind == "chance")
            {
                left.InsertRange(0, step.List(Rand.Chance((step.Num("percent") ?? 50) / 100f) ? "steps" : "otherwise"));
                Excuse(scene.Item.title, step.Str("if_not"), left);
                continue;
            }
            if (kind == "if")
            {
                if (KeepsWaiting(step, left, scene)) return;
                continue;
            }
            Outcome outcome;
            scene.WaitsFor = null;
            try
            {
                outcome = Blocks.TryGetValue(kind, out var block) ? block.Run(step, scene) : Outcome.Failed;
            }
            catch (Exception e)
            {
                Log.Warning($"[Unwritten] The step \"{kind} {step.Str("name")}\" failed and was skipped. {e}");
                outcome = scene.Fail(new("Unwritten.StepBroke", $"{kind} {step.Str("name")}", Text.Clean(e.GetBaseException().Message, 100)));
            }
            if (outcome == Outcome.Later)
            {
                if (Now + Hours(1) <= scene.Item.giveUpTick)
                {
                    left.Insert(0, step);
                    scene.Master.PlanRest(scene.Item, left, Hours(1), retry: true);
                    return;
                }
                string what = Label(kind) ?? $"{kind.Replace('_', ' ')} {step.Str("name")}".Trim();
                outcome = scene.Fail(scene.WaitsFor == null ? new("Unwritten.MomentNeverCame", what) : new("Unwritten.MomentNeverCameBecause", what, scene.WaitsFor));
            }
            if (outcome == Outcome.Done && scene.Item.why != "")
            {
                scene.Master.Decide(new("Unwritten.TitleAndWhy", scene.Item.title, scene.Item.why));
                scene.Item.why = "";
            }
            if (outcome == Outcome.Done) scene.Master.LetterCame(step);
            scene.Item.giveUpTick = Now + GenDate.TicksPerDay / 2;
            string whyNot = step.Str("if_not");
            if (outcome == Outcome.Failed) Excuse(scene.Item.title, whyNot, left);
            else if (whyNot != "" && !IsExtra(kind)) ForgetWhyNot(left);
            if ((Recorder.Asking || LongEventHandler.AnyEventNowOrWaiting) && left.Count > 0)
            {
                scene.Master.PlanRest(scene.Item, left, 1, retry: false); // The game stands still until the player has answered, or the map of the event is there.
                return;
            }
        }
    }

    // The reason covers all events of the choice, so the next one keeps it as long as another may still come.
    private static void Excuse(Phrase title, string whyNot, List<JsonObject> left)
    {
        if (whyNot == "") return;
        if (left.Find(MayStillCome) is { } next) next["if_not"] = whyNot;
        else
        {
            ForgetWhyNot(left);
            SendWhyNot(title, whyNot);
        }
    }

    private static void SendWhyNot(Phrase title, string whyNot) => SendLetter(title, whyNot == WhyNot ? new Phrase("Unwritten.WhyNot") : whyNot, LetterDefOf.NegativeEvent);

    private static bool MayStillCome(JsonObject step) => (step.Str("if_not") != "" && !IsExtra(Kind(step))) || Branches(step).Any(MayStillCome);

    // These don't replace the event that was promised with them.
    private static bool IsExtra(string kind) => kind is "goodwill" or "truce" or "end_condition" or "change";

    private const string WhyNot = "Not everything that was agreed came. Something must have happened on the way, and nobody out there can say what."; // Saved with the steps, so it stays English there.

    public static void TellWhyNot(Phrase title, IEnumerable<JsonObject> steps)
    {
        if (WhyNotOf(steps) is { } text) SendWhyNot(title, text);
    }

    private static string Label(string kind) => Blocks.TryGetValue(kind, out var block) ? block.Label : null;

    // Steps of an add-on are never inside others, so the first one is enough.
    public static bool Known(Planned item) => Json.Array(item.steps) is not [JsonObject step, ..] || Blocks.ContainsKey(Kind(step));

    private static string WhyNotOf(IEnumerable<JsonObject> steps) =>
        steps.Select(step => step.Str("if_not") is var text && text != "" ? text : WhyNotOf(Branches(step))).FirstOrDefault(text => text != null);

    private static void ForgetWhyNot(IEnumerable<JsonObject> steps)
    {
        foreach (var step in steps)
        {
            step.Remove("if_not");
            ForgetWhyNot(Branches(step));
        }
    }

    // Asking again costs a whole request, and small models often take an event for a quest.
    private static void EventNotQuest(JsonObject step)
    {
        if (Kind(step) == "quest" && Colony.Match(step.Str("name"), Catalog.Quests, out _) == null && Colony.Match(step.Str("name"), Catalog.Events, out _) != null) step["do"] = "event";
    }

    // Small models like to plan the caravan again that is already on its way.
    public static List<JsonObject> Repeats(JsonArray steps, int tick, List<(JsonObject step, int tick)> planned)
    {
        foreach (var step in steps.OfType<JsonObject>()) EventNotQuest(step);
        return Times(steps, tick).Where(each => Kind(each.step) == "event" && planned.Any(other => Math.Abs(other.tick - each.tick) < GenDate.TicksPerDay && SameEvent(other.step, each.step))).Select(each => each.step).ToList();
    }

    private static bool SameEvent(JsonObject one, JsonObject other)
    {
        bool Agree(string key) => Text.Plain(one.Str(key)) is var a && Text.Plain(other.Str(key)) is var b && (a == b || key != "name" && (a == "" || b == ""));
        return Kind(one) == Kind(other) && Agree("name") && Agree("faction") && Agree("target");
    }

    public static bool OnlyTells(IEnumerable<JsonObject> steps) => steps.All(step => Kind(step) switch
    {
        "letter" => !CanAsk(step), "take_items" or "delay" => true, "chance" or "if" => OnlyTells(Branches(step)), _ => false,
    });

    public static bool OnlyWords(IEnumerable<JsonObject> steps) => steps.All(step => Kind(step) is "letter" or "mood" or "delay" || (Kind(step) is "chance" or "if" && OnlyWords(Branches(step))));

    public static IEnumerable<(JsonObject step, int tick)> Times(JsonArray steps, int tick, bool soonest = false)
    {
        foreach (var step in steps.OfType<JsonObject>())
        {
            if (Kind(step) == "delay") tick += Hours(step);
            yield return (step, tick);
            if (!soonest && Waits(step)) yield break; // Nobody knows when the rest will come.
        }
    }

    private static string Kind(JsonObject step) => step.Str("do");

    private static bool CanAsk(JsonObject step) => Kind(step) switch
    {
        "letter" => step["choices"] is JsonArray { Count: > 0 }, "chance" or "if" => Branches(step).Any(CanAsk), _ => false,
    };

    private static readonly string[] BranchNames = ["steps", "otherwise"];

    private static IEnumerable<JsonObject> Branches(JsonObject step) => step.List("steps").Concat(step.List("otherwise"));

    public static int Hours(float hours) => (int)(hours * GenDate.TicksPerHour);

    private static int Hours(JsonObject step, float usual = 6) => Hours(step.Num("hours") ?? usual);

    public static List<(Rare what, int tick)> RareTicks(JsonArray steps, ref int tick, ref int latest)
    {
        var found = new List<(Rare, int)>();
        foreach (var step in steps.OfType<JsonObject>())
        {
            string kind = Kind(step);
            int wait = kind == "delay" ? Hours(step) : 0;
            (tick, latest) = (tick + wait, latest + wait);
            bool threat = kind == "event" ? DefDatabase<IncidentDef>.GetNamedSilentFail(step.Str("name")) is { } def && Catalog.IsBigThreat(def) : Label(kind) != null && step.Bool("threat");
            if (threat || kind == "settlement")
            {
                var what = threat ? Rare.BigThreat : Rare.Settlement;
                found.AddRange(Throughout(what, tick, latest));
            }
            if (kind is not ("chance" or "if")) continue;
            var end = TimeUp(step, tick, latest);
            var (first, last) = (int.MaxValue, latest);
            foreach (string inner in BranchNames)
            {
                var (from, to) = (inner == "steps" ? tick : end.soonest, end.latest);
                found.AddRange(RareTicks(step[inner] as JsonArray ?? [], ref from, ref to));
                (first, last) = (Math.Min(first, from), Math.Max(last, to));
            }
            (tick, latest) = (first, last);
        }
        return found;
    }

    public static bool Strip(JsonArray steps, Pawn gone)
    {
        bool changed = false;
        foreach (var step in steps.OfType<JsonObject>().ToList())
        {
            string about = string.Join("\n", ((string[])["title", "text", "who", "with"]).Select(key => step.Str(key)));
            bool asks = Kind(step) == "if";
            if (!asks && Names(about, gone)) { steps.Remove(step); changed = true; continue; }
            if (Names(step.Str("if_not"), gone)) (step["if_not"], changed) = (WhyNot, true);
            if (asks) { changed |= StripIf(step, gone); continue; }
            foreach (string inner in BranchNames) if (step[inner] is JsonArray list) changed |= Strip(list, gone);
            if (step["choices"] is not JsonArray choices) continue;
            foreach (var choice in choices.OfType<JsonObject>().ToList())
            {
                bool wasPrice = Captives(choice).Any(step => Names(step.Str("who"), gone)), stripped = choice["steps"] is JsonArray list && Strip(list, gone);
                changed |= stripped;
                if (!wasPrice && !Names(about + "\n" + choice.Str("label"), gone) && !(stripped && DoNothing(choice.List("steps")))) continue;
                choices.Remove(choice);
                changed = true;
            }
            // What CheckLetter asks for has to hold for the rest too, or the player could be stuck with it.
            if (choices.Count < 2 || !IsFree((JsonObject)choices[^1])) steps.Remove(step);
        }
        return changed;
    }

    public static IEnumerable<string> Texts(JsonNode from, string field = null) => from switch
    {
        JsonArray list => list.SelectMany(each => Texts(each, field)),
        JsonObject step => step.SelectMany(each => each.Value is not JsonValue ? Texts(each.Value, field) : field == null || each.Key == field ? [step.Str(each.Key)] : []).Where(text => text != ""),
        _ => [],
    };

    public static string Summary(JsonArray steps)
    {
        for (int depth = 4; ; depth--)
            if (Summary(steps.OfType<JsonObject>(), depth) is var text && (text.Length <= 450 || depth == 0)) return Text.Clean(text, 450);
    }

    private static string Summary(IEnumerable<JsonObject> steps, int depth) => string.Join(", ", steps.Select(step =>
    {
        string In(JsonObject from, string key) => depth == 0 ? "[...]" : $"[{(from.List(key).Any() ? Summary(from.List(key), depth - 1) : "nothing")}]";
        string title = step.Str("title"), kind = Kind(step), about = kind + (title == "" ? "" : $" \"{title}\"");
        if (Label(kind) is { } label) return label;
        switch (kind)
        {
            case "delay": return $"{step.Num("hours"):0.#}h later";
            case "chance" or "if": return $"{(kind == "if" ? IfOrWait(step) : $"{step.Num("percent"):0}% chance")} {In(step, "steps")}{(step.List("otherwise").Any() ? " otherwise " + In(step, "otherwise") : "")}";
            case "letter": return about + (step.List("choices").Any() ? " with choices: " + string.Join("; ", step.List("choices").Select(choice => $"\"{choice.Said("label", 60)}\" {In(choice, "steps")}")) : "");
        }
        foreach (string key in (string[])["action", "kind", "name", "faction", "trader", "animal", "leader", "who", "with", "to", "skill", "trait"])
            if (step.Str(key) is { Length: > 0 } value) about += " " + value;
        if (kind is "goodwill" or "mood" || (kind == "change" && step["amount"] != null)) about += $" {step.Num("amount"):+0;-0;0}";
        else if (step.Num("amount") is { } amount) about += $" x{amount:0}";
        if (kind is "weather" or "truce") about += $" for {step.Num("hours"):0}h";
        if (step.Num("strength") is { } strength && strength != 1) about += $" strength {strength:0.#}";
        return about + (step.Str("target") is { Length: > 0 } target && target != "home" ? " at " + target : "");
    }));

    public static bool DoNothing(IEnumerable<JsonObject> steps) =>
        steps.All(step => Kind(step) is var kind && (kind is "take_items" or "hand_over" or "delay" || (kind is "chance" or "if" && DoNothing(Branches(step)))));

    // With the same capitals, so that "the sun rose" is not about Rose.
    public static bool Names(string text, Pawn pawn, bool evenIfWord = false)
    {
        if (Text.Mentions(text, "#" + pawn.thingIDNumber)) return true;
        string name = Text.Clean(pawn.LabelShort, 30);
        return Text.Mentions(text, name) && (evenIfWord || !IsWord(name)) && !Regex.Matches(text, @"#\d+").Any(number => Colony.Anyone(number.Value).Any(other => other.LabelShort == pawn.LabelShort));
    }

    // By the words of the line, because nobody finds the pawn of somebody who is buried.
    public static bool TellsOf(LogLine moment, JsonArray steps) => steps is [JsonObject first, ..] && Kind(first) == "letter" && first.Str("title") + "\n" + first.Str("text") is var words
        && Regex.Matches(moment.text, @"(\S+) (#\d+)").All(who => Text.Mentions(words, who.Groups[2].Value) || Text.Mentions(words, who.Groups[1].Value));

    public static IEnumerable<string> MomentsIn(JsonObject step) => (step["tells_of"] as JsonArray ?? []).Select(moment => $"{moment}");

    private static LoadedLanguage language;
    private static HashSet<string> words;

    // Will, Red or Hunter. shortcut: only words the game's own interface uses, add a list if other names cancel too much.
    private static bool IsWord(string name)
    {
        if (language != LanguageDatabase.activeLanguage)
        {
            language = LanguageDatabase.activeLanguage;
            words = language.keyedReplacements.Values.SelectMany(line => Regex.Matches(line.value ?? "", @"[^\W\d_]+")).Select(word => word.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        return words.Contains(name);
    }

    private static float Range(JsonObject step, Check check, string key, float min, float max, float usual)
    {
        float value = step.Num(key) ?? usual;
        if (value < min || value > max) check.Fail($"{key} must be from {min} to {max}");
        step[key] = value;
        return value;
    }

    private static void Words(JsonObject step, bool needed, Check check)
    {
        step["title"] = step.Said("title", 60);
        step["text"] = step.Said("text", 900, lines: true);
        if (needed && (step.Str("title") == "" || step.Str("text") == "")) check.Fail("needs a title and a text");
    }

    private static string CleanName(string name) => Text.Clean(name, 40);

    private static T Name<T>(JsonObject step, Check check, IEnumerable<T> pool, string what, string key = "name") where T : Def
    {
        var found = Colony.Match(step.Str(key), pool, out string hint);
        if (found == null) check.Fail($"\"{CleanName(step.Str(key))}\" is {what}.{hint}");
        else step[key] = found.defName;
        return found;
    }

    private static IEnumerable<Pawn> Here(Predicate<Pawn> fits) => Colony.People().Where(pawn => pawn.Spawned && fits(pawn));

    private static Pawn CheckPerson(JsonObject step, Check check, Predicate<Pawn> fits, string what, string key = "who")
    {
        string who = step.Str(key);
        if (Text.Plain(who) is "random" or "")
        {
            step[key] = "random";
            if (!Here(fits).Any()) check.Fail($"nobody here is {what}");
            return null;
        }
        var person = Colony.Person(who);
        if (person == null && Colony.Anyone(who) is [var other] && !Colony.People().Contains(other)) check.Fail($"{Colony.Tag(other)} is not one of the player's people, so a step can't be about them, only a letter");
        else if (person == null) check.Fail($"nobody is called \"{CleanName(who)}\", or several are. Use #number");
        else if (!fits(person)) check.Fail($"{Colony.Tag(person)} is not {what}");
        else step[key] = "#" + person.thingIDNumber;
        return person;
    }

    private static Pawn Someone(JsonObject step, Predicate<Pawn> fits, string key = "who")
    {
        string who = step.Str(key);
        if (who == "random") return Here(fits).RandomElementWithFallback();
        var person = Colony.Person(who);
        return person != null && fits(person) ? person : null;
    }

    private static T Def<T>(JsonObject step) where T : Def => DefDatabase<T>.GetNamed(step.Str("name"));

    private static void CheckEvent(JsonObject step, Check check)
    {
        Words(step, false, check);
        Strength(step);
        bool soon = check.Soon;
        var found = Name(step, check, soon ? check.Scan.Events.Select(option => option.def).Distinct() : Catalog.Events, soon ? "not an event that can happen now" : "not an event of this game");
        if (found == null) return;
        if (Catalog.IsBigThreat(found)) CheckBigThreat(check);
        var places = soon ? check.Scan.Events.Where(option => option.def == found).Select(option => option.place).ToList()
            : Colony.Places(check.Map).Where(place => found.TargetAllowed(place.target)).Select(place => place.key).ToList();
        if (places.Count == 0) { check.Fail($"{found.defName} has no place to happen"); return; }
        string wanted = step.Str("target");
        if (wanted != "" && !places.Contains(wanted)) check.Fail($"{found.defName} can't happen at \"{Text.Clean(wanted, 30)}\". Possible: {places.Listed()}");
        step["target"] = wanted != "" ? wanted : places[0];
        int errors = check.Errors.Count;
        step["leader"] = step.Bool("leader") || step.Str("leader").ToLowerInvariant() is not ("" or "false");
        CheckWho(step, found, check);
        if (check.Errors.Count == errors) CheckFields(step, found, check);
    }

    private static void CheckBigThreat(Check check)
    {
        if (!Find.Storyteller.difficulty.allowBigThreats) check.Fail("big threats are switched off");
        else if (check.Tick < GameMaster.FirstBigThreatTick)
            check.Fail($"a big threat, and the first one may come {Conversation.Hours(GameMaster.FirstBigThreatTick - check.StartTick)} hours from now at the earliest");
        else CheckRare(check, Rare.BigThreat);
    }

    private static void CheckRare(Check check, Rare what)
    {
        int gap = GameMaster.Gap(what);
        bool threat = what == Rare.BigThreat;
        if ((threat ? check.Since.threat : check.Since.settlement) < gap || check.Rares.Any(other => other.what == what && other.tick > check.Tick - gap && other.tick < check.Latest + gap))
            check.Fail($"too close to another {(threat ? "big threat" : "settlement change")}. They must be {Conversation.Hours(gap)} hours apart, so choose another time or something smaller");
        else check.Since = threat ? (0, check.Since.settlement) : (check.Since.threat, 0);
    }

    // With fewer points than the game's own minimum, a raid can't pay for a single raider and silently fails.
    public static float Points(float normal, JsonObject step, float least = 0) =>
        Math.Max(Math.Min(normal, least), Math.Clamp(normal * Math.Min(step.Num("strength") ?? 1, GameMaster.Current.Rhythm.MaxStrength), StorytellerUtility.GlobalPointsMin(), StorytellerUtility.GlobalPointsMax));

    public const float LeastStrength = 0.3f;

    private static void Strength(JsonObject step) =>
        step["strength"] = Math.Clamp(step.Num("strength") ?? 1, LeastStrength, GameMaster.Current.Rhythm.MaxStrength);

    private static readonly FieldInfo LastCheck = AccessTools.Field(typeof(IncidentWorker), "lastCheckCanRunTick");

    // The game repeats its last answer within a tick, whatever the points. Same dice, because some events look for a random spot.
    private static bool CanFire(IncidentWorker worker, IncidentParms parms)
    {
        LastCheck.SetValue(worker, -1);
        using (new RandBlock(Now)) return worker.CanFireNow(parms);
    }

    private static IncidentParms ParmsFor(IncidentDef incident, IIncidentTarget target, JsonObject step, out float normal)
    {
        var parms = StorytellerUtility.DefaultParmsNow(incident.category, target);
        normal = parms.points;
        if (normal > 0) parms.points = Points(normal, step, incident.minThreatPoints);
        return parms;
    }

    private static Outcome RunEvent(JsonObject step, Scene scene)
    {
        var incident = Def<IncidentDef>(step);
        var target = Colony.Place(step.Str("target"), scene.Map);
        string label = incident.LabelCap;
        if (target == null) return scene.Fail(new("Unwritten.NoPlaceToHappen", label));
        if (Catalog.NobodyThere(incident, target) || (Catalog.IsBigThreat(incident) && scene.NoBigThreatNow(target))) return Outcome.Later;

        var parms = ParmsFor(incident, target, step, out float normal);
        if (step.Str("faction") is { Length: > 0 } who && Catalog.TakesFaction(incident))
        {
            parms.faction = Comer(incident, who, out var gone);
            if (parms.faction == null) return scene.Fail(gone);
            if ((WrongFaction(incident.Worker, parms.faction) ?? KeptAway(incident.Worker, parms.faction, target, Now)) is { } wrong) return scene.Fail(wrong);
            // Coming in another way than planned is better than not at all.
            scene.WaitsFor = Hindrance(incident.Worker, parms, step, MostPoints(normal)) == null ? null : Hindrance(incident.Worker, parms, new JsonObject { ["leader"] = step.Str("leader") }, MostPoints(normal));
            if (scene.WaitsFor != null) return Outcome.Later;
        }
        if (incident.Worker.FiredTooRecently(target))
        {
            scene.WaitsFor = new("Unwritten.TooSoonAgain", $"{incident.minRefireDays:0.#}");
            return Outcome.Later;
        }
        scene.WaitsFor = ChooseWhat(step, incident.Worker, parms);
        if (scene.WaitsFor != null) return Outcome.Later;
        string title = step.Str("title"), text = step.Str("text");
        if (!CanFire(incident.Worker, parms))
        {
            // Some events work out for themselves how many points they need, so normal strength may still do.
            float full = Points(normal, [], incident.minThreatPoints);
            if (normal <= 0 || full <= parms.points) return Outcome.Later;
            parms.points = full;
            if (!CanFire(incident.Worker, parms)) return Outcome.Later;
        }

        float share = normal > 0 ? parms.points / normal : Math.Min(step.Num("strength") ?? 1, GameMaster.Current.Rhythm.MaxStrength);
        var windows = Find.WindowStack.Windows.ToHashSet();
        using (Recorder.Watch("AI", title, text))
        using (OtherMods.Strength(parms, share))
        using (Bring(WithLeader(step) ? parms.faction.leader : null))
        {
            if (!Recorder.Fire(new FiringIncident(incident, null, parms), out var broken))
            {
                if (broken != null) return scene.Fail(new("Unwritten.CouldNotHappenBecause", label, broken));
                // Some say no although their letter is out, for example because they come later.
                if (title + text != "" && !Recorder.TakeWords()) return Outcome.Done;
                // The game sometimes picks a group in which everybody costs too much for a weak raid. Its next pick can be another.
                scene.WaitsFor = new("Unwritten.CouldNotHappen", label);
                return incident.Worker is IncidentWorker_Raid && Recorder.NothingChanged ? Outcome.Later : scene.Fail(scene.WaitsFor);
            }
            if (Recorder.NothingCame)
            {
                if (Find.WindowStack.Windows.FirstOrDefault(window => window.forcePause && !windows.Contains(window)) is not { } question) return scene.Fail(new("Unwritten.NothingCameOfIt", label));
                Recorder.AwaitAnswer(question, scene.Master);
                return Outcome.Done;
            }
            if (LeaderMissing) scene.Master.Note(new("Unwritten.EventProblem", scene.Item.title, new("Unwritten.LeaderCantCome", parms.faction.leader.LabelShort, CleanName(parms.faction.Name))));
            else if (title != "" && text != "" && Recorder.TakeWords()) SendLetter(title, text, LetterDefOf.NeutralEvent);
        }
        return Outcome.Done;
    }

    private static void CheckQuest(JsonObject step, Check check)
    {
        Strength(step);
        Name(step, check, check.Soon ? check.Scan.Quests : Catalog.Quests, check.Soon ? "not a quest that can be offered now" : "not a quest of this game");
    }

    private static Outcome RunQuest(JsonObject step, Scene scene)
    {
        var parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.GiveQuest, Find.World);
        if (parms.points <= 0) parms.points = StorytellerUtility.DefaultThreatPointsNow(Find.World);
        float normal = parms.points;
        parms.points = Points(normal, step);
        parms.questScriptDef = Def<QuestScriptDef>(step);
        var giver = IncidentDefOf.GiveQuest_Random;
        if (!CanFire(giver.Worker, parms))
        {
            // Some quests only exist within a range of points, so normal strength may still do.
            parms.points = normal;
            if (!CanFire(giver.Worker, parms)) return Outcome.Later;
        }
        using (Recorder.Watch("AI"))
            return Recorder.Fire(new FiringIncident(giver, null, parms), out var broken) ? Outcome.Done
                : scene.Fail(broken == null ? new("Unwritten.QuestNotOffered", parms.questScriptDef.defName) : new("Unwritten.QuestNotOfferedBecause", parms.questScriptDef.defName, broken));
    }

    private static void CheckLetter(JsonObject step, Check check)
    {
        Words(step, true, check);
        if (step["choices"] is not JsonArray { Count: > 0 } choices) { step.Remove("choices"); return; }
        Range(step, check, "hours", 1, 72, 24);
        if (choices.Count is < 2 or > 4 || choices.Any(choice => choice is not JsonObject)) { check.Fail("needs 2 to 4 choices"); return; }
        foreach (var choice in step.List("choices"))
        {
            choice["label"] = choice.Said("label", 120);
            if (choice.Str("label") == "") check.Fail("every choice needs a label");
            CheckNeeds(choice, check);
        }
        if (!IsFree((JsonObject)choices[^1])) check.Fail("the last choice must be free, without take_items, hand_over or needs");
        if (!check.Local) return; // Bigger models mean it when a choice only costs something, such as a tribute.
        var idle = step.List("choices").Where(choice => DoNothing(choice.List("steps")) && (!Captives(choice).Any() || Costs(choice).Any(step => Kind(step) == "take_items"))).ToList();
        if (idle.Count > 1)
            check.Fail($"the choices {string.Join(" and ", idle.Select(choice => $"\"{choice.Str("label")}\""))} give the colony nothing. At most one choice may be without effect. Give the others steps that do what their label says, or leave the choices out");
    }

    private static Outcome RunLetter(JsonObject step, Scene scene)
    {
        string title = step.Str("title"), text = step.Str("text"), words = title + "\n" + text;
        LookTargets where = WhoIsNamed(words) is { } pawn ? new(pawn) : null;
        var about = FactionNamed(words);
        if (step["choices"] is not JsonArray choices) return Tell(step, where, about);
        var letter = (ChoiceLetter_Story)LetterMaker.MakeLetter(Colony.ForPlayer(title), Colony.ForPlayer(text), DefDatabase<LetterDef>.GetNamed("Unwritten_Choice"));
        letter.title = Colony.ForPlayer(title);
        letter.about = words;
        (letter.lookTargets, letter.relatedFaction) = (where, about);
        letter.choices = choices.ToJsonString();
        letter.mapId = scene.Map.uniqueID;
        letter.StartTimeout(Hours(step, 24));
        Find.LetterStack.ReceiveLetter(letter);
        return Outcome.Done;
    }

    private static LetterDef Tone(JsonObject step) => step.Str("tone") switch
    {
        "good" => LetterDefOf.PositiveEvent, "bad" => LetterDefOf.NegativeEvent, "threat" => LetterDefOf.ThreatSmall, _ => LetterDefOf.NeutralEvent,
    };

    private static void SendLetter(Phrase title, Phrase text, LetterDef def, LookTargets where = null, Faction about = null)
    {
        Recorder.NextInEnglish(title.English, text.English);
        Find.LetterStack.ReceiveLetter(Colony.ForPlayer(title), Colony.ForPlayer(text), def, where, about);
    }

    private static void CheckChance(JsonObject step, Check check)
    {
        Range(step, check, "percent", 1, 99, 50);
        if (step["steps"] is not JsonArray { Count: > 0 }) check.Fail("needs steps");
    }

    private static IEnumerable<ThingDef> Items => DefDatabase<ThingDef>.AllDefs.Where(IsItem);

    public static bool IsItem(ThingDef def) =>
        def.category == ThingCategory.Item && def.EverHaulable && !def.IsCorpse && !def.destroyOnDrop && !def.Minifiable
        && def.tradeability != Tradeability.None && def.BaseMarketValue > 0 && !typeof(MinifiedThing).IsAssignableFrom(def.thingClass)
        && !typeof(Xenogerm).IsAssignableFrom(def.thingClass) && !def.HasComp<CompHasPawnSources>(); // Without genes or parents these are empty.

    // The game multiplies a genepack's price by the genes in it (StatPart_Genes), on average by 3.3 with the odds in GeneUtility.
    public static float Worth(ThingDef def) => def.BaseMarketValue * (typeof(Genepack).IsAssignableFrom(def.thingClass) ? 3.3f : 1);

    private const int MaxStacks = 50;

    public static float GiftLimit(Map map) => 300 + 0.02f * map.wealthWatcher.WealthTotal;

    public const int PlentyOfMedicine = 8; // For each person.

    private static void CheckItems(JsonObject step, Check check)
    {
        var item = Name(step, check, Items, "not an item");
        float amount = Range(step, check, "amount", 1, 5000, 1);
        if (item == null) return;
        if (item.IsMedicine && !check.Paid && check.Today && Colony.Medicine(check.Map) is var stock && stock >= PlentyOfMedicine * Colony.People().Count)
            check.Fail($"the colony already has {stock} medicine and needs no more. Leave the gift out, and let no text say that something is sent");
        if (amount > MaxStacks * item.stackLimit) check.Fail($"at most {MaxStacks * item.stackLimit} {item.label} can arrive at once");
        float worth = Worth(item) * amount, covered = Math.Min(worth, check.PaidFor);
        (check.GiftValue, check.PaidFor) = (check.GiftValue + worth - covered, check.PaidFor - covered);
        if (check.GiftValue > GiftLimit(check.Map))
            check.Fail($"gifts in this event are worth {check.GiftValue:0} silver{(check.InChoice ? " more than what is paid for them in the same choice" : "")}, the limit is {GiftLimit(check.Map):0}. One {item.label} is worth {Worth(item):0.#}");
    }

    private static Outcome RunItems(JsonObject step, Scene scene)
    {
        var def = Def<ThingDef>(step);
        int left = Math.Clamp(Amount(step), 1, 5000);
        var things = new List<Thing>();
        while (left > 0 && things.Count < MaxStacks)
        {
            var thing = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
            // A book is blank until its quality is set, and a unique weapon starts out as a masterwork or better.
            thing.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Outsider);
            thing.stackCount = Math.Min(left, def.stackLimit);
            left -= thing.stackCount;
            things.Add(thing);
        }
        var spot = DropCellFinder.TradeDropSpot(scene.Map);
        DropPodUtility.DropThingsNear(spot, scene.Map, things, forbid: false);
        scene.Master.Record($"{things.Pieces()} {def.label} fell from the sky for the colony", told: true);
        Messages.Message(Say("Unwritten.ArrivedInPods", (string)def.LabelCap, $"{step.Num("amount"):0}"), new TargetInfo(spot, scene.Map), MessageTypeDefOf.PositiveEvent);
        return Outcome.Done;
    }

    private static int Amount(JsonObject step) => (int)(step.Num("amount") ?? 1);

    private static void CheckPrice(Check check)
    {
        if (!check.InChoice) check.Fail("only allowed inside a choice, so the player agrees to it");
        else if (check.InChance) check.Fail("not allowed inside chance or if, because the player has to see the price. Put it before that step, or into a letter with choices inside it");
    }

    private static void CheckTakeItems(JsonObject step, Check check)
    {
        CheckPrice(check);
        Name(step, check, Items, "not an item");
        Range(step, check, "amount", 1, 5000, 1);
    }

    private static Outcome RunTakeItems(JsonObject step, Scene scene)
    {
        var def = Def<ThingDef>(step);
        int missing = Colony.Take(scene.Map, def, Amount(step));
        scene.Master.Record($"The colony paid {Amount(step) - missing} {def.label}", told: true);
        return Outcome.Done;
    }

    private static IEnumerable<JsonObject> Costs(JsonObject choice) => choice.List("steps").Where(step => Kind(step) is "take_items" or "hand_over");

    private static bool HasCatch(JsonObject choice) => choice.List("steps").Any(step => Kind(step) is not ("items" or "letter" or "delay" or "person" or "end_condition"));

    public static (string cost, bool canPay) Price(JsonObject choice, Map map)
    {
        var costs = Costs(choice).Except(Captives(choice))
            .Select(step => (def: DefDatabase<ThingDef>.GetNamedSilentFail(step.Str("name")), amount: Amount(step)))
            .Where(cost => cost.def != null).GroupBy(cost => cost.def).Select(group => (def: group.Key, amount: group.Sum(cost => cost.amount))).ToList();
        return (costs.Select(cost => $"{cost.amount} {cost.def.label}").Listed(),
            costs.All(cost => map != null && Colony.Stock(map, cost.def).Pieces() >= cost.amount));
    }

    // The whole price at once, or two letters could be paid with the same silver.
    public static void Pay(JsonObject choice, Scene scene)
    {
        var costs = Costs(choice).ToList();
        foreach (var cost in costs) ((JsonArray)choice["steps"]).Remove(cost);
        RunList(new JsonArray([.. costs]), scene);
    }

    private static bool CanFallIll(Pawn pawn) => pawn.IsColonist || pawn.IsPrisonerOfColony;

    private static bool CanCatch(Pawn pawn, HediffDef illness) => pawn.health.immunity.DiseaseContractChanceFactor(illness) > 0
        && pawn.ParentHolder is not (Building_CryptosleepCasket or CompBiosculpterPod)
        && Catalog.DiseasesWith(illness).Select(def => def.diseaseDevelopmentStage.Has(pawn.DevelopmentalStage)).DefaultIfEmpty(true).Contains(true)
        && !(pawn.ageTracker.CurLifeStage == LifeStageDefOf.HumanlikeBaby && Find.Storyteller.difficulty.babiesAreHealthy)
        && (!Catalog.IllnessGivers.TryGetValue(illness, out var giver) || ((giver.allowOnLodgers || !pawn.IsQuestLodger()) && pawn.genes?.HediffGiversCanGive(illness) != false));

    private static void CheckIllness(JsonObject step, Check check)
    {
        var illness = Name(step, check, Catalog.Illnesses.Keys, "not an illness");
        CheckPerson(step, check, pawn => CanFallIll(pawn) && (illness == null || !check.Soon || CanCatch(pawn, illness)), "someone in the colony who can get that illness");
    }

    private static bool MakeIll(Pawn pawn, HediffDef illness) => CanCatch(pawn, illness)
        && (Catalog.IllnessGivers.TryGetValue(illness, out var giver) ? giver.TryApply(pawn) : HediffGiverUtility.TryApply(pawn, illness, Catalog.Illnesses.TryGetValue(illness)));

    private static Outcome RunIllness(JsonObject step, Scene scene)
    {
        var illness = Def<HediffDef>(step);
        bool random = step.Str("who") == "random";
        var pawn = random ? Here(CanFallIll).InRandomOrder().FirstOrDefault(pawn => MakeIll(pawn, illness)) : Someone(step, CanFallIll);
        if (pawn == null) return scene.Fail(new("Unwritten.NobodyCouldGet", illness.label));
        if (!random && !MakeIll(pawn, illness)) return scene.Fail(new("Unwritten.CouldNotGet", pawn.LabelShort, illness.label));
        Find.LetterStack.ReceiveLetter("LetterHediffFromRandomHediffGiverLabel".Translate(pawn.LabelShortCap, illness.LabelCap, pawn.Named("PAWN")).CapitalizeFirst(),
            "LetterHediffFromRandomHediffGiver".Translate(pawn.LabelShortCap, illness.LabelCap, pawn.Named("PAWN")).CapitalizeFirst(), LetterDefOf.NegativeEvent, pawn);
        return Outcome.Done;
    }

    private static void CheckGoodwill(JsonObject step, Check check)
    {
        float amount = Range(step, check, "amount", -25, 25, 5);
        // The rules ask for "name", but Sonnet often writes "faction", as in an event.
        var faction = Colony.Faction(step.Str("name") is { Length: > 0 } named ? named : step.Str("faction"), out var problem);
        if (faction == null) check.Fail(problem.English);
        else if (!faction.CanEverGiveGoodwillRewards) check.Fail($"{CleanName(faction.Name)} never changes its mind about anyone");
        else
        {
            // Also inside a choice, because the player may pay for it.
            bool now = check.Today && !check.Swayed.Contains(faction.Name);
            if (faction.defeated || (now && !GoodwillMoves(faction, (int)amount)))
                check.Fail($"what {CleanName(faction.Name)} thinks of the player is {faction.PlayerGoodwill} and can't change by {amount:0} now");
            step["name"] = faction.Name;
            step.Remove("faction");
            check.Swayed.Add(faction.Name);
        }
    }

    private static bool GoodwillMoves(Faction faction, int amount)
    {
        var player = Faction.OfPlayer;
        int after = Math.Clamp(faction.BaseGoodwillWith(player) + faction.CalculateAdjustedGoodwillChange(player, amount), -100, 100);
        return faction.CanChangeGoodwillFor(player, amount) && Math.Min(after, Find.GoodwillSituationManager.GetMaxGoodwill(faction)) != faction.PlayerGoodwill;
    }

    private static Outcome RunGoodwill(JsonObject step, Scene scene)
    {
        var faction = Colony.Faction(step.Str("name"));
        int before = faction?.PlayerGoodwill ?? 0;
        if (faction?.TryAffectGoodwillWith(Faction.OfPlayer, (int)(step.Num("amount") ?? 0)) != true) return scene.Fail(new("Unwritten.NoGoodwillChange"));
        if (faction.PlayerGoodwill == before) return scene.Fail(new("Unwritten.GoodwillStayed", CleanName(faction.Name), $"{before}"));
        scene.Master.Record($"Goodwill of {CleanName(faction.Name)} went from {before} to {faction.PlayerGoodwill}", told: true);
        return Outcome.Done;
    }

    private static void CheckMood(JsonObject step, Check check)
    {
        bool feeling = step.Str("with") != "";
        if (feeling) CheckFeeling(step, check);
        else if (Text.Plain(step.Str("who")) == "all") step["who"] = "all";
        else CheckPerson(step, check, pawn => pawn.IsColonist, "a colonist");
        int most = feeling ? 20 : 12;
        Range(step, check, "amount", -most, most, 3);
        Range(step, check, "hours", 1, feeling ? 360 : 120, 24);
        step["text"] = step.Said("text", 60);
        if (step.Str("text") == "") check.Fail("needs a text: the reason, in a few words");
    }

    private static Outcome RunMood(JsonObject step, Scene scene)
    {
        if (step.Str("with") != "") return RunFeeling(step, scene);
        bool everyone = step.Str("who") == "all";
        var pawns = everyone ? PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists.ToList() : [Someone(step, pawn => pawn.IsColonist)];
        pawns.RemoveAll(pawn => pawn?.needs?.mood == null);
        string whose = everyone ? $"all {pawns.Count} colonists" : pawns.Count > 0 ? Colony.Tag(pawns[0]) : "nobody, because they are gone";
        scene.Master.Record($"Mood {step.Num("amount") ?? 0:+0.#;-0.#} for {step.Num("hours") ?? 24:0} hours for {whose}: {step.Str("text")}", told: pawns.Count > 0, common: true);
        foreach (var pawn in pawns)
        {
            var thought = (Thought_Story)ThoughtMaker.MakeThought(DefDatabase<ThoughtDef>.GetNamed("Unwritten_StoryMood"));
            thought.reason = Colony.ForPlayer(step.Str("text"));
            thought.offset = step.Num("amount") ?? 0;
            thought.durationTicksOverride = Hours(step, 24);
            pawn.needs.mood.thoughts.memories.TryGainMemory(thought);
        }
        return Outcome.Done;
    }

    private static void CheckWeather(JsonObject step, Check check)
    {
        if (Settings.Current.leftToGame.Contains("weather")) { check.Fail("the player leaves the weather to the game"); return; }
        if (check.Today && check.Map.weatherDecider.ForcedWeather != null) { check.Fail("something forces the weather, so no other weather can start before that ends"); return; }
        Name(step, check, Rolls.PossibleWeather(check.Map), "not a weather that fits this place and season");
        Range(step, check, "hours", 1, 72, 12);
    }

    private static Outcome RunWeather(JsonObject step, Scene scene) =>
        Rolls.StartWeather(scene.Map, Def<WeatherDef>(step), Hours(step, 12)) ? Outcome.Done : scene.Fail(new("Unwritten.WeatherStayed"));

    private static void CheckBreak(JsonObject step, Check check)
    {
        var pawn = CheckPerson(step, check, pawn => Colony.MoodAllows(pawn) != MentalBreakIntensity.None && (!check.Soon || CanBreak(pawn)), "below their break limit and able to have a break");
        var found = Name(step, check, DefDatabase<MentalBreakDef>.AllDefs, "not a mental break");
        if (pawn is { Downed: false } && found != null && !BreakFits(pawn, found)) check.Fail($"{Colony.Tag(pawn)} can't have that break now. {PossibleBreaks(pawn)}");
    }

    private static bool Busy(Pawn pawn) => !pawn.Awake() || pawn.InMentalState || pawn.Downed;

    // The game lets a prisoner break only once their mood is at its worst.
    private static bool CanBreak(Pawn pawn) => (pawn.Faction == Faction.OfPlayer || Colony.MoodAllows(pawn) == MentalBreakIntensity.Extreme) && (Busy(pawn) || Rolls.CanBreak(pawn));

    public static bool BreakFits(Pawn pawn, MentalBreakDef def) => def.intensity <= Colony.MoodAllows(pawn) && def.Worker.BreakCanOccur(pawn);

    public static IEnumerable<string> BreaksFor(Pawn pawn) =>
        DefDatabase<MentalBreakDef>.AllDefs.Where(def => BreakFits(pawn, def)).Select(def => def.defName);

    public static string PossibleBreaks(Pawn pawn) => BreaksFor(pawn).Take(12).Listed() is { Length: > 0 } some ? "Possible: " + some : "No break is possible for them";

    private static Outcome RunBreak(JsonObject step, Scene scene)
    {
        var def = Def<MentalBreakDef>(step);
        bool random = step.Str("who") == "random";
        bool Unhappy(Pawn pawn) => Colony.MoodAllows(pawn) != MentalBreakIntensity.None;
        var pawn = Someone(step, pawn => !random || (Unhappy(pawn) && Rolls.CanBreak(pawn)));
        if (pawn == null) return !random ? Outcome.Failed : Someone(step, pawn => Unhappy(pawn) && Busy(pawn)) != null ? Outcome.Later : scene.Fail(new("Unwritten.NobodyBreaks"));
        if (!Unhappy(pawn))
        {
            scene.Master.Note(new("Unwritten.FeelsBetter", pawn.LabelShort));
            scene.Master.ForgetHold(pawn.thingIDNumber);
            return Outcome.Failed;
        }
        if (Busy(pawn)) return Outcome.Later;
        if (!BreakFits(pawn, def))
            def = DefDatabase<MentalBreakDef>.AllDefs.Where(other => BreakFits(pawn, other)).OrderBy(other => Math.Abs(other.intensity - def.intensity))
                .ThenByDescending(other => Rand.Value * other.Worker.CommonalityFor(pawn, moodCaused: true)).FirstOrDefault();
        if (def == null || !pawn.mindState.mentalBreaker.TryDoMentalBreak("MentalStateReason_Mood".Translate(), def))
            return scene.Fail(new("Unwritten.NoBreakdown", pawn.LabelShort));
        scene.Master.ForgetHold(pawn.thingIDNumber);
        return Outcome.Done;
    }

    private static void CheckInspiration(JsonObject step, Check check)
    {
        var def = Name(step, check, DefDatabase<InspirationDef>.AllDefs, "not an inspiration");
        CheckPerson(step, check, pawn => pawn.IsFreeColonist && (def == null || !check.Soon || (!pawn.Inspired && (pawn.Downed || def.Worker.InspirationCanOccur(pawn)))), "a colonist who can get that inspiration");
    }

    private static Outcome RunInspiration(JsonObject step, Scene scene)
    {
        var def = Def<InspirationDef>(step);
        var pawn = Someone(step, pawn => pawn.IsFreeColonist && !pawn.Inspired && def.Worker.InspirationCanOccur(pawn));
        return pawn != null && pawn.mindState.inspirationHandler.TryStartInspiration(def, "LetterInspirationBeginThanksToHighMoodPart".Translate())
            ? Outcome.Done : scene.Fail(new("Unwritten.NobodyInspired", def.label));
    }

    private static Outcome RunParty(JsonObject step, Scene scene)
    {
        var map = scene.Item.rollKey == "" ? scene.Map : Find.Maps.Find(map => scene.Item.rollKey == "party:map" + map.uniqueID);
        if (map == null) return scene.Fail(new("Unwritten.PlaceGone"));
        return map.lordsStarter.TryStartRandomGathering() ? Outcome.Done : Outcome.Later;
    }

    // Outdoors the game starts no prison break, although its own test says yes.
    private static bool CanBreakOut(Pawn pawn) => pawn.Downed
        || (PrisonBreakUtility.CanParticipateInPrisonBreak(pawn) && pawn.GetRoom() is { } room && (room.IsPrisonCell || !room.TouchesMapEdge));

    private static Outcome RunPrisonBreak(JsonObject step, Scene scene)
    {
        var pawn = Someone(step, pawn => pawn.Spawned && PrisonBreakUtility.CanParticipateInPrisonBreak(pawn));
        if (pawn == null) return scene.Fail(new("Unwritten.NoPrisonBreak"));
        if (!pawn.Awake()) return Outcome.Later;
        PrisonBreakUtility.StartPrisonBreak(pawn);
        return PrisonBreakUtility.IsPrisonBreaking(pawn) ? Outcome.Done : scene.Fail(new("Unwritten.NoWayOut", pawn.LabelShort));
    }

    private static bool CanRebel(Pawn pawn) => Busy(pawn) || SlaveRebellionUtility.CanParticipateInSlaveRebellion(pawn);

    private static Outcome RunSlaveRebellion(JsonObject step, Scene scene)
    {
        var pawn = Someone(step, pawn => pawn.Spawned && SlaveRebellionUtility.CanParticipateInSlaveRebellion(pawn));
        if (pawn == null && Someone(step, pawn => pawn.Spawned && pawn.IsSlaveOfColony && !pawn.Awake()) != null) return Outcome.Later;
        return pawn != null && SlaveRebellionUtility.StartSlaveRebellion(pawn) ? Outcome.Done : scene.Fail(new("Unwritten.NoRebellion"));
    }

    private static void CheckFight(JsonObject step, Check check)
    {
        var first = CheckPerson(step, check, pawn => pawn.IsColonist, "a colonist");
        var second = CheckPerson(step, check, pawn => pawn.IsColonist, "a colonist", "with");
        if (first == null || second == null || first == second) check.Fail("needs two different colonists");
        else if (check.Soon && !first.Downed && !second.Downed && !first.interactions.SocialFightPossible(second))
            check.Fail($"{Colony.Tag(first)} can't start a fight with {Colony.Tag(second)}, for example because one of them is too young or refuses violence");
    }

    private static Outcome RunFight(JsonObject step, Scene scene)
    {
        var first = Someone(step, _ => true);
        var second = Someone(step, _ => true, "with");
        if (first == null || second == null || !first.Spawned || !second.Spawned || first.Map != second.Map) return scene.Fail(new("Unwritten.NoFight"));
        if (!first.Awake() || !second.Awake() || first.InMentalState || second.InMentalState) return Outcome.Later;
        if (!first.interactions.SocialFightPossible(second)) return scene.Fail(new("Unwritten.NoFight"));
        first.interactions.StartSocialFight(second);
        scene.Master.Record($"{Colony.Tag(first)} and {Colony.Tag(second)} came to blows", told: true);
        return Outcome.Done;
    }

    private static Outcome RunBreakdown(JsonObject step, Scene scene)
    {
        // "name" is only filled in by a held roll, which is about one machine, in whichever colony.
        string wanted = step.Str("name");
        var machine = (wanted == "" ? [scene.Map] : Find.Maps).SelectMany(map => map.listerBuildings.allBuildingsColonist).Select(building => building.GetComp<CompBreakdownable>())
            .Where(comp => comp is { BrokenDown: false } && (wanted == "" || comp.parent.ThingID == wanted)).RandomElementWithFallback();
        if (machine == null) return scene.Fail(new("Unwritten.NoMachineBroke"));
        machine.DoBreakdown();
        scene.Master.Record($"The {CleanName(machine.parent.def.label)} broke down", told: true);
        return Outcome.Done;
    }
}

public class ChoiceLetter_Story : ChoiceLetter
{
    public string choices = "[]"; // Kept as text, so a save never depends on our classes for the steps.
    public string about = ""; // As the AI wrote it, with the #numbers of the people.
    public int mapId = -1;
    protected bool answered;

    public virtual Phrase Title => title;

    public override bool CanDismissWithRightClick => false;

    public override IEnumerable<DiaOption> Choices
    {
        get
        {
            if (ArchivedOnly) return [Option_Close];
            var options = new List<DiaOption>();
            foreach (var choice in Json.Array(choices).OfType<JsonObject>())
            {
                string label = choice.Str("label");
                var map = Colony.HomeOf(mapId);
                string shown = Colony.ForPlayer(label), cost = Steps.Price(choice, map).cost, captives = Steps.NamesOfCaptives(choice);
                if (cost != "") shown = Say("Unwritten.Costs", shown, cost);
                if (captives != "") shown = Say("Unwritten.HandsOver", shown, captives);
                var option = new DiaOption(shown) { resolveTree = true, action = () => Pick(label, choice) };
                if (Steps.CantPick(choice, map) is { } why) option.Disable(why.Shown);
                options.Add(option);
            }
            bool stuck = options.All(option => option.disabled);
            // Not when its time is up: the jump closes the window, and the letter would be gone unanswered.
            if (!LastTickBeforeTimeout && lookTargets.TryGetPrimaryTarget().Thing is Pawn pawn && Steps.InSight(pawn)) options.Add(Option_JumpToLocationAndPostpone);
            options.Add(Option_Postpone);
            // When its time runs out, the game opens it and it can't be postponed any more. The player would be stuck.
            if (stuck) options.Add(Option_Close);
            return options;
        }
    }

    public void Pick(string label, JsonObject choice)
    {
        var map = Colony.HomeOf(mapId);
        if (Steps.CantPick(choice, map) != null) { OpenLetter(); return; }
        answered = true;
        Find.LetterStack.RemoveLetter(this); // Before paying, because letters about a prisoner are withdrawn once they are handed over.
        Steps.Pay(choice, new Scene(GameMaster.Current, map, new Planned { title = Title }));
        GameMaster.Current?.Answered(Title, label, choice["steps"] as JsonArray, map?.uniqueID ?? mapId);
    }

    public bool Forget(Pawn gone)
    {
        var step = new JsonObject { ["do"] = "letter", ["title"] = title, ["text"] = about + "\n" + Text.Resolve(), ["choices"] = Json.Array(choices) };
        JsonArray left = [step];
        Steps.Strip(left, gone);
        if (left.Count == 0)
        {
            answered = true;
            Find.LetterStack.RemoveLetter(this);
            return true;
        }
        choices = step["choices"].ToJsonString();
        return false;
    }

    public override void Removed()
    {
        base.Removed();
        if (!answered) GameMaster.Current?.Answered(Title, "no answer", null);
        answered = true;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref choices, "choices", "[]");
        Scribe_Values.Look(ref about, "about", "");
        Scribe_Values.Look(ref mapId, "mapId", -1);
        Scribe_Values.Look(ref answered, "answered");
    }
}

public class Thought_Story : Thought_Memory
{
    public string reason = "";
    public float offset;

    public override string LabelCap => reason.CapitalizeFirst();
    public override float MoodOffset() => offset;
    public override bool GroupsWith(Thought other) => base.GroupsWith(other) && LabelCap == other.LabelCap;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref reason, "reason", "");
        Scribe_Values.Look(ref offset, "offset");
    }
}
