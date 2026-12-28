namespace Unwritten;

public class Remarks : IExposable
{
    // What each of them means stands in Protocol.Rules. The first one that holds is said.
    private static readonly string[] Kinds = ["survived", "hurt", "sick", "food_low", "mood_low", "idle", "quiet"];
    private const int MaxLength = 120; // The game shows it on a single line.
    private const int Remembered = 4;
    private const int TicksBetween = 8 * GenDate.TicksPerHour;

    private Dictionary<string, string> waiting = [];
    private List<string> said = [];
    private int since, last = -GenDate.TicksPerDay;

    public IReadOnlyDictionary<string, string> Waiting => waiting;
    public IReadOnlyList<string> Said => said;

    // One that can't be used is left out without a word, because no plan may fail or be corrected over it.
    public static Dictionary<string, string> Read(JsonObject answer)
    {
        var good = new Dictionary<string, string>();
        foreach (var entry in answer.List("remarks"))
            if (Kinds.Contains(entry.Str("when")) && entry.Said("text", MaxLength + 1) is { Length: > 0 and <= MaxLength } text && !SaysTooMuch(text)) good.TryAdd(entry.Str("when"), text);
        return good;
    }

    // Written before it happens, so a name or a number would be a guess.
    private static bool SaysTooMuch(string text) => text.Any(char.IsDigit) || Colony.People().Any(pawn => Text.Mentions(text, Text.Clean(pawn.LabelShort, 30)));

    public void Take(GameMaster master, Dictionary<string, string> remarks)
    {
        since = Now;
        waiting = remarks;
        foreach (string old in Going(master)) waiting.Remove(old);
    }

    public void Drop() => waiting.Clear();

    public void Tend(GameMaster master)
    {
        if (waiting.Count == 0 || Now - last < TicksBetween || !Settings.Current.remarks || !master.AiInCharge || !Calm(master)) return;
        if (Going(master) is not [var when, ..] || !waiting.Remove(when, out string text)) return;
        last = Now;
        said.Add(text);
        if (said.Count > Remembered) said.RemoveAt(0);
        Phrase line = new("Unwritten.TitleAndWhy", (string)Find.Storyteller.def.LabelCap, text);
        // Not in the game's archive, because other mods read there what happened in the colony.
        Messages.Message(line.Shown, MessageTypeDefOf.SilentInput, historical: false);
        master.Decide(line);
    }

    private static bool Calm(GameMaster master) => master.Fights.All.All(fight => fight.over)
        && Find.Maps.All(map => map.dangerWatcher.DangerRating == StoryDanger.None && !map.fireWatcher.LargeFireDangerPresent);

    private List<string> Going(GameMaster master) => Briefing.Safely("what a remark is about", () => Kinds.Where(kind => waiting.ContainsKey(kind) && Holds(kind, master)).ToList()) ?? [];

    private bool Holds(string kind, GameMaster master)
    {
        if (Colony.Home is not { } map) return false;
        var people = map.mapPawns.FreeColonistsSpawned.Where(pawn => pawn.IsFreeNonSlaveColonist && !pawn.IsQuestLodger()).ToList();
        return kind switch
        {
            "survived" => master.Fights.All.Any(fight => fight is { over: true, home: true, Verdict: Verdict.Easy } && Now - fight.lastDanger < 3 * GenDate.TicksPerHour),
            "hurt" => people.Any(pawn => pawn.health.hediffSet.BleedRateTotal > 0.01f),
            "sick" => people.Any(pawn => pawn.health.hediffSet.AnyHediffMakesSickThought),
            "food_low" => people.Count > 0 && Briefing.DaysOfFood(map) < 2 && Briefing.DaysOfFood(map) + Briefing.LooseFood(map) / Briefing.Eaten(map) < 2,
            "mood_low" => people.Any(pawn => !pawn.InMentalState && Colony.MoodAllows(pawn) != MentalBreakIntensity.None),
            "idle" => people.Any(pawn => pawn.mindState.IsIdle),
            _ => people.Count > 0 && Now - Math.Max(since, master.Log.LastOrDefault(line => line.told)?.tick ?? 0) >= 8 * GenDate.TicksPerHour
                && map.gameConditionManager.ActiveConditions.Count + Find.World.gameConditionManager.ActiveConditions.Count == 0 && !people.Any(pawn => pawn.InMentalState)
                && !Kinds.Any(other => other is not ("quiet" or "idle") && Holds(other, master)),
        };
    }

    public void ExposeData()
    {
        Scribe_Collections.Look(ref waiting, "waiting", LookMode.Value, LookMode.Value);
        Scribe_Collections.Look(ref said, "said", LookMode.Value);
        Scribe_Values.Look(ref since, "since");
        Scribe_Values.Look(ref last, "last", -GenDate.TicksPerDay);
        if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
        waiting ??= [];
        said ??= [];
    }
}
