#if DEBUG
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;

namespace Unwritten;

public partial class SelfTest
{
    private static readonly bool Bench = Environment.GetCommandLineArgs().Contains("-unwrittenbench");

    private static readonly Dictionary<string, (int calls, double total, double worst, long bytes)> Timed = [];
    private static string timing = "";

    private static void Start(out (long time, long bytes) __state) => __state = (Stopwatch.GetTimestamp(), GC.GetAllocatedBytesForCurrentThread());

    private static void Stop(MethodBase __originalMethod, (long time, long bytes) __state)
    {
        double ms = Stopwatch.GetElapsedTime(__state.time).TotalMilliseconds;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - __state.bytes;
        string name = $"{timing}{__originalMethod.DeclaringType.Name}.{__originalMethod.Name}";
        var so = Timed.GetValueOrDefault(name);
        Timed[name] = (so.calls + 1, so.total + ms, Math.Max(so.worst, ms), so.bytes + bytes);
    }

    private static IEnumerable Benchmark()
    {
        Set.program = FakeProgram;
        (Set.callLimit, Set.timeoutSeconds) = (1000, 30);
        for (int i = 0; i < 25; i++) SpawnNear(PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer), Map.Center, 20);
        var foods = DefDatabase<ThingDef>.AllDefs.Where(def => Steps.IsItem(def) && def.IsNutritionGivingIngestible).Take(20).ToList();
        for (int i = 0; i < 600; i++) GenPlace.TryPlaceThing(ThingMaker.MakeThing(foods[i % foods.Count]), Map.Center, Map, ThingPlaceMode.Near);
        yield return Ticks(200);

        string words = string.Join(" ", Enumerable.Repeat("Raiders came from the east, and Ann #123 held the door until help arrived.", 3));
        for (int i = 0; i < 5000; i++) Master.Record($"Line {i}: {words}", told: true);
        for (int i = 0; i < 5000; i++) Master.Log[i].tick -= (5000 - i) * GenDate.TicksPerDay / 50;
        SetField("condensedUntil", Master, Master.Log[0].tick);
        for (int i = 0; i < 200; i++) Master.Decide($"Decision {i}: {words}");
        for (int i = 0; i < 1500; i++) Master.Milestone($"Moment {i}: {words}");
        for (int i = 0; i < 1000; i++) ((List<long>)FieldOf("callTimes", Set)).Add(DateTime.UtcNow.AddDays(-3).Ticks);

        var harmony = new Harmony("Sy101.Unwritten.Bench");
        void Time(MethodBase part) => harmony.Patch(part, new(Start), new(Stop));
        Time(AccessTools.Constructor(typeof(Scan)));
        Time(AccessTools.GetDeclaredConstructors(typeof(Conversation), false).Single());
        foreach (var (type, name) in new[]
        {
            (typeof(GameMaster), nameof(GameMaster.GameComponentTick)), (typeof(GameMaster), nameof(GameMaster.GameComponentUpdate)), (typeof(GameMaster), nameof(GameMaster.ExposeData)),
            (typeof(Scan), nameof(Scan.Tick)), (typeof(Briefing), nameof(Briefing.Write)), (typeof(Briefing), nameof(Briefing.Lookup)),
            (typeof(Conversation), "Read"), (typeof(Settings), nameof(Settings.TryUseCall)), (typeof(Programs), nameof(Programs.Find)),
            (typeof(MainTabWindow_Story), nameof(MainTabWindow_Story.DoWindowContents)), (typeof(UnwrittenMod), nameof(UnwrittenMod.DoSettingsWindowContents)), (typeof(Alert_StandIn), nameof(Alert_StandIn.GetReport)),
            (typeof(Fights), nameof(Fights.Look)), (typeof(Fights), nameof(Fights.PawnEvent)), (typeof(Defences), nameof(Defences.Lookup)),
        }) Time(AccessTools.Method(type, name));

        for (int round = 0; round < 3; round++)
        {
            timing = round == 0 ? "first plan: " : "later plan: ";
            SayRaw("""{"lookups":[{"kind":"items","query":"some herbal medicine please"},{"kind":"events","query":"trader caravan arrives"},{"kind":"log","query":"raiders"},{"kind":"colonist","query":"nobody"}],"events":[],"rolls":[],"notes":"","reason":""}""");
            for (int i = 0; i < 2; i++)
                Say(Answer("""[{"title":"Gifts","in_hours":1,"steps":[{"do":"items","name":"herbal medicin","amount":3},{"do":"items","name":"simple meals","amount":3},{"do":"items","name":"steal","amount":9},{"do":"event","name":"RaidEnmy"},{"do":"illness","who":"random","name":"the flu"}]},{"title":"Fine","in_hours":20,"steps":[{"do":"letter","title":"Fine","text":"This part is fine."}]}]"""));
            yield return PlanRound();
        }

        timing = "playing: ";
        yield return Ticks(3 * GenDate.TicksPerHour);
        yield return Frames(60);

        ShowStory();
        foreach (var page in Enum.GetValues<MainTabWindow_Story.Page>())
        {
            (MainTabWindow_Story.page, MainTabWindow_Story.spoilers) = (page, true);
            yield return Frames(5);
            timing = $"{page}: ";
            yield return Frames(120);
            timing = "";
        }
        CloseStory();
        ShowSettings();
        foreach (var page in Enum.GetValues<UnwrittenMod.Page>())
        {
            OurMod.page = page;
            yield return Frames(5);
            timing = $"{page}: ";
            yield return Frames(120);
            timing = "";
        }
        CloseSettings();

        timing = "saving: ";
        for (int i = 0; i < 3; i++) GameDataSaveLoader.SaveGame("unwritten-bench");
        timing = "loading: ";
        GameDataSaveLoader.LoadGame("unwritten-bench");
        yield return 0;
        while (LongEventHandler.AnyEventNowOrWaiting) yield return 0;
        timing = "after loading: ";
        yield return QuietPlan();

        timing = "fighting: ";
        var enemy = PermanentEnemy();
        var raiders = Enumerable.Range(0, 80).Select(_ => (Pawn)GenSpawn.Spawn(PawnGenerator.GeneratePawn(PawnKindDefOf.Pirate, enemy), CellFinder.RandomEdgeCell(Map), Map)).ToList();
        Verse.AI.Group.LordMaker.MakeNewLord(enemy, new LordJob_AssaultColony(enemy), Map, raiders);
        yield return Ticks(2 * GenDate.TicksPerHour);
        yield return QuietPlan();
        Defences.Lookup("");
        harmony.UnpatchAll(harmony.Id);

        Check(Master.Log.Count == 5000 && Master.Problem == null, $"measured with {DefDatabase<ThingDef>.DefCount} things, {Catalog.Events.Count} events, {Map.mapPawns.FreeColonistsCount} colonists. Calls, average ms, worst ms, KB for each call:");
        foreach (var (name, (calls, total, worst, bytes)) in Timed.OrderBy(pair => pair.Key))
            Results.Add($"     {name,-60} {calls,7} {total / calls,10:0.0000} {worst,10:0.00} {bytes / 1024.0 / calls,10:0.0}");
    }
}
#endif
