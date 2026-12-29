using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Xml;

namespace Unwritten;

// The AI's code can use everything public or protected here, so it must stay harmless.
public abstract class StoryEvent
{
    internal RunningEvent run;

    protected Map Map => run.Map;
    protected int HoursPassed => (Now - run.startTick) / GenDate.TicksPerHour;
    protected Dictionary<string, string> Memory => run.memory;
    protected float Points => run.Points;
    protected List<Pawn> Colonists => Map.mapPawns.FreeColonistsSpawned.ToList();
    protected List<Faction> Enemies => Find.FactionManager.AllFactionsVisible.Where(faction => !faction.defeated && faction.HostileTo(Faction.OfPlayer) && !Truce.Protects(Map, faction)).ToList();

    public abstract void Start();
    public virtual void EveryHour() { }
    public virtual void Answered(string option) { }

    protected void End() => run.ended = true;

    protected void Letter(string title, string text, string tone = "neutral", Thing lookAt = null)
    {
        (title, text) = (Text.Clean(title, 60), Text.Clean(text, 900, lines: true));
        Recorder.NextInEnglish(title, text);
        Find.LetterStack.ReceiveLetter(Colony.ForPlayer(title), Colony.ForPlayer(text), tone switch
        {
            "good" => LetterDefOf.PositiveEvent, "bad" => LetterDefOf.NegativeEvent, "threat" => LetterDefOf.ThreatBig, _ => LetterDefOf.NeutralEvent,
        }, lookAt ?? LookTargets.Invalid);
    }

    protected void Ask(string title, string text, params string[] options)
    {
        var usable = options.Select(RunningEvent.Savable).Where(option => Text.Clean(option, 120) != "").Take(4).ToList();
        if (usable.Count == 0) throw new ArgumentException("Ask needs at least one option with a text.");
        (title, text) = (Colony.ForPlayer(Text.Clean(title, 60)), Colony.ForPlayer(Text.Clean(text, 900, lines: true)));
        var letter = (ChoiceLetter_Custom)LetterMaker.MakeLetter(title, text, DefDatabase<LetterDef>.GetNamed("Unwritten_CustomChoice"));
        letter.title = title;
        letter.run = run.id;
        letter.options = usable;
        letter.StartTimeout(GenDate.TicksPerDay);
        Recorder.NextInEnglish(title, text);
        Find.LetterStack.ReceiveLetter(letter);
    }

    protected T Def<T>(string name) where T : Def => DefDatabase<T>.GetNamed(name);
    protected List<T> Defs<T>() where T : Def => DefDatabase<T>.AllDefsListForReading.ToList();

    protected Pawn Person(string who) => Colony.Person(who);

    protected void Keep(string key, Thing thing) => Memory["thing " + key] = thing == null ? "" : thing.thingIDNumber.ToString();

    protected T Kept<T>(string key) where T : Thing
    {
        if (!int.TryParse(Memory.TryGetValue("thing " + key), out int id)) return null;
        return Find.Maps.SelectMany(map => map.listerThings.AllThings).Concat(PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive).FirstOrDefault(thing => thing.thingIDNumber == id && !thing.Destroyed) as T;
    }

    protected int InStock(ThingDef def) => Colony.Stock(Map, def).Pieces();

    protected bool Take(ThingDef def, int amount)
    {
        if (amount <= 0 || InStock(def) < amount) return false;
        Colony.Take(Map, def, amount);
        return true;
    }
}

// The compiler puts Tick into every loop and method of a custom event.
public static class Guard
{
    private const int MaxSteps = 2_000_000;
    private const double MaxSeconds = 3;

    private static int steps;
    private static long started;

    internal static void Reset() => (steps, started) = (0, Stopwatch.GetTimestamp());

    public static void Tick()
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (++steps > MaxSteps || Stopwatch.GetElapsedTime(started).TotalSeconds > MaxSeconds) throw new TimeoutException("It took too long, probably a loop that never ends.");
    }
}

public class RunningEvent : IExposable
{
    public const int MaxDays = 6;

    public int id;
    public string code = "";
    public string title = "";
    public int startTick;
    public int nextHour;
    public int mapId;
    public bool ended;
    public Dictionary<string, string> memory = [];
    internal StoryEvent story;

    public Map Map => Find.Maps.Find(map => map.uniqueID == mapId);

    public float Points => Map == null ? 0 : Math.Clamp(StorytellerUtility.DefaultThreatPointsNow(Map) * GameMaster.Current.Rhythm.MaxStrength * (Find.Storyteller.difficulty.allowBigThreats ? 1 : 0.3f), StorytellerUtility.GlobalPointsMin(), StorytellerUtility.GlobalPointsMax);

    internal string Call(Action<StoryEvent> part)
    {
        Guard.Reset();
        try
        {
            part(story);
            return null;
        }
        catch (Exception e)
        {
            ended = true;
            string where = e.StackTrace?.Split('\n').FirstOrDefault(line => line.Contains(" Event.")) ?? "";
            return $"{e.GetType().Name}: {Text.Clean(e.Message, 300)} {Text.Clean(where, 160)}";
        }
    }

    // One character that XML can't hold would keep the player from saving at all.
    internal static string Savable(string text) => string.Concat((text ??= "").Where((c, i) => XmlConvert.IsXmlChar(c) || char.IsSurrogatePair(text, i) || i > 0 && char.IsSurrogatePair(text, i - 1)));

    public void ExposeData()
    {
        if (Scribe.mode == LoadSaveMode.Saving)
        {
            var clean = new Dictionary<string, string>();
            foreach (var (key, value) in memory) clean[Savable(key)] = Savable(value);
            memory = clean;
        }
        Scribe_Values.Look(ref id, "id");
        Scribe_Values.Look(ref code, "code", "");
        Scribe_Values.Look(ref title, "title", "");
        Scribe_Values.Look(ref startTick, "startTick");
        Scribe_Values.Look(ref nextHour, "nextHour");
        Scribe_Values.Look(ref mapId, "mapId");
        Scribe_Collections.Look(ref memory, "memory", LookMode.Value, LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit) memory ??= [];
    }
}

public class ChoiceLetter_Custom : ChoiceLetter
{
    public int run;
    public List<string> options = [];
    private bool answered;

    public override bool CanDismissWithRightClick => false;

    public override IEnumerable<DiaOption> Choices
    {
        get
        {
            if (ArchivedOnly) { yield return Option_Close; yield break; }
            foreach (string option in options) yield return new DiaOption(Colony.ForPlayer(Unwritten.Text.Clean(option, 120))) { resolveTree = true, action = () => Pick(option) };
            yield return Option_Postpone;
            if (options.All(option => Unwritten.Text.Clean(option, 120) == "")) yield return Option_Close; // Or the player would be stuck with it when its time runs out.
        }
    }

    public void Pick(string option)
    {
        if (answered) return;
        Withdraw();
        Workshop.Current?.Answer(run, title, option);
    }

    public void Withdraw()
    {
        answered = true;
        Find.LetterStack.RemoveLetter(this);
    }

    public override void Removed()
    {
        base.Removed();
        if (answered) return;
        answered = true;
        Workshop.Current?.Answer(run, title, "");
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref run, "run");
        Scribe_Collections.Look(ref options, "options", LookMode.Value);
        Scribe_Values.Look(ref answered, "answered");
        options ??= [];
    }
}
