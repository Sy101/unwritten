#if DEBUG
using HarmonyLib;
using RimWorld.Planet;

namespace Unwritten;

public partial class SelfTest
{
    private static IEnumerable Truces()
    {
        Faction Called(string name) => Find.FactionManager.AllFactionsVisible.First(faction => faction.Name == name);
        var (north, south, knives) = (Called("Northern Pact"), Called("Southern League"), Called("Red Knives"));
        var (tieNorth, tieSouth) = (north.PlayerRelationKind, south.PlayerRelationKind);
        SetTie(north, FactionRelationKind.Hostile);
        SetTie(south, FactionRelationKind.Neutral);
        float scale = Find.Storyteller.difficulty.threatScale;
        void StrongRaids() { for (Find.Storyteller.difficulty.threatScale = 0.01f; StorytellerUtility.DefaultThreatPointsNow(Map) < 300; Find.Storyteller.difficulty.threatScale *= 1.03f) { } }
        StrongRaids();
        NoThreats();
        var plans = PlanList;
        plans.Clear();
        Master.Truces.Clear();
        var scan = new Scan();
        while (!scan.Tick()) yield return 0;

        const string Ours = """{"do":"truce","faction":"northern pact","hours":72}""";
        string With(string who) => Ours.Replace("northern pact", who);
        string RaidBy(string who, string more = "") => $$"""{"do":"event","name":"RaidEnemy","faction":"{{who}}","target":"home"{{more}}}""";
        string After(int hours) => $$"""{"do":"delay","hours":{{hours}}},""";
        string Offer(string step) => $$"""{"do":"letter","title":"Peace","text":"For a price.","choices":[{"label":"Pay","if_not":"They changed their mind.","steps":[{"do":"take_items","name":"silver","amount":1},{{step}}]},{"label":"No","if_not":"","steps":[]}]}""";
        (JsonArray steps, string problems) Checked(string text)
        {
            var steps = Json.Array($"[{text}]");
            var check = new Check(scan, Map) { At = "test" };
            Steps.CheckList(steps, check);
            return (steps, string.Join("; ", check.Errors));
        }
        void Fine(string text, string what) => Check(Checked(text).problems == "", $"{what}: {Checked(text).problems}");
        void Refused(string text, string because, string what) => Check(Checked(text).problems.Contains(because), $"{what}: {Checked(text).problems}");
        void RunNow(string text, string title, int patience = 0) =>
            Steps.RunList(Json.Array($"[{text}]"), new Scene(Master, Map, new Planned { title = title, giveUpTick = NowTick + patience }));
        bool CanRaid(Faction faction) => Steps.CanCome(IncidentDefOf.RaidEnemy, faction, Map);
        void Leave() { foreach (var letter in LetterList.ToList()) Find.LetterStack.RemoveLetter(letter); }

        Fine(Ours, "a truce with an enemy is accepted");
        Check(Json.Str((JsonObject)Checked(Ours).steps[0], "faction") == "Northern Pact", "and keeps the faction's exact name");
        Fine(With("Red Knives"), "so is one with those who are always hostile");
        Refused(With("Southern League"), "is not hostile", "but not with somebody who isn't hostile");
        Refused(Offer(With("Southern League")), "is not hostile", "also not in a choice, because the player may pay for it");
        Fine("""{"do":"goodwill","name":"Southern League","amount":-25},""" + With("Southern League"), "unless they may be hostile by then");
        Refused(Ours.Replace("72", "200"), "hours must be from 24 to 120", "nor for too long");
        Refused(With("Nobody at all"), "no faction is called", "nor with nobody");
        var hive = Faction.OfMechanoids;
        hive.def.hidden = false;
        Refused(With(hive.Name), "never makes a truce", "nor with mechanoids, also where a mod shows them");
        hive.def.hidden = true;
        var paid = Json.List((JsonObject)Checked(Offer(Ours)).steps[0], "choices").First();
        Check(paid.List("steps").Any(step => step.Str("do") == "truce" && step.Str("if_not") == "They changed their mind."), "a truce the player pays for keeps its if_not");
        Refused(Ours + "," + After(48) + RaidBy("Northern Pact"), "during its own truce", "the AI can't plan a truce and a raid that breaks it");
        Refused(Ours + "," + After(48) + $$"""{"do":"chance","percent":50,"steps":[{{RaidBy("Northern Pact")}}]}""", "during its own truce", "also not by chance");
        string Unless(string steps, string otherwise) => $$"""{"do":"if","is":"has","name":"Gold","amount":90000,"hours":80,"steps":[{{steps}}],"otherwise":[{{otherwise}}]}""";
        Refused(Ours + "," + Unless(RaidBy("Northern Pact"), ""), "during its own truce", "nor while it waits for something");
        Fine(Ours + "," + Unless("", RaidBy("Northern Pact")), "but one that comes only when that time is up, after the end");
        Refused(Ours + "," + Unless("", """{"do":"party"}""") + "," + RaidBy("Northern Pact"), "during its own truce", "nor one that may come as soon as a wait is over");
        Fine(Ours + "," + After(80) + RaidBy("Northern Pact"), "and one after the end");
        Fine(Ours + "," + After(48) + RaidBy("Red Knives"), "or by somebody else");

        var raider = (Pawn)GenSpawn.Spawn(PawnGenerator.GeneratePawn(PawnKindDefOf.Pirate, north), CellFinder.RandomEdgeCell(Map), Map);
        RunNow(Ours, "Too early", 60_000);
        Check(Truce.Running == null && plans is [{ title.English: "Too early" }], "a truce waits until the fight with them is over");
        plans.Clear();
        RunNow(Ours, "Too early");
        Check(LastDecision.Contains("fighters of Northern Pact were still around"), "and says why it never came: " + LastDecision);
        raider.Destroy();

        int now = NowTick;
        void Plan(string title, string who, int hours, bool promised = false) => Master.Schedule(title, Json.Array($"[{After(1)}{RaidBy(who)}]"), now + Steps.Hours(hours)).promised = promised;
        Plan("In between", "Northern Pact", 24);
        Plan("Afterwards", "Northern Pact", 90);
        Plan("Chosen", "Northern Pact", 24, promised: true);
        Plan("Others", "Red Knives", 24);
        Leave();
        Check(CanRaid(north), "before the truce they can raid");
        RunNow(Ours, "Peace");
        Check(Truce.Running is { } running && running.faction == north && running.end == now + Steps.Hours(72), "the truce begins");
        Check(string.Join(", ", plans.Select(item => item.title.English)) == "Afterwards, Chosen, Others" && Master.Decisions.Any(line => line.text == "\"In between\" was cancelled, because there is a truce with Northern Pact."), "a raid of theirs that was planned for that time is cancelled, but not what the player chose: " + string.Join(", ", plans.Select(item => item.title.English)));
        Check(Letter("Truce with Northern Pact") is ChoiceLetter { Text: var told } && told.Resolve() is var words && words.Contains("3 days") && words.Contains("Caravans"), "the player is told until when, and what it doesn't cover: " + (Letter("Truce with") as ChoiceLetter)?.Text.Resolve());
        plans.Clear();

        var worker = (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;
        var pick = AccessTools.Method(typeof(IncidentWorker_RaidEnemy), "TryResolveRaidFaction");
        (bool comes, Faction who) Pick(Faction set = null, Quest quest = null)
        {
            var parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, Map);
            (parms.faction, parms.quest) = (set, quest);
            return ((bool)pick.Invoke(worker, [parms]), parms.faction);
        }
        var picked = Enumerable.Range(0, 100).Select(_ => Pick().who).ToList();
        Check(!CanRaid(north) && CanRaid(knives) && !picked.Contains(north) && picked.Contains(knives), "the game, and so the backup storyteller, picks only others for a raid: " + string.Join(", ", picked.Distinct().Select(who => who?.Name)));
        int here = Map.mapPawns.AllPawnsSpawned.Count;
        var parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, Map);
        parms.faction = north;
        Check(!worker.TryExecute(parms) && Map.mapPawns.AllPawnsSpawned.Count == here && Pick(knives) == (true, knives), "a raid that a mod starts in their name doesn't come");
        Check(Pick(north, Quest.MakeRaw()) == (true, north), "but one from a quest does");
        Check(Truce.Protects(Map, north) && !Truce.Protects(Find.World, north) && !Truce.Protects(Map, null), "only the colony is protected");

