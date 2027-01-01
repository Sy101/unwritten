#if DEBUG
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Verse.AI;

namespace Unwritten;

public partial class SelfTest
{
    // test.ps1 loads this save without the mod, so it needs one of everything that can be in a save. A feature that saves something new belongs in here too.
    internal static IEnumerable LeaveBehind()
    {
        (Set.program, Set.timeoutSeconds) = (FakeProgram, 5);
        Type[] handled = [typeof(Letter), typeof(Thought_Memory), typeof(GameComponent), typeof(JobDriver_Pray), typeof(ModSettings)];
        var unknown = new[] { typeof(GameMaster).Assembly, Master.AddOn.GetType().Assembly }.Distinct().SelectMany(from => from.GetTypes())
            .Where(type => type.DeclaringType != typeof(SelfTest) && typeof(IExposable).IsAssignableFrom(type.BaseType) && !handled.Any(known => known.IsAssignableFrom(type))).ToList();
        Check(unknown.Count == 0, $"WithoutMod knows every kind of ours that the game saves: {Commas(unknown)}");
        WakeAll();
        foreach (var site in Find.WorldObjects.Sites.ToList()) site.Destroy();
        while (OurPeople.Count(pawn => !pawn.Downed && !pawn.InMentalState) < 3) SpawnNear(PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer), OurPeople.First().Position, 8);
        var (one, two, three) = OurPeople.Where(pawn => !pawn.Downed && !pawn.InMentalState).ToList() switch { var able => (able[0], able[1], able[2]) };
        string Id(Pawn pawn) => "#" + pawn.thingIDNumber;
        string thief = PermanentEnemy().Name;
        PlaceNear(ThingDefOf.Steel, 75, one.Position, Map).SetForbidden(false, false);
        var trait = DefDatabase<TraitDef>.AllDefs.First(def => def.degreeDatas.Count == 1 && !one.story.traits.HasTrait(def));

        RunSteps("Left behind", AskStep("Answered already", "Well?", Choice("Yes", GiveStep("Gold", 1)), Choice("No")));
        ((ChoiceLetter_Story)Letter("Answered already")).Choices.First().action();
        RunSteps("Left behind", AskStep("Shelter?", $"{one.LabelShort} {Id(one)} found a stranger. Let them in?", Choice("Yes", GiveStep("Gold", 1), DelayStep(5), LetterStep("Thanks", "They thank you.")), Choice("No")));
        Find.Archive.Pin(Letter("Shelter?"));
        RunSteps("Left behind", string.Join(",",
            """{"do":"mood","who":"all","amount":4,"hours":48,"text":"helped a stranger"}""", """{"do":"mood","who":"all","amount":-3,"hours":60,"text":"heard the wolves"}""",
            Feeling(Id(one), Id(two)), Feeling(Id(two), Id(one), text: "shared the food", more: "\"amount\":10,\"hours\":80"),
            $$"""{"do":"change","who":"{{Id(three)}}","action":"gain trait","name":"{{trait.degreeDatas[0].label}}","title":"Changed","text":"Something in them changed.","tone":"bad"}""",
            $$"""{"do":"theft","name":"Steel","amount":20,"faction":"{{thief}}","hours":200,"title":"Thieves","text":"Tracks lead east."}""",
            $$"""{"do":"camp","name":"{{thief}}","kind":"bandit camp","hours":90,"title":"A camp","text":"Smoke in the north."}""",
            """{"do":"weather","name":"Rain","hours":9}"""));
        Map.gameConditionManager.RegisterCondition(GameConditionMaker.MakeCondition(GameConditionDefOf.Eclipse, 2 * GenDate.TicksPerDay));
        Master.StartTruce(Find.FactionManager.FirstFactionOfDef(FactionDefOf.Mechanoid), NowTick + 3 * GenDate.TicksPerDay);
        Check(Find.WorldObjects.Sites.Count == 2 && Master.hideout > 0 && Map.gameConditionManager.ConditionIsActive(GameConditionDefOf.Eclipse) && Master.changed.ContainsKey(three.thingIDNumber), $"the colony has a hideout, a camp, an eclipse and somebody who changed: {Commas(Find.WorldObjects.Sites.Select(site => site.Label))}, {Master.Decisions.LastOrDefault()?.text}");

