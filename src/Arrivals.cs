using UnityEngine;

namespace Unwritten;

// The game never asks whether a faction it is given can come: a friend sent to raid is silently replaced by somebody else.
public static partial class Steps
{
    private static Phrase WrongFaction(IncidentWorker worker, Faction faction)
    {
        string problem = faction.defeated ? "Unwritten.Defeated" : worker switch
        {
            IncidentWorker_RaidEnemy => faction.HostileTo(Faction.OfPlayer) ? null : "Unwritten.NotHostile",
            IncidentWorker_RaidFriendly => faction.PlayerRelationKind == FactionRelationKind.Ally ? null : "Unwritten.NotAlly",
            _ => faction.HostileTo(Faction.OfPlayer) ? "Unwritten.NotInPeace" : null,
        };
        return problem == null ? null : new(problem, CleanName(faction.Name));
    }

    private static Phrase Hindrance(IncidentWorker worker, IncidentParms parms, JsonObject step, float mostPoints)
    {
        // This asks the code of other mods, and one of them must not cost the AI its whole plan.
        try { return FindHindrance(worker, parms, step, mostPoints); }
        catch (Exception e)
        {
            Log.WarningOnce($"[Unwritten] {worker.def.defName} failed while checking who can come. {e}", worker.def.shortHash ^ 0x51A4);
            return new("Unwritten.CantComeNow", CleanName(parms.faction.Name));
        }
    }

    private static Phrase FindHindrance(IncidentWorker worker, IncidentParms parms, JsonObject step, float mostPoints)
    {
        var faction = parms.faction;
        string name = CleanName(faction.Name);
        if (parms.target is not Map map) return new("Unwritten.OnlyToMaps", name);
        if (!((IncidentWorker_PawnsArrive)worker).FactionCanBeGroupSource(faction, parms))
        {
            var bearable = faction.def.allowedArrivalTemperatureRange;
            return !bearable.Includes(map.mapTemperature.OutdoorTemp) || !bearable.Includes(map.mapTemperature.SeasonalTemp) ? new("Unwritten.BadTemperature", name)
                : worker is IncidentWorker_RaidEnemy && GenDate.DaysPassedSinceSettle < faction.def.earliestRaidDays ? new("Unwritten.NotBeforeDay", name, $"{faction.def.earliestRaidDays:0}")
                : new("Unwritten.CantComeNow", name);
        }
        bool led = WithLeader(step);
        if (led && WhyNoLeader(worker, faction, step.Str("leader")) is { } absent) return absent;
        if (worker is not IncidentWorker_RaidEnemy || parms.points <= 0) return null;
        float least = faction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat);
        if (led) least = Least(least) + Power(faction.leader);
        if (least > mostPoints) return led ? new("Unwritten.TooWeakForLeader", name) : new("Unwritten.TooFewPoints", name, $"{least:0}", $"{mostPoints:0}");
        parms.points = Math.Max(parms.points, least);

