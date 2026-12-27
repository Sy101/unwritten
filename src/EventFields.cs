using System.Reflection;
using HarmonyLib;
using RimWorld.Planet;
using UnityEngine;

namespace Unwritten;

// The game takes a trader, animal or leader it is given without asking whether they can come.
public static partial class Steps
{
    private static readonly MethodInfo TraderChance = AccessTools.Method(typeof(IncidentWorker_TraderCaravanArrival), "TraderKindCommonality"),
        ShipCanCome = AccessTools.Method(typeof(IncidentWorker_OrbitalTraderArrival), "CanSpawn"), CanArriveManhunter = AccessTools.Method(typeof(AggressiveAnimalIncidentUtility), "CanArriveManhunter");

    private static bool RunsAs<T>(IncidentWorker worker) where T : IncidentWorker => worker is T && AccessTools.Method(worker.GetType(), "TryExecuteWorker").DeclaringType == typeof(T);

    private static List<TraderKindDef> Traders(IncidentWorker worker, Faction faction, Map map) => (worker is IncidentWorker_OrbitalTraderArrival
        ? DefDatabase<TraderKindDef>.AllDefs.Where(kind => kind.CalculatedCommonality > 0 && (bool)ShipCanCome.Invoke(worker, [map, kind]))
        : faction.def.caravanTraderKinds.Where(kind => (float)TraderChance.Invoke(worker, [kind, map, faction]) > 0)).ToList();

    public static string TradersOf(Faction faction, Map map) => Listed(Traders(IncidentDefOf.TraderCaravanArrival.Worker, faction, map));

    private static string Listed(IEnumerable<Def> defs) => string.Join(", ", defs.Take(12).Select(Catalog.Describe)) is { Length: > 0 } list ? list : "none";

    private static List<PawnKindDef> Manhunters => DefDatabase<PawnKindDef>.AllDefs.Where(kind => (bool)CanArriveManhunter.Invoke(null, [kind])).ToList();

    private static bool BearsTheWeather(PawnKindDef kind, Map map) => !map.Tile.Valid || Find.World.tileTemperatures.SeasonAndOutdoorTemperatureAcceptableFor(map.Tile, kind.race);

    // No weight if two are already too strong, or if a hundred would come.
    private static bool Fits(PawnKindDef kind, float points, Map map) => AggressiveAnimalIncidentUtility.AnimalWeight(kind, points) > 0 && BearsTheWeather(kind, map);

    private static void CheckFields(JsonObject step, IncidentDef incident, Check check)
    {
        CheckTrader(step, incident, check);
        CheckAnimal(step, incident, check);
        CheckLeader(step, incident, check);
    }

    private static void CheckTrader(JsonObject step, IncidentDef incident, Check check)
    {
        string wanted = step.Str("trader");
        step.Remove("trader");
        if (wanted == "") return;
        var faction = Colony.Faction(step.Str("faction"));
        if (!RunsAs<IncidentWorker_OrbitalTraderArrival>(incident.Worker) && (incident.Worker is not IncidentWorker_TraderCaravanArrival || faction == null))
        {
            check.Fail("trader is only for TraderCaravanArrival with a faction, and for OrbitalTraderArrival");
            return;
        }
        if (Colony.Place(step.Str("target"), check.Map) is not Map map) return;
        var kinds = Traders(incident.Worker, faction, map);
        if (Colony.Match(wanted, kinds, out _) is { } kind) step["trader"] = kind.defName;
        else check.Fail($"no trader \"{Text.Clean(wanted, 40)}\" can come{(faction == null ? "" : " from " + CleanName(faction.Name))}. Possible: {Listed(kinds)}");
    }

    private static void CheckAnimal(JsonObject step, IncidentDef incident, Check check)
    {
        string wanted = step.Str("animal");
        step.Remove("animal");
        if (wanted == "") return;
        if (!RunsAs<IncidentWorker_AggressiveAnimals>(incident.Worker)) { check.Fail("animal is only for ManhunterPack"); return; }
        if (Colony.Place(step.Str("target"), check.Map) is not Map map) return;
        var all = Manhunters;
        float points = ParmsFor(incident, map, step, out float normal).points;
        string possible = "Possible now: " + Listed(all.Where(kind => Fits(kind, points, map)).OrderByDescending(kind => map.Biomes.Any(biome => biome.CommonalityOfAnimal(kind) > 0)));
        if (Colony.Match(wanted, all, out string hint) is not { } animal) { check.Fail($"\"{Text.Clean(wanted, 40)}\" is no animal that can come as a manhunter.{hint} {possible}"); return; }
        step["animal"] = animal.defName;
        if (!check.Soon || Fits(animal, points, map)) return;
        check.Fail($"{animal.defName} can't come: " + (!BearsTheWeather(animal, map) ? "it is too hot or too cold here for them"
            : animal.combatPower * 2 > points ? $"at least two come, which takes strength {Mathf.Ceil(animal.combatPower * 200 / normal) / 100:0.##}, and the most is {GameMaster.Current.Rhythm.MaxStrength:0.##}"
            : "they are so weak that a hundred would come") + ". " + possible);
    }