        Refused(RaidBy("Northern Pact"), "there is a truce with Northern Pact. Hours left: 72", "the AI can't send them now");
        Refused(After(48) + RaidBy("Northern Pact"), "there is a truce", "nor two days later");
        Fine(After(80) + RaidBy("Northern Pact"), "only after the end");
        Refused(With("Red Knives"), "there is a truce with Northern Pact", "a second truce at the same time is refused");
        Leave();
        RunNow(With("Red Knives").Replace("\"hours\"", "\"if_not\":\"The knives laughed.\",\"hours\""), "Second");
        Check(Master.Truces.Count == 1 && Letter("Second") is ChoiceLetter { Text: var sorry } && sorry.Resolve() == "The knives laughed.", "also when it comes due, and the player hears why");
        RunNow(RaidBy("Northern Pact", ""","if_not":"They keep their word." """), "Hired", 60_000);
        Check(Map.mapPawns.AllPawnsSpawned.Count == here && plans.Count == 0 && Letter("Hired") != null, "a raid the player chose before does not come either, and the player hears why: " + LastDecision);

        string report = Briefing.Write(Master, scan, Map, out _);
        Check(report.Split("--- THREATS ---")[1].Split("\n--- ")[0].Contains("Truce with Northern Pact: no raid of theirs on the colony for 72 more hours") && !report.Split('\n').Any(line => line.StartsWith("Northern Pact (") && line.Contains("can raid")), "the AI reads about the truce");
        Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("Unwritten_Story"));
        yield return Shot("story-truce");
        Find.MainTabsRoot.EscapeCurrentTab(false);

        int end = Truce.Running.end;
        GameDataSaveLoader.SaveGame("unwritten-truce");
        yield return Load("unwritten-truce");
        StrongRaids(); // Loading resets the difficulty.
        (north, south, knives) = (Called("Northern Pact"), Called("Southern League"), Called("Red Knives"));
        SetTie(north, FactionRelationKind.Hostile); // Loading makes it fit the goodwill, which SetTie leaves alone.
        Check(Truce.Running is { } loaded && loaded.faction == north && loaded.end == end && !CanRaid(north), "a truce survives saving and loading");

        void Attack(Faction faction)
        {
            var place = (Settlement)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.Settlement);
            place.SetFaction(faction);
            TaggedString text = "";
            SettlementUtility.AffectRelationsOnAttacked(place, ref text);
        }
        void Again()
        {
            Master.Truces.Clear();
            Leave();
            RunNow(Ours, "Again");
            if (Truce.Running == null) Check(false, "a new truce begins: " + LastDecision);
        }
        Attack(knives);
        Check(Truce.Running != null, "an attack on somebody else changes nothing");
        Leave();
        Attack(north);
        Check(Truce.Running == null && CanRaid(north) && Letter("Truce broken") is ChoiceLetter { Text: var broken } && broken.Resolve().Contains("You attacked Northern Pact"), "an attack on them ends it, and the player is told");
        Leave();
        Attack(north);
        Check(Letter("Truce broken") == null, "but only once");
        scan = new Scan();
        while (!scan.Tick()) yield return 0;
        Refused(Ours, "Hours until a new one is possible: 72", "they don't agree again at once");
        Fine(With("Red Knives"), "but somebody else can");
        Master.Truces[0].end -= 3 * GenDate.TicksPerDay;
        Truce.Tend(Master);
        Check(Master.Truces.Count == 0 && Checked(Ours).problems == "", "after three days they can: " + Checked(Ours).problems);
        Master.Truces.Clear();
        Leave();
        RunNow(Ours.Replace("\"hours\"", "\"if_not\":\"They never came.\",\"hours\"") + """,{"do":"event","name":"UnwrittenTest_Throws","target":"home","if_not":"They never came."}""", "Truce and more");
        Check(Truce.Running != null && Letter("Truce and more") != null, "a truce that works doesn't silence what was promised with it: " + LastDecision);

        Again();
        Faction.OfPlayer.TryAffectGoodwillWith(north, 0, reason: HistoryEventDefOf.AttackedSettlement); // As the game does when pods land in a camp.
        Check(Truce.Running == null && Letter("Truce broken") != null, "landing in one of their camps by pod breaks it too");
        Again();
        Truce.Running.end = NowTick;
        Truce.Tend(Master);
        Check(CanRaid(north) && Letter("Truce broken") == null && LastDecision == "The truce with Northern Pact is over.", "a truce that ends is over: " + LastDecision);
        Again();
        SetTie(north, FactionRelationKind.Neutral);
        Truce.Tend(Master);
        SetTie(north, FactionRelationKind.Hostile);
        Check(Truce.Running == null, "peace ends it for good, also if they fall out again");
        Again();
        north.defeated = true;
        Truce.Tend(Master);
        north.defeated = false;
        Check(Truce.Running == null, "and so does their defeat");

        Master.Truces.Clear();
        Leave();
        Find.Storyteller.difficulty.threatScale = scale;
        SetTie(north, tieNorth);
        SetTie(south, tieSouth);
    }
}
#endif
