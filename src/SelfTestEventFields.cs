#if DEBUG
using HarmonyLib;
using Verse.AI.Group;

namespace Unwritten;

public partial class SelfTest
{
    private class LonelyRaiders : IncidentWorker_RaidEnemy
    {
        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            GenSpawn.Spawn(PawnGenerator.GeneratePawn(PawnKindDefOf.Pirate, parms.faction), CellFinder.RandomEdgeCell(Map), Map);
            SendStandardLetter("Somebody else", "They came without a leader.", LetterDefOf.ThreatBig, parms, LookTargets.Invalid);
            return true;
        }
    }

    private static bool NobodyArrives() => throw new InvalidOperationException("the way in broke");

    private static IEnumerable EventFields()
    {
        IncidentDef[] events = [IncidentDefOf.RaidEnemy, IncidentDefOf.TraderCaravanArrival, IncidentDefOf.VisitorGroup, IncidentDefOf.OrbitalTraderArrival, IncidentDefOf.ManhunterPack];
        Faction Called(string name) => Find.FactionManager.AllFactionsVisible.First(faction => faction.Name == name);
        var (south, knives) = (Called("Southern League"), Called("Red Knives"));
        var tie = south.PlayerRelationKind;
        float scale = Find.Storyteller.difficulty.threatScale;
        var bearable = south.def.allowedArrivalTemperatureRange;
        void Calm()
        {
            NoThreats();
            foreach (var def in events) Map.StoryState.lastFireTicks.Remove(def);
            foreach (var pawn in Map.mapPawns.AllPawnsSpawned.Where(pawn => (pawn.Faction is { IsPlayer: false } && !pawn.IsPrisonerOfColony) || pawn.MentalStateDef == MentalStateDefOf.ManhunterPermanent).ToList())
                if (pawn.Faction?.leader == pawn) pawn.ExitMap(false, Rot4.North);
                else pawn.Destroy();
            Map.passingShipManager.passingShips.Clear();
            AccessTools.Field(typeof(DangerWatcher), "lastUpdateTick").SetValue(Map.dangerWatcher, -10000);
            AccessTools.Field(typeof(DangerWatcher), "lastColonistHarmedTick").SetValue(Map.dangerWatcher, -10000);
        }
        void Strength(float points)
        {
            for (Find.Storyteller.difficulty.threatScale = 0.01f; StorytellerUtility.DefaultThreatPointsNow(Map) < points; Find.Storyteller.difficulty.threatScale *= 1.03f) { }
        }
        SetTie(south, FactionRelationKind.Neutral);
        south.def.allowedArrivalTemperatureRange = new FloatRange(-200, 200);
        Strength(600);
        Calm();
        var scan = new Scan();
        while (!scan.Tick()) yield return 0;
        foreach (var def in events) if (!scan.Has(def)) scan.Events.Add(("home", def)); // The map's weather and season differ from run to run.

        string Event(string name, Faction who, string more) => $$"""{"do":"event","name":"{{name}}"{{(who == null ? "" : $",\"faction\":\"{who.Name}\"")}},{{more}}}""";
        JsonArray Checked(string steps, bool later, out string problems)
        {
            var (list, check) = (Json.Array($"[{steps}]"), new Check(scan, Map) { At = "test", InChoice = later });
            Steps.CheckList(list, check);
            problems = string.Join("; ", check.Errors);
            return list;
        }
        void Refused(string steps, string what, params string[] because)
        {
            Checked(steps, false, out string problems);
            Check(because.All(problems.Contains), $"{what}: {problems}");
        }
        void Accepted(string steps, string what)
        {
            Checked(steps, false, out string problems);
            Check(problems == "", $"{what}: {problems}");
        }
        List<Pawn> Run(JsonArray steps)
        {
            var here = Map.mapPawns.AllPawnsSpawned.ToHashSet();
            Steps.RunList(steps, new Scene(Master, Map, new Planned { title = "Event fields", giveUpTick = NowTick }));
            return Map.mapPawns.AllPawnsSpawned.Where(pawn => !here.Contains(pawn)).ToList();
        }
        List<Pawn> Come(string step)
        {
            Calm();
            return Run(Checked(step, true, out _));
        }
        string LastNote() => Master.Decisions.LastOrDefault()?.text;

        var kinds = south.def.caravanTraderKinds.Where(kind => kind.CalculatedCommonality > 0 && kind.category != IncidentWorker_TraderCaravanArrival.SlaverTraderKindCategory).ToList();
        foreach (var kind in kinds)
        {
            var came = Come(Event("TraderCaravanArrival", south, $"\"trader\":\"{kind.label}\""));
            Check(came.Any(pawn => pawn.TraderKind == kind), $"a caravan brings the {kind.label} it was asked for: {string.Join(", ", came.Select(pawn => pawn.TraderKind?.defName).Where(name => name != null))}, {LastNote()}");
        }
        Calm();
        Refused(Event("TraderCaravanArrival", south, "\"trader\":\"Orbital_BulkGoods\""), "a trader that isn't theirs is refused, with those they have", "Southern League", kinds[0].defName);
        Refused(Event("TraderCaravanArrival", null, "\"trader\":\"slaver\""), "a trader needs a faction", "with a faction");
        Refused(Event("VisitorGroup", south, "\"trader\":\"slaver\""), "and an event that brings one", "trader is only for");
        var first = kinds[0];
        first.permitRequiredForTrading = DefDatabase<RoyalTitlePermitDef>.AllDefs.FirstOrDefault();
        if (first.permitRequiredForTrading != null)
        {
            string wish = Event("TraderCaravanArrival", south, $"\"trader\":\"{first.defName}\"");
            Refused(wish, "one that nobody here may trade with is refused", "no trader");
            first.permitRequiredForTrading = null;
            var planned = Checked(wish, true, out _);
            first.permitRequiredForTrading = DefDatabase<RoyalTitlePermitDef>.AllDefs.First();
            Calm();
            Check(Run(planned).Count == 0 && LastNote().Contains("no such trader can come now"), "and doesn't come if that changed since the plan: " + LastNote());
            first.permitRequiredForTrading = null;
        }
        Check(Briefing.Lookup(new JsonObject { ["kind"] = "faction", ["query"] = south.Name }, Master, scan).Contains("Traders in its caravans: " + first.defName), "a lookup of the faction names its traders");
        var ship = DefDatabase<TraderKindDef>.AllDefs.First(kind => kind.orbital);
        var (guild, permit) = (ship.faction, ship.permitRequiredForTrading);
        (ship.faction, ship.permitRequiredForTrading) = (null, null);
        Come(Event("OrbitalTraderArrival", null, $"\"trader\":\"{ship.defName}\""));
        Check(Map.passingShipManager.passingShips is [TradeShip { def: var arrived }] && arrived == ship, $"so does a ship: {string.Join(", ", Map.passingShipManager.passingShips.Select(each => each.GetType().Name))}, {LastNote()}");
        Refused(Event("OrbitalTraderArrival", null, $"\"trader\":\"{first.defName}\""), "a caravan can't come from orbit", ship.defName);
        (ship.faction, ship.permitRequiredForTrading) = (guild, permit);
        yield return 0;

        var animals = DefDatabase<PawnKindDef>.AllDefs.Where(kind => kind.RaceProps.Animal && kind.canArriveManhunter && kind.RaceProps.CanPassFences && kind.combatPower > 0
            && Find.World.tileTemperatures.SeasonAndOutdoorTemperatureAcceptableFor(Map.Tile, kind.race)).OrderBy(kind => kind.combatPower).ToList();
        var middling = animals.First(kind => kind.combatPower >= 40);
        string Pack(PawnKindDef kind) => Event("ManhunterPack", null, $"\"animal\":\"{kind.defName}\"");
        Accepted(Pack(middling), "an animal that fits is accepted");
        var pack = Come(Pack(middling));
        float points = StorytellerUtility.DefaultThreatPointsNow(Map);
        Check(pack.Count == AggressiveAnimalIncidentUtility.GetAnimalsCount(middling, points) && pack.All(pawn => pawn.kindDef == middling), $"and comes, as many as the strength allows: {pack.Count} {middling.defName} for {points:0} points, {LastNote()}");
        Calm();
        var spider = DefDatabase<PawnKindDef>.AllDefs.First(kind => kind.RaceProps.Animal && !kind.canArriveManhunter);
        Refused(Pack(spider), "an animal that never comes as a manhunter is refused", "is no animal that can come as a manhunter", "Possible now: ");
        Refused("""{"do":"delay","hours":30},""" + Event("ManhunterPack", null, "\"animal\":\"unicorn king\""), "also much later", "is no animal");
        Refused(Event("RaidEnemy", knives, $"\"animal\":\"{middling.defName}\""), "animals don't raid", "animal is only for ManhunterPack");
        Refused(Pack(middling) + "," + Pack(middling), "a chosen pack keeps its distance to other big threats", "too close to another big threat");
        var strong = animals[^1];
        var later = Checked(Pack(strong), true, out string none);
        Strength(Math.Max(80, strong.combatPower * 0.8f));
        Refused(Pack(strong), "two that are too strong are refused", "at least two come, which takes strength");
        Calm();
        Check(none == "" && Run(later).Count == 0 && LastNote().Contains("don't fit the strength"), "and don't come if they were planned long before: " + LastNote());
        Strength(animals[0].combatPower * 150);
        Refused(Pack(animals[0]), "so are hundreds of tiny ones", "a hundred would come");
        yield return 0;

        Strength(2000);
        Calm();
        if (knives.leader == null) knives.TryGenerateNewLeader(); // The game sometimes fails to make one.
        if (knives.leader.WorkTagIsDisabled(WorkTags.Violent)) // Such a leader rightly stays at home.
        {
            knives.leader = PawnGenerator.GeneratePawn(new PawnGenerationRequest(knives.leader.kindDef, knives, mustBeCapableOfViolence: true));
            Find.WorldPawns.PassToWorld(knives.leader, RimWorld.Planet.PawnDiscardDecideMode.KeepForever);
        }
        var chief = knives.leader;
        string home() => $"spawned {chief.Spawned}, dead {chief.Dead}, in the world {Find.WorldPawns.Contains(chief)}, leader {knives.leader == chief}";
        bool AtHome() => !chief.Spawned && !chief.Dead && Find.WorldPawns.Contains(chief) && knives.leader == chief;
        Check(AtHome(), "a leader is at home: " + home());
        string Attack(string more = "") => Event("RaidEnemy", knives, "\"leader\":true" + more);
        foreach (string tactic in (string[])["ImmediateAttack", "ImmediateAttackSappers", "Siege", ""])
        {
            string step = Attack((tactic == "" ? "" : $",\"tactic\":\"{tactic}\"") + ",\"arrival\":\"EdgeWalkIn\",\"title\":\"The boss is here\",\"text\":\"In person.\"");
            Calm();
            Accepted(step, $"a leader may come along ({tactic})");
            var raiders = Come(step).Where(pawn => pawn.Faction == knives).ToList();
            float power = raiders.Sum(pawn => pawn.kindDef.combatPower * (pawn.genes?.Xenotype?.combatPowerFactor ?? 1)), most = StorytellerUtility.DefaultThreatPointsNow(Map);
            Check(raiders.Count > 1 && raiders.Contains(chief) && knives.leader == chief && !Find.WorldPawns.Contains(chief) && chief.GetLord() != null, $"and does, with the others: {raiders.Count} raiders, {home()}, {LastNote()}");
            Check(power <= most * 1.01f, $"without making the raid stronger: {power:0} of {most:0} points");
            Check(Letter("The boss is here") is ChoiceLetter { Text: var words } && words.Resolve().Contains(chief.LabelShort), "and the game's letter names them");
            Find.LetterStack.RemoveLetter(Letter("The boss is here"));
            Calm();
            Check(AtHome(), "a leader who gets away leads on: " + home());
        }
        var visitor = south.leader;
        var guests = Come(Event("VisitorGroup", south, "\"leader\":true"));
        Check(guests.Contains(visitor) && guests.Count > 1 && south.leader == visitor, $"a leader can visit too: {guests.Count} guests, {LastNote()}");
        yield return 0;

        Calm();
        var usual = Come(Event("RaidEnemy", knives, "\"arrival\":\"EdgeWalkIn\""));
        Check(usual.Count > 0 && !Steps.LeaderMissing, "a raid without the wish is a normal one");
        Calm();
        Accepted(Event("RaidEnemy", knives, "\"leader\":\"false\""), "some models write no as a text");
        Accepted(Event("RaidEnemy", knives, "\"leader\":\"true\""), "or yes");
        Refused(Event("TraderCaravanArrival", south, "\"leader\":true"), "a leader doesn't trade", "leader is only for raids");
        Refused(Event("RaidEnemy", null, "\"leader\":true"), "nor come for nobody", "leader is only for raids");
        var (hive, earliest) = (Faction.OfMechanoids, Faction.OfMechanoids.def.earliestRaidDays);
        hive.def.earliestRaidDays = 0;
        Refused("""{"do":"event","name":"RaidEnemy","faction":"mechanoids","leader":true}""", "mechanoids have none", "has no leader");
        hive.def.earliestRaidDays = earliest;

        var quest = Quest.MakeRaw();
        quest.AddPart(new QuestPart_JoinPlayer { pawns = [chief] });
        Find.QuestManager.Add(quest);
        Refused(Attack(), "one a quest needs stays there", "can't come in person", "leave leader out");
        var kept = Come(Attack());
        Check(kept.Count == 0 && AtHome() && LastNote().Contains("can't come in person"), "and nobody comes in their place: " + LastNote());
        Find.QuestManager.Remove(quest);
        var promised = Checked(Attack(), true, out _);
        Find.WorldPawns.ForcefullyKeptPawns.Add(chief); // Or the game throws them away once they lead nobody.
        knives.leader = PawnGenerator.GeneratePawn(chief.kindDef, knives);
        Find.WorldPawns.PassToWorld(knives.leader, RimWorld.Planet.PawnDiscardDecideMode.KeepForever);
        Calm();
        Check(Run(promised).Count == 0 && LastNote().Contains($"{chief.LabelShort}, the leader of"), "a new leader doesn't come in the name of the old one: " + LastNote());
        knives.leader = chief;
        Find.WorldPawns.ForcefullyKeptPawns.Remove(chief);

        float strength = chief.kindDef.combatPower;
        chief.kindDef.combatPower = 100_000;
        Refused(Attack(), "a leader who is too much for the colony stays home", "too weak here to bring their leader");
        chief.kindDef.combatPower = strength;

        var harmony = new Harmony("Sy101.Unwritten.EventFields");
        var arrive = AccessTools.Method(typeof(PawnsArrivalModeWorker_EdgeWalkIn), nameof(PawnsArrivalModeWorker.Arrive));
        harmony.Patch(arrive, new HarmonyMethod(typeof(SelfTest), nameof(NobodyArrives)));
        var broken = Come(Attack(",\"tactic\":\"ImmediateAttack\",\"arrival\":\"EdgeWalkIn\""));
        harmony.Unpatch(arrive, HarmonyPatchType.Prefix, harmony.Id);
        Check(broken.Count == 0 && AtHome() && !Steps.LeaderMissing && LastNote().Contains("the way in broke"), $"when the event breaks, the leader is back home: {home()}, {LastNote()}");

        var (raid, worker) = (IncidentDefOf.RaidEnemy, AccessTools.Field(typeof(IncidentDef), "workerInt"));
        var real = raid.Worker;
        worker.SetValue(raid, new LonelyRaiders { def = raid });
        var strangers = Come(Attack(",\"title\":\"Here I am\",\"text\":\"I came myself.\""));
        worker.SetValue(raid, real);
        Check(strangers.Count == 1 && Letter("Here I am") == null && Letter("Somebody else") != null && LastNote().Contains("can't come in person") && AtHome(), $"a raid that makes its own people doesn't claim a leader: {home()}, {LastNote()}");

        Calm();
        Find.Storyteller.difficulty.threatScale = scale;
        south.def.allowedArrivalTemperatureRange = bearable;
        SetTie(south, tie);
    }
}
#endif