    private static void CheckLeader(JsonObject step, IncidentDef incident, Check check)
    {
        bool wanted = step.Bool("leader");
        step.Remove("leader");
        if (!wanted) return;
        string name = step.Str("faction");
        if (name == "" || incident.Worker is not (IncidentWorker_Raid or IncidentWorker_VisitorGroup)) { check.Fail("leader is only for raids and VisitorGroup, with a faction"); return; }
        var faction = Comer(incident, name, out _);
        if (faction.leader is not { RaceProps.Humanlike: true } leader) { check.Fail($"{CleanName(faction.Name)} has no leader who could come, so leave leader out"); return; }
        step["leader"] = Colony.Tag(leader);
        if (!check.Soon || WrongFaction(incident.Worker, faction) != null || Colony.Place(step.Str("target"), check.Map) is not { } target) return;
        var parms = ParmsFor(incident, target, step, out float normal);
        parms.faction = faction;
        if (Hindrance(incident.Worker, parms, step, MostPoints(normal)) is { } problem) check.Fail($"{problem}. Change that or leave leader out");
    }

    private static Phrase ChooseWhat(JsonObject step, IncidentWorker worker, IncidentParms parms)
    {
        if (step.Str("trader") is { Length: > 0 } trader)
        {
            parms.traderKind = Traders(worker, parms.faction, (Map)parms.target).Find(kind => kind.defName == trader);
            if (parms.traderKind == null) return new("Unwritten.TraderCantCome", DefDatabase<TraderKindDef>.GetNamedSilentFail(trader)?.label ?? trader);
        }
        if (step.Str("animal") is { Length: > 0 } animal)
        {
            parms.pawnKind = Manhunters.Find(kind => kind.defName == animal);
            if (parms.pawnKind == null || !Fits(parms.pawnKind, parms.points, (Map)parms.target)) return new("Unwritten.AnimalCantCome", parms.pawnKind?.label ?? animal);
        }
        return null;
    }

    private static bool WithLeader(JsonObject step) => step.Str("leader") != "";

    private static Phrase WhyNoLeader(IncidentWorker worker, Faction faction, string wanted) =>
        faction.leader is { Dead: false, Downed: false, ParentHolder: null } leader && wanted.EndsWith("#" + leader.thingIDNumber) && leader.Faction == faction && Find.WorldPawns.Contains(leader)
        && !PawnUtility.IsKidnappedPawn(leader) && !QuestUtility.IsReservedByQuestOrQuestBeingGenerated(leader) && !(worker is IncidentWorker_Raid && leader.WorkTagIsDisabled(WorkTags.Violent))
            ? null : new("Unwritten.LeaderCantCome", wanted.Split(" #")[0], CleanName(faction.Name));

    private static float Power(Pawn pawn) => pawn.kindDef.combatPower * (pawn.genes?.Xenotype?.combatPowerFactor ?? 1);

    // The game itself never goes below this, whatever the points (AdjustedRaidPoints).
    private static float Least(float minimum) => minimum * 1.05f;

    private static bool LeavesRoomFor(Pawn leader, RaidStrategyDef tactic, PawnsArrivalModeDef arrival, IncidentParms parms) =>
        IncidentWorker_Raid.AdjustedRaidPoints(parms.points, arrival, tactic, parms.faction, PawnGroupKindDefOf.Combat, parms.target) - Power(leader) >= Least(tactic.Worker.MinimumPoints(parms.faction, PawnGroupKindDefOf.Combat));

    private static Pawn coming;

    public static bool LeaderMissing => coming != null;

    private static IDisposable Bring(Pawn leader)
    {
        coming = leader;
        return new WayHome(leader);
    }

    private sealed class WayHome(Pawn leader) : IDisposable
    {
        public void Dispose()
        {
            coming = null;
            if (leader is { Spawned: false, Destroyed: false, ParentHolder: null } && !Find.WorldPawns.Contains(leader)) Find.WorldPawns.PassToWorld(leader, PawnDiscardDecideMode.KeepForever);
        }
    }

    [HarmonyPatch(typeof(PawnGroupMakerUtility), nameof(PawnGroupMakerUtility.GeneratePawns))]
    private static class LeaderHook
    {
        private static void Postfix(PawnGroupMakerParms parms, ref IEnumerable<Pawn> __result)
        {
            if (coming == null || parms.faction != coming.Faction) return;
            // The game makes the people only when the list is read, so it still sees these points.
            parms.points = Math.Max(parms.points - Power(coming), Least(parms.raidStrategy?.Worker.MinimumPoints(parms.faction, parms.groupKind) ?? parms.faction.def.MinPointsToGeneratePawnGroup(parms.groupKind)));
            var group = __result.ToList();
            __result = group;
            if (group.Count == 0) return;
            if (!group.Contains(coming))
            {
                PawnGenerator.RedressPawn(coming, new PawnGenerationRequest(coming.kindDef, coming.Faction, PawnGenerationContext.NonPlayer, parms.tile));
                Find.WorldPawns.RemovePawn(coming);
                group.Add(coming); // Last, because the first ones are those the tactic needs.
            }
            coming = null;
        }
    }
}
