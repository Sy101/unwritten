using HarmonyLib;

namespace Unwritten;

public class Truce : IExposable
{
    private const int Pause = 3 * GenDate.TicksPerDay;

    public Faction faction;
    public int end;
    public bool over;

    public string Name => Text.Clean(faction.Name, 40);
    public int FreeFrom => end + Pause;
    private bool Holds => !over && Now < end && !faction.defeated && faction.HostileTo(Faction.OfPlayer);

    public static Truce Running => GameMaster.Current?.Truces.Find(truce => truce.Holds);

    public static bool Protects(IIncidentTarget target, Faction from) => from != null && target is Map { IsPlayerHome: true } && Running?.faction == from;

    public static void Tend(GameMaster master)
    {
        foreach (var truce in master.Truces.Where(truce => !truce.over && !truce.Holds))
        {
            truce.Stop();
            master.Note(new("Unwritten.TruceOver", truce.Name));
        }
        master.Truces.RemoveAll(truce => truce.over && Now >= truce.FreeFrom);
    }

    public static void Attacked(Faction faction)
    {
        if (Running is not { } truce || truce.faction != faction) return;
        truce.Stop();
        Steps.TellBroken(truce);
        GameMaster.Current.PlanSoon();
    }

    private void Stop() => (over, end) = (true, Math.Min(end, Now));

    public void ExposeData()
    {
        Scribe_References.Look(ref faction, "faction");
        Scribe_Values.Look(ref end, "end");
        Scribe_Values.Look(ref over, "over");
    }
}

public static partial class Steps
{
    private static Phrase FindTruce(JsonObject step, int when, out Faction faction)
    {
        faction = Colony.Faction(step.Str("faction"), out var problem);
        if (faction == null) return problem;
        string name = CleanName(faction.Name);
        if (faction.defeated) return new("Unwritten.Defeated", name);
        if (!faction.def.humanlikeFaction || faction.temporary) return new("Unwritten.NoTruceEver", name);
        if (Truce.Running is { } running && when < running.end) return TruceHolds(running);
        var them = faction;
        return GameMaster.Current.Truces.Find(truce => truce.faction == them && when < truce.FreeFrom) is { } last
            ? new("Unwritten.TruceTooSoon", name, $"{Conversation.Hours(last.FreeFrom - Now)}") : null;
    }

    private static Phrase TruceHolds(Truce truce) => new("Unwritten.TruceHolds", truce.Name, $"{Conversation.Hours(truce.end - Now)}");

    private static Phrase NoEnemy(Faction faction) => faction.HostileTo(Faction.OfPlayer) ? null : new("Unwritten.NoTruceNeeded", CleanName(faction.Name));

    private static Phrase KeptAway(IncidentWorker worker, Faction faction, IIncidentTarget target, int when) =>
        worker is IncidentWorker_RaidEnemy && Truce.Protects(target, faction) && when < Truce.Running.end ? TruceHolds(Truce.Running) : null;

    private static void CheckTruce(JsonObject step, Check check)
    {
        Range(step, check, "hours", 24, 120, 72);
        var problem = FindTruce(step, check.Tick, out var faction);
        // Also inside a choice, because the player may pay for it.
        if (problem == null && check.Today && !check.Swayed.Contains(faction.Name)) problem = NoEnemy(faction);
        if (problem != null) check.Fail(problem.English);
        else step["faction"] = faction.Name;
    }

    private static Outcome RunTruce(JsonObject step, Scene scene)
    {
        if ((FindTruce(step, Now, out var faction) ?? NoEnemy(faction)) is { } problem) return scene.Fail(problem);
        string name = CleanName(faction.Name);
        if (Find.Maps.Any(map => map.mapPawns.SpawnedPawnsInFaction(faction).Any(pawn => !pawn.Downed && !pawn.IsPrisoner)))
        {
            scene.WaitsFor = new("Unwritten.StillFighting", name);
            return Outcome.Later;
        }
        int ticks = Hours(step.Num("hours") ?? 72), end = Now + ticks;
        scene.Master.StartTruce(faction, end);
        string date = GenDate.DateFullStringWithHourAt(GenDate.TickGameToAbs(end), Find.WorldGrid.LongLatOf(scene.Map.Tile));
        SendLetter(new Phrase("Unwritten.TruceBegins", name), new Phrase("Unwritten.TruceBegins.Text", name, date, ticks.ToStringTicksToPeriod()), LetterDefOf.PositiveEvent, about: faction);
        return Outcome.Done;
    }

    public static void TellBroken(Truce truce) =>
        SendLetter(new Phrase("Unwritten.TruceBroken"), new Phrase("Unwritten.TruceBroken.Text", truce.Name), LetterDefOf.NegativeEvent, about: truce.faction);

    // shortcut: a delay inside a chance does not count for what comes after it, change that if raids are wrongly refused.
    private static IEnumerable<(string faction, int tick)> Raids(IEnumerable<(JsonObject step, int tick)> steps) => steps.SelectMany(each =>
        Kind(each.step) == "event" && DefDatabase<IncidentDef>.GetNamedSilentFail(each.step.Str("name"))?.Worker is IncidentWorker_RaidEnemy ? [(each.step.Str("faction"), each.tick)]
        : ((string[])["steps", "otherwise"]).SelectMany(inner => Raids(Times(each.step[inner] as JsonArray ?? [], inner == "steps" ? each.tick : TimeUp(each.step, each.tick, each.tick).soonest, soonest: true))));

    public static bool RaidsBefore(Planned item, Faction faction, int end) => Raids(Times(Json.Array(item.steps), item.tick, soonest: true)).Any(raid => raid.faction == faction.Name && raid.tick < end);

    private static void CheckTrucesKept(JsonArray steps, Check check)
    {
        var timed = Times(steps, 0, soonest: true).ToList();
        foreach (var (step, tick) in timed.Where(each => Kind(each.step) == "truce"))
            if (Raids(timed.SkipWhile(each => each.step != step)).Any(raid => raid.faction == step.Str("faction") && raid.tick < tick + Hours(step.Num("hours") ?? 72)))
                check.Fail($"{Text.Clean(step.Str("faction"), 40)} can't raid during its own truce. Leave out the raid or the truce");
    }
}

[HarmonyPatch(typeof(IncidentWorker_RaidEnemy))]
public static class TruceHook
{
    [HarmonyPostfix, HarmonyPatch(nameof(IncidentWorker_RaidEnemy.FactionCanBeGroupSource))]
    private static void WhenTheGamePicks(Faction f, IncidentParms parms, ref bool __result) => __result = __result && !Truce.Protects(parms.target, f);

    // With a faction already set, the game doesn't ask the method above. The player accepted a quest with its raids.
    [HarmonyPrefix, HarmonyPatch("TryResolveRaidFaction")]
    private static bool WhenItIsSet(IncidentParms parms, ref bool __result)
    {
        if (parms.quest != null || !Truce.Protects(parms.target, parms.faction)) return true;
        return __result = false;
    }
}

// Every way into a settlement or camp ends here with this reason, also by pod, and also if they were hostile before.
[HarmonyPatch(typeof(Faction), nameof(Faction.TryAffectGoodwillWith))]
public static class AttackHook
{
    private static void Postfix(Faction __instance, Faction other, HistoryEventDef reason)
    {
        if (reason != HistoryEventDefOf.AttackedSettlement || !__instance.IsPlayer) return;
        try { Truce.Attacked(other); }
        catch (Exception e) { Log.Warning("[Unwritten] Could not tell that a truce was broken. " + e); }
    }
}