        var ways = DefDatabase<RaidStrategyDef>.AllDefs.Where(tactic => tactic.Worker.CanUseWith(parms, PawnGroupKindDefOf.Combat))
            .SelectMany(tactic => (tactic.arriveModes ?? []).Where(arrival => arrival.Worker.CanUseWith(parms)).Select(arrival => (tactic, arrival))).ToList();
        if (ways.Count == 0) return new("Unwritten.NoWayToAttack", name);
        if (led) ways.RemoveAll(way => !LeavesRoomFor(faction.leader, way.tactic, way.arrival, parms));
        if (ways.Count == 0) return new("Unwritten.TooWeakForLeader", name);
        string wantedTactic = step.Str("tactic"), wantedArrival = step.Str("arrival");
        if (wantedTactic == "" && wantedArrival == "" && !led) return null;
        var fitting = ways.Where(way => (wantedTactic == "" || way.tactic.defName == wantedTactic) && (wantedArrival == "" || way.arrival.defName == wantedArrival)).ToList();
        if (fitting.Count == 0)
            return new("Unwritten.NotLikeThat", name, string.Join("; ", ways.GroupBy(way => way.tactic).Select(group => $"{group.Key.defName} with {group.Select(way => way.arrival.defName).Listed()}")));
        // Some never come by themselves with this few points, but the AI asked for it.
        (parms.raidStrategy, parms.raidArrivalMode) = fitting.RandomElementByWeight(way =>
            Mathf.Max(way.tactic.Worker.SelectionWeightForFaction(map, faction, parms.points) * way.arrival.Worker.GetSelectionWeight(parms), 0.001f));
        return null;
    }

    // The game hides the mechanoids from the player's list of factions, but they raid like the others.
    public static Faction Mechanoids => Faction.OfMechanoids is { HasName: true } mechs ? mechs : null;

    private static Faction Comer(IncidentDef incident, string name, out Phrase problem)
    {
        problem = null;
        return incident.Worker is IncidentWorker_RaidEnemy && Mechanoids is { } mechs && ((string[])[mechs.Name, mechs.def.label, mechs.def.pawnsPlural]).Any(each => Text.Likeness(each, name) >= 0.8f)
            ? mechs : Colony.Faction(name, out problem);
    }

    private static float MostPoints(float normal) => Points(normal, new JsonObject { ["strength"] = 100 }, normal);

    public static bool CanCome(IncidentDef incident, Faction faction, IIncidentTarget target)
    {
        var parms = StorytellerUtility.DefaultParmsNow(incident.category, target);
        parms.faction = faction;
        return WrongFaction(incident.Worker, faction) == null && Hindrance(incident.Worker, parms, [], MostPoints(parms.points)) == null;
    }

    private static void CheckWho(JsonObject step, IncidentDef incident, Check check)
    {
        string wanted = step.Str("faction");
        foreach (string field in (string[])["faction", "tactic", "arrival"]) if (step.Str(field) == "") step.Remove(field);
        bool way = step["tactic"] != null || step["arrival"] != null;
        if (way && (wanted == "" || incident.Worker is not IncidentWorker_RaidEnemy)) { check.Fail("tactic and arrival are only for enemy raids with a faction"); return; }
        if (wanted == "") return;
        if (!Catalog.TakesFaction(incident))
        {
            check.Fail($"{incident.defName} never lets anyone choose who comes, so leave faction out. Events with a faction: {Catalog.Events.Where(Catalog.TakesFaction).Take(12).Select(def => def.defName).Listed()}");
            return;
        }
        var faction = Comer(incident, wanted, out var problem);
        if (faction == null) { check.Fail(problem.English); return; }
        step["faction"] = faction.Name;
        // Small models also write the arrival here.
        if (Colony.Match(step.Str("tactic"), DefDatabase<RaidStrategyDef>.AllDefs, out _) == null && Colony.Match(step.Str("tactic"), DefDatabase<PawnsArrivalModeDef>.AllDefs, out _) is { } misplaced
            && (step["arrival"] == null || Text.IsPlain(misplaced.defName, Text.Plain(step.Str("arrival")))))
        {
            step["arrival"] = misplaced.defName;
            step.Remove("tactic");
        }
        WayTo<RaidStrategyDef>(step, "tactic", check);
        WayTo<PawnsArrivalModeDef>(step, "arrival", check);

        problem = WrongFaction(incident.Worker, faction);
        bool canChangeSides = !faction.defeated && !(faction.def.permanentEnemy && incident.Worker is not IncidentWorker_RaidEnemy);
        if (problem != null && canChangeSides && (!check.Soon || check.Swayed.Contains(faction.Name))) return;
        var target = Colony.Place(step.Str("target"), check.Map);
        problem ??= KeptAway(incident.Worker, faction, target, check.Tick);
        if (problem == null && check.Soon && target != null)
        {
            var parms = ParmsFor(incident, target, step, out float normal);
            parms.faction = faction;
            problem = Hindrance(incident.Worker, parms, step, MostPoints(normal));
        }
        if (problem == null) return;
        var others = Colony.Factions.Where(other => other != faction && CanCome(incident, other, target ?? check.Map)).Take(6).Select(other => CleanName(other.Name)).ToList();
        check.Fail($"{problem}. {(others.Count > 0 ? "Who could come now: " + others.Listed() : "No faction you can name could come now")}");
    }

    private static void WayTo<T>(JsonObject step, string field, Check check) where T : Def
    {
        if (step[field] != null) Name(step, check, DefDatabase<T>.AllDefs, $"no {field} of a raid", field);
    }

    public static IEnumerable<string> Swayed(IEnumerable<JsonObject> steps) => Everything(steps).Where(step => Kind(step) == "goodwill").Select(step => step.Str("name"));

    private static IEnumerable<JsonObject> Everything(IEnumerable<JsonObject> steps) => steps.SelectMany(step =>
        Everything(Branches(step).Concat(step.List("choices").SelectMany(choice => choice.List("steps")))).Prepend(step));
}
