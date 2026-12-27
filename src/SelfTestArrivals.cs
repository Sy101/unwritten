#if DEBUG

namespace Unwritten;

public partial class SelfTest
{
    private class OwnRaiders : IncidentWorker_RaidEnemy
    {
        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            parms.faction = Faction.OfMechanoids;
            return base.TryExecuteWorker(parms);
        }
    }

    private class LouderRaiders : IncidentWorker_RaidEnemy
    {
        protected override string GetLetterLabel(IncidentParms parms) => "Loud " + parms.faction.Name;
    }

    private static IEnumerable WhoComes()
    {
        foreach (var condition in Map.gameConditionManager.ActiveConditions.ToList()) condition.End();
        IncidentDef[] visits = [IncidentDefOf.RaidEnemy, IncidentDefOf.RaidFriendly, IncidentDefOf.TraderCaravanArrival, IncidentDefOf.VisitorGroup, IncidentDefOf.TravelerGroup];
        void Calm()
        {
            NoThreats();
            foreach (var def in visits) Map.StoryState.lastFireTicks.Remove(def);
            DestroyPawns(Map, pawn => pawn.Faction is { IsPlayer: false } && !pawn.IsPrisonerOfColony);
            foreach (var pod in Map.listerThings.AllThings.Where(thing => thing is Skyfaller or ActiveTransporter).ToList()) pod.Destroy();
            SetField("lastUpdateTick", Map.dangerWatcher, -10000);
            SetField("lastColonistHarmedTick", Map.dangerWatcher, -10000);
        }
        Faction Called(string name) => Find.FactionManager.AllFactionsVisible.First(faction => faction.Name == name);
        var (north, south, knives) = (Called("Northern Pact"), Called("Southern League"), Called("Red Knives"));
        var (tieNorth, tieSouth) = (north.PlayerRelationKind, south.PlayerRelationKind);
        SetTie(north, FactionRelationKind.Hostile);
        SetTie(south, FactionRelationKind.Neutral);
        float scale = Find.Storyteller.difficulty.threatScale;
        void Strength(float points)
        {
            for (Find.Storyteller.difficulty.threatScale = 0.01f; StorytellerUtility.DefaultThreatPointsNow(Map) < points; Find.Storyteller.difficulty.threatScale *= 1.03f) { }
        }
        Strength(300);
        Calm();
        // The braces in Ann's name break the game's own letters when a trader turns out to be related.
        foreach (var pawn in Map.mapPawns.FreeColonists.Where(pawn => pawn.Name.ToStringFull.Contains('{'))) pawn.Name = new NameTriple("Ann", "Ann", "Smith");
        var scan = new Scan();
        while (!scan.Tick()) yield return 0;

        string Event(string name, Faction who, string more = "") => EventStep(name, $",\"faction\":\"{who?.Name}\"{more}");
        string Raid(Faction who, string more = "") => Event("RaidEnemy", who, more);
        string later = DelayStep(30) + ",";
        string Problems(string steps) => string.Join("; ", Mistakes(Json.Array($"[{steps}]"), new Check(scan, Map)));
        void Refused(string steps, string what, params string[] because)
        {
            string problems = Problems(steps);
            Check(because.All(problems.Contains), $"{what}: {problems}");
        }
        List<Faction> Come(string step, string title = "Who comes")
        {
            Calm();
            var steps = Json.Array($"[{step}]");
            Mistakes(steps, new Check(scan, Map) { InChoice = true });
            var here = Map.mapPawns.AllPawnsSpawned.ToHashSet();
            Steps.RunList(steps, SceneUntil(title));
            return Map.mapPawns.AllPawnsSpawned.Where(pawn => !here.Contains(pawn)).Select(pawn => pawn.Faction).Distinct().ToList();
        }
        string Names(IEnumerable<Faction> factions) => Commas(factions.Select(faction => faction?.Name ?? "nobody's"));
        string LastEvent() => Master.Log.Last(line => line.text.StartsWith("[")).text;

        var takes = DefDatabase<IncidentDef>.AllDefs.Where(Catalog.TakesFaction).ToList();
        Check(visits.All(takes.Contains) && !takes.Any(def => def.Worker is IncidentWorker_OrbitalTraderArrival or IncidentWorker_Ambush or IncidentWorker_CaravanDemand or IncidentWorker_CaravanMeeting
            or IncidentWorker_CaravanArrivalTributeCollector or IncidentWorker_PsychicRitualSiege or IncidentWorker_ShamblerAssault), "events that let the AI choose who comes: " + DefNames(takes));
        Check(Catalog.TakesFaction(new IncidentDef { workerClass = typeof(LouderRaiders) }) && !Catalog.TakesFaction(new IncidentDef { workerClass = typeof(OwnRaiders) }), "so do raids of other mods, but not those that bring their own people");
        Refused(later + Event("OrbitalTraderArrival", south), "an event that ignores the faction is refused", "leave faction out", "TraderCaravanArrival");

        foreach (var raiders in (Faction[])[north, knives, north])
        {
            var came = Come(Raid(raiders, ""","arrival":"EdgeWalkIn","title":"Old quarrel","text":"They are back." """));
            Check(came.SequenceEqual([raiders]) && LastEvent() == $"[RaidEnemy by {raiders.Name}, started by you]", $"a raid by {raiders.Name} is theirs: {Names(came)}, {LastEvent()}");
        }
        foreach (string visit in (string[])["TraderCaravanArrival", "VisitorGroup", "TravelerGroup"])
        {
            var came = Come(Event(visit, south));
            Check(came.Contains(south) && came.All(faction => faction == south || faction == null) && LastEvent() == $"[{visit} by Southern League, started by you]", $"{visit} by a chosen faction: {Names(came)}, {LastEvent()}, {Master.Decisions.LastOrDefault()?.text}");
        }
        var any = Come(EventStep("TraderCaravanArrival")).Find(faction => faction != null);
        Check(any != null && LastEvent() == $"[TraderCaravanArrival by {any.Name}, started by you]", "the log names them too when the game picked them: " + LastEvent());

        Calm();
        Check(Problems(Raid(north)) == "" && Problems(Event("TraderCaravanArrival", south)) == "", $"who can come is accepted: {Problems(Raid(north))} {Problems(Event("TraderCaravanArrival", south))}");
        Refused(Raid(south), "a raid by someone who isn't hostile is refused", "Southern League is not hostile", "Who could come now: ");
        Refused(Event("TraderCaravanArrival", north), "so is trade with an enemy", "Northern Pact is hostile", "Who could come now: ");
        Refused(later + Event("RaidFriendly", south) + "," + Event("VisitorGroup", knives), "and a visit by those who are always hostile, however late", "Red Knives is hostile");
        string insult = """{"do":"goodwill","name":"Southern League","amount":-25}""";
        Check(Problems(insult + "," + Raid(south)) == "" && Problems(later + Raid(south)) == "" && Problems(insult.Replace("Southern League", "Northern Pact") + "," + Raid(south)) != "",
            "unless the player may have fallen out with them by then: " + Problems(insult + "," + Raid(south)));
        Refused(Event("ResourcePodCrash", null, ""","tactic":"Siege" """), "a tactic is only for raids", "only for enemy raids");
        var bearable = south.def.allowedArrivalTemperatureRange;
        south.def.allowedArrivalTemperatureRange = new FloatRange(300, 400);
        Refused(Event("VisitorGroup", south), "nobody comes when it is too cold for them", "too hot or too cold here for Southern League");
        var frozen = Come(Event("VisitorGroup", south));
        Check(frozen.Count == 0 && LastDecision.Contains("never came, so it was skipped: it is too hot or too cold"), "also not later, and the reason is written down: " + LastDecision);
        south.def.allowedArrivalTemperatureRange = bearable;

        SetTie(north, FactionRelationKind.Neutral);
        var nobody = Come(LetterStep("x", "x") + "," + Raid(north, ""","title":"Revenge of the north","text":"They are here." """), "Peace");
        Check(nobody.Count == 0 && Letter("Revenge of the north") == null && Letter("Peace") == null && LastDecision.Contains("Northern Pact is not hostile"), $"a faction that made peace doesn't raid, and nobody comes under its name: {Names(nobody)}, {LastDecision}");
        RunSteps("Hired enemies", Raid(north, ""","target":"home","if_not":"The north has laid down its arms." """), 60_000);
        Check(Letter("Hired enemies") is ChoiceLetter { Text: var told } && told.Resolve() == "The north has laid down its arms.", "and the player hears why, if they paid for it");
        SetTie(north, FactionRelationKind.Hostile);

        float least = north.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat);
        Strength(least * 1.1f);
        float asked = Steps.Points(StorytellerUtility.DefaultThreatPointsNow(Map), new JsonObject { ["strength"] = 0.3f });
        var kinds = north.def.pawnGroupMakers.Where(maker => maker.options != null).SelectMany(maker => maker.options).Select(option => option.kind).Distinct().ToDictionary(kind => kind, kind => kind.combatPower);
        var few = Come(Raid(north, ""","strength":0.3"""));
        Check(asked < least && few.SequenceEqual([north]), $"a raid that is too weak for the faction gets what it needs at least: {asked:0} to {least:0} points, {Names(few)}");
        foreach (var kind in kinds.Keys) kind.combatPower *= 1000;
        Calm();
        Refused(Raid(north), "but not more than the colony may get", "Northern Pact sends nobody for less than", "Who could come now: ");
        few = Come(Raid(north));
        Check(few.Count == 0 && LastDecision.Contains("sends nobody for less than"), "nor does anybody else come: " + Names(few));
        foreach (var (kind, power) in kinds) kind.combatPower = power;

        IncidentDefOf.VisitorGroup.minRefireDays = 1;
        Calm();
        Map.StoryState.lastFireTicks[IncidentDefOf.VisitorGroup] = NowTick - GenDate.TicksPerDay / 2;
        RunSteps("Again", Event("VisitorGroup", south, ""","target":"home" """));
        Check(LastDecision.EndsWith("the last one was too recent (days it needs in between: 1)"), "visitors who come too soon after others say so: " + LastDecision);
        IncidentDefOf.VisitorGroup.minRefireDays = 0;

        Strength(100);
        var groups = knives.def.pawnGroupMakers.Where(maker => maker.kindDef == PawnGroupKindDefOf.Combat).ToDictionary(maker => maker, maker => maker.commonality);
        float dearest = PawnGroupMakerUtility.MaxPawnCost(knives, 100, RaidStrategyDefOf.ImmediateAttack, PawnGroupKindDefOf.Combat);
        var costly = groups.Keys.First(maker => maker.options.Min(option => option.Cost) is var cost && cost > dearest && cost < 80);
        foreach (var maker in groups.Keys) if (maker != costly) maker.commonality = 0;
        Calm();
        string weak = Raid(knives, ""","tactic":"ImmediateAttack","arrival":"EdgeWalkIn","target":"home","title":"Weak knives","text":"They come." """);
        RunSteps("Weak raid", weak, 60_000);
        string waiting = PlanTitled("Weak raid")?.steps ?? "[]";
        Unplan("Weak raid");
        RunSteps("Weak raid", weak);
        Check(LastDecision.EndsWith("could not happen"), "a weak raid for which nobody is ever found says so: " + LastDecision);
        foreach (var (maker, commonality) in groups) maker.commonality = maker == costly ? 0 : commonality;
        var second = Come(waiting.Trim('[', ']'));
        costly.commonality = groups[costly];
        Check(second.SequenceEqual([knives]) && Letter("Weak knives") != null, $"a weak raid for which the game picks only people who cost too much is tried again: {waiting}, {Names(second)}, {LastDecision}");

        Strength(2000);
        var siege = Come(Raid(knives, ""","tactic":"siege","arrival":"EdgeWalkIn" """));
        Check(siege.SequenceEqual([knives]) && Map.lordManager.lords.Any(lord => lord.faction == knives && lord.LordJob is LordJob_Siege), $"a siege is a siege: {Names(siege)}, {Commas(Map.lordManager.lords.Select(lord => lord.LordJob.GetType().Name))}, {LastDecision}");
        Come(Raid(knives, ""","arrival":"CenterDrop" """));
        Check(Map.listerThings.AllThings.Any(thing => thing is DropPodIncoming) && LastEvent().Contains("Red Knives"), "and those who drop from the sky do");
        Calm();
        Refused(Raid(knives, ""","tactic":"Siege","arrival":"CenterDrop" """), "a way that doesn't go together is refused", "can't attack like that now", "Siege with ");
        int raids = Master.Log.Count(line => line.text.StartsWith("[RaidEnemy by Red Knives"));
        Come(Raid(knives, ""","tactic":"Siege","arrival":"CenterDrop" """));
        Check(Master.Log.Count(line => line.text.StartsWith("[RaidEnemy by Red Knives")) == raids + 1, "but when it was planned long before, they come in another way: " + LastDecision);
        Calm();
        Refused(Raid(knives, ""","tactic":"dancing" """), "so is one that doesn't exist", "is no tactic");
        var swapped = Json.Array($"[{Raid(knives, ""","tactic":"EdgeWalkIn" """)}]");
        Check(Mistakes(swapped, new Check(scan, Map)).Count == 0 && swapped[0]["tactic"] == null && swapped[0].AsObject().Str("arrival") == "EdgeWalkIn", "an arrival given as the tactic is still an arrival: " + swapped.ToJsonString());
        Refused(Raid(knives, ""","tactic":"EdgeDrop","arrival":"CenterDrop" """), "but nobody guesses which of two arrivals is meant", "is no tactic");
        var hive = Faction.OfMechanoids;
        var earliest = hive.def.earliestRaidDays;
        hive.def.earliestRaidDays = 0;
        var machines = Come(EventStep("RaidEnemy", ""","faction":"mechanoids","arrival":"EdgeWalkIn" """));
        Check(machines.SequenceEqual([hive]), $"mechanoids can be sent too: {Names(machines)}, {LastDecision}");
        Calm();
        Check(ReportOf(scan).Split('\n').Any(line => line.StartsWith(Text.Clean(hive.Name, 40) + " (") && line.EndsWith("always hostile; can raid")), "and the report says so");
        hive.def.earliestRaidDays = earliest;
        Master.RecordThreat("test", PastThreat.ByAi, Map);
        RunSteps("Held back", Raid(knives, ""","target":"home" """));
        Check(LastDecision.Contains("too close to another big threat"), "a raid that is dropped because of another one says so: " + LastDecision);
        Calm();
        Strength(300);

        string report = ReportOf(scan);
        string factions = report.Split("\n--- FACTIONS")[1].Split("\n--- ")[0];
        string Row(Faction faction) => factions.Split('\n').FirstOrDefault(line => line.StartsWith(faction.Name + " (")) ?? "";
        Check(Row(north).EndsWith("; can raid") && Row(knives).EndsWith("; can raid") && Row(south).EndsWith("; can visit, trade"), "the report says who could come for what:" + factions);
        Check(report.Contains("[big threat] [faction]") && !report.Split('\n').Any(line => line.StartsWith("OrbitalTraderArrival") && line.Contains("[faction]")), "and which events let it choose");
        Find.Storyteller.difficulty.threatScale = scale;
        SetTie(north, tieNorth);
        SetTie(south, tieSouth);
        Calm();
    }
}
#endif