        Master.Prayers.Say(new Plea { way = Way.Ritual, with = "Festival", tone = "gives thanks", words = "Thank you." });
        Say(Answer($"[{PlanEvent("Traders", 30, EventStep("TraderCaravanArrival"))}]", ""","answer":{"text":"Something for something.","choices":[{"label":"Pay","if_not":"","steps":[{"do":"items","name":"Gold","amount":1}]},{"label":"No","if_not":"","steps":[]}]},"remarks":[{"when":"survived","text":"All still standing."}],"plot":{"goal":"Who owns Ytt","driver":"The clan","stages":["A demand","A theft","A war"],"now":2}"""));
        yield return PlanRound();
        Check(InPlans("Traders") && LetterList.OfType<ChoiceLetter_Answer>().Any() && Master.Remarks.Waiting.Count == 1 && Master.Plot != null, $"it has a plan, a plot, a remark for later, and an answer with a choice: {Master.Problem}");
        foreach (int delay in (int[])[0, 9 * GenDate.TicksPerHour])
        {
            var ear = (Letter_Listening)LetterMaker.MakeLetter(DefDatabase<LetterDef>.GetNamed("Unwritten_Listening"));
            (ear.Label, ear.with, ear.what, ear.disappearAtTick) = (Prayers.Listens.Shown, "Festival", "The festival went well.", NowTick + GenDate.TicksPerDay);
            Find.LetterStack.ReceiveLetter(ear, delayTicks: delay);
        }
        ((List<HeldRoll>)Master.Held).Add(new HeldRoll { id = Master.NextId(), kind = "party", key = "test", step = """{"do":"party"}""", what = "A party", since = NowTick });
        Master.Sky.Add(new SkyPlan { mapId = Map.uniqueID, weather = "Clear", ticks = 9 * GenDate.TicksPerHour });
        Master.RecordThreat("RaidEnemy", PastThreat.ByAi, Map);
        WakeAll();
        Master.Prayers.Send(one, new Plea { way = Way.Prayer, who = Colony.Tag(one), tone = "begs for help", words = "Please." });
        two.jobs.jobQueue.EnqueueLast(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("Unwritten_Pray"), two.Position));
        yield return Ticks(30);
        Check(one.jobs.curDriver is JobDriver_Pray && two.jobs.jobQueue.Any(queued => queued.job.def.defName == "Unwritten_Pray"), $"somebody prays, and somebody will: {one.CurJobDef}, {two.CurJobDef}");
        string all = Remains();
        GameDataSaveLoader.SaveGame("unwritten-full");
        Check(Remains() == all && one.jobs.curDriver is JobDriver_Pray && Find.Archive.IsPinned(Letter("Shelter?")), "saving changes nothing in the game that goes on");
        yield return SameAfterLoading("unwritten-full", all, "all of it is still there after loading");
        string path = GenFilePaths.FilePathForSavedGame("unwritten-full");
        AsBefore(XDocument.Load(path)).Save(GenFilePaths.FilePathForSavedGame("unwritten-full-old"));
        yield return SameAfterLoading("unwritten-full-old", all, "also from a save of version 0.9.0, which the plain game could not read");
    }

    private static IEnumerable SameAfterLoading(string name, string all, string what)
    {
        yield return Load(name);
        string now = Remains();
        var (was, got) = (all.Split('\n'), now.Split('\n'));
        int at = Enumerable.Range(0, Math.Min(was.Length, got.Length)).FirstOrDefault(i => was[i] != got[i]);
        Check(now == all, $"{what}: {was.Length} lines, {got.Length} after it{(now == all ? "" : $", \"{was[at]}\" became \"{got[at]}\"")}");
    }

    private static string Remains()
    {
        string Saved(IExposable each) => Regex.Replace(AsBefore(XDocument.Parse(Scribe.saver.DebugOutputFor(each))).ToString(), @"\s*<age>\d+</age>", ""); // A few ticks pass after loading.
        var pawns = Map.mapPawns.FreeColonistsSpawned.OrderBy(pawn => pawn.thingIDNumber).ToList();
        return string.Join("\n", new[] { Find.Storyteller.def.defName, Saved(Master) }
            .Concat(LetterList.Select(letter => $"{letter.GetType()} {letter.ID} {letter.def}"))
            .Concat(((List<Letter>)FieldOf("letterQueue", Find.LetterStack)).Select(letter => $"{letter.GetType()} {letter.def} later {Saved(letter)}"))
            .Concat(Find.Archive.ArchivablesListForReading.Select(each => $"{each.GetType()} {Find.Archive.IsPinned(each)} {Saved(each)}"))
            .Concat(pawns.SelectMany(pawn => pawn.needs.mood.thoughts.memories.Memories.Select(thought => $"{thought.GetType()} {thought.def} {thought.LabelCap} {thought.MoodOffset()} {Saved(thought)}")))
            .Concat(pawns.Select(pawn => $"{pawn.thingIDNumber} {pawn.CurJobDef} {pawn.jobs.curDriver?.GetType()} {pawn.jobs.curDriver?.CurToilIndex} {Commas(pawn.jobs.jobQueue.Select(queued => queued.job.def))}"))).ReplaceLineEndings("\n");
    }

    // How everything of ours was saved up to version 0.9.0.
    private static XDocument AsBefore(XDocument save)
    {
        foreach (var ours in save.Descendants("unwrittenComponents").ToList())
        {
            ours.Parent.Element("components").Add(ours.Elements());
            ours.Remove();
        }
        foreach (var node in save.Descendants().Where(node => node.Attribute("unwrittenClass") != null).ToList())
        {
            node.SetAttributeValue("Class", node.Attribute("unwrittenClass").Value);
            node.SetAttributeValue("unwrittenClass", null);
        }
        foreach (var def in save.Descendants("unwrittenDef").ToList())
        {
            def.Parent.SetElementValue("def", def.Value);
            def.Remove();
        }
        foreach (var (own, plain) in new[] { ("unwrittenJob", "curJob"), ("unwrittenDriver", "curDriver") })
            foreach (var node in save.Descendants(own).ToList())
            {
                node.Parent.Element(plain).ReplaceWith(new XElement(plain, own == "unwrittenDriver" ? new XAttribute("Class", typeof(JobDriver_Pray).FullName) : null, node.Elements()));
                node.Remove();
            }
        return save;
    }

    private static IEnumerable BackAgain()
    {
        Set.program = FakeProgram;
        (Set.timeoutSeconds, Set.callLimit) = (5, 1000);
        yield return Load(Saved);
        Check(Master is { Active: false, Plans.Count: 0 } && Find.Storyteller.def == Master.Backup && OurPeople.Count > 0, $"with the mod again, the colony goes on with its backup storyteller: {Find.Storyteller.def}");
        Find.Storyteller.def = Catalog.Ours;
        Find.Storyteller.Notify_DefChanged();
        yield return QuietPlan();
        Check(Master.Active && Master.Problem == null, $"and the player can pick the AI again: {Master.Problem}");
        yield return Ticks(GenDate.TicksPerHour);
    }
}
#endif
