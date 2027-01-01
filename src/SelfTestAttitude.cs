#if DEBUG
using System.Xml.Linq;

namespace Unwritten;

public partial class SelfTest
{
    private static List<Attitude> AttitudeList => (List<Attitude>)FieldOf("attitudes", Master);

    private static void Feel(float value, string why)
    {
        AttitudeList.RemoveAll(attitude => attitude == Master.Attitude);
        var attitude = new Attitude { teller = Find.Storyteller.def.defName };
        (attitude.value, attitude.why, attitude.tick) = (value, why, NowTick);
        AttitudeList.Add(attitude);
    }

    private static IEnumerable Judged(string feeling)
    {
        Say(Answer("[]", ",\"feeling\":" + feeling));
        return PlanRound();
    }

    private static IEnumerable Attitudes()
    {
        var before = Find.Storyteller.def;
        AttitudeList.Clear();
        string Line() => Master.Attitude?.Line?.English;
        (int, int, float, float) Limits() => (Master.AllowedTick(Map, Rare.BigThreat) - NowTick, GameMaster.Gap(Rare.BigThreat), Master.Rhythm.MaxStrength, Steps.GiftLimit(Map));

        Tell("Unwritten_Martha");
        yield return Judged("""{"change":90,"because":"\"You thanked me for the rain.\""}""");
        Check(Master.Attitude?.ForAi == "+25. What you remember: You thanked me for the rain.", "one plan moves the storyteller only so far: " + Master.Attitude?.ForAi);
        Check(Line() == "Martha Mercy thinks kindly of you: \"You thanked me for the rain.\"" && LastDecision == Line(), $"the player reads how she feels and why: {Line()} / {LastDecision}");
        Check(LastReport.Contains("--- HOW YOU FEEL ABOUT THEM (from -100 to 100) ---\nNothing in particular."), "at first she felt nothing");
        yield return QuietPlan();
        Check(LastReport.Contains("\n+25. What you remember: You thanked me for the rain. You have judged what happened until day "), "the next plan knows it, and what has been judged already");
        Check(LastReport.Contains("h: Martha Mercy took this to heart: You thanked me for the rain. (+25)"), "and so do the recent days");
        Check(Master.Attitude.ForAi.StartsWith("+25."), "a plan without a feeling changes nothing");
        yield return StoryShot("attitude-fond");

        int asked = Asked;
        foreach (string broken in (string[])["""{"change":"much","because":"Hm."}""", """{"change":-20,"because":""}""", """{"change":-20}""", "7", "[]"]) yield return Judged(broken);
        Check(Asked == asked + 5 && Master.Problem == null && Master.Attitude.ForAi.StartsWith("+25."), $"a broken feeling is left out, and costs no second request: {Asked - asked}, {Master.Attitude.ForAi}");

        Master.Attitude.tick -= 16 * GenDate.TicksPerDay;
        Check(Master.Attitude.ForAi.StartsWith("+9.") && Line() == null, $"it fades by itself, and the line goes first: {Master.Attitude.ForAi}");
        Master.Attitude.tick -= 10 * GenDate.TicksPerDay;
        Check(Master.Attitude.ForAi == null, "until nothing is left of it");

        Tell("Unwritten_Drusilla");
        Check(Master.Attitude == null, "another storyteller has a feeling of her own");
        yield return Judged("""{"change":-25,"because":"You called me a hag before the whole colony."}""");
        Check(Line()?.StartsWith("Drusilla Dread holds a grudge against you: ") == true, "she can hold a grudge: " + Line());
        var pawn = OurPeople.First();
        Find.WindowStack.Add(new Dialog_Plea(pawn));
        yield return ShotThenClose<Dialog_Plea>("attitude-grudge-prayer");
        Feel(-40, "You called me a hag before the whole colony.");
        yield return Judged("""{"change":-25,"because":"You called me a hag, twice."}""");
        Check(Line()?.StartsWith("Drusilla Dread bears you a bitter grudge: ") == true, "which can grow: " + Line());
        var limits = Limits();
        Feel(0, "");
        Check(limits == Limits(), $"but it moves no limit: {limits} and {Limits()}");
        Feel(-55, "You called me a hag, twice.");
        int told = Master.Decisions.Count;
        NoLetterDue();
        yield return Judged("""{"change":20,"because":"You said something like sorry."}""");
        Check(Line() == "Drusilla Dread holds a grudge against you: \"You called me a hag, twice.\"" && Master.Decisions.Count == told + 1, $"an apology that is not enough doesn't become the reason for the grudge, and is no news: {Line()}, {Master.Decisions.Count - told}");
        Feel(-20, "You called me a hag, twice.");
        yield return StoryShot("attitude-grudge");
        yield return Judged("""{"change":15,"because":"You begged my pardon, on your knees."}""");
        Check(LastDecision == "Drusilla Dread has forgiven you: \"You begged my pardon, on your knees.\"" && Line() == null, "and be made up again: " + LastDecision);
        Feel(12, "x");
        yield return Judged("""{"change":-10,"because":"You bore me."}""");
        Check(LastDecision == "Drusilla Dread is no longer so fond of you: \"You bore me.\"", "or fondness be lost: " + LastDecision);

        yield return Judged("""{"change":-25,"because":"You let them live."}""");
        Tell("Unwritten_Muffalo");
        string own = Master.OwnPersonality;
        Master.OwnPersonality = "You are the river. You love silence.";
        yield return Judged("""{"change":25,"because":"You were quiet."}""");
        Check(LastArguments.Contains("You are the river.") && Line() == "Large Language Muffalo thinks kindly of you: \"You were quiet.\"", "one with a personality of the player's own can like them too: " + Line());
        Master.OwnPersonality = own;
        Tell("Unwritten_Drusilla");
        Check(Line()?.EndsWith("\"You let them live.\"") == true, "whoever comes back still remembers: " + Line());

        yield return Asking("""{"change":25,"because":"Said by the one before."}""");
        Tell("Unwritten_Martha");
        while (Master.Thinking) yield return 0;
        Check(Master.Problem == null && Master.Attitude.ForAi == null && AttitudeList.Count == 3, "a feeling is not passed on to somebody who was chosen meanwhile");
        Tell("Unwritten_Drusilla");

        string Logged(string what) => Commas(Master.Log.Where(line => line.told && line.text.EndsWith(what)).Select(line => Text.ForPlayer(line.text)));
        var victim = PawnGenerator.GeneratePawn(PawnKindDefOf.Villager, PermanentEnemy());
        SpawnNear(victim, pawn.Position, 5);
        victim.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
        for (int i = 0; i < 2; i++) ThoughtUtility.GiveThoughtsForPawnExecuted(victim, pawn, PawnExecutionKind.GenericBrutal);
        Check(Logged("executed innocent prisoner") == $"{pawn.LabelShort}: executed innocent prisoner, {pawn.LabelShort}: executed innocent prisoner", "every execution is written down: " + Logged("executed innocent prisoner"));
        for (int i = 0; i < 2; i++) Find.HistoryEventsManager.RecordEvent(new HistoryEvent(HistoryEventDefOf.ButcheredHuman, pawn.Named(HistoryEventArgsNames.Doer)));
        Check(Logged("butchered human") == $"{pawn.LabelShort}: butchered human", "but butchering only once a day: " + Logged("butchered human"));
        ThoughtUtility.GiveThoughtsForPawnOrganHarvested(victim, pawn);
        Check(Logged("harvested guest organ") != "", "and so is a stolen organ: " + Logged("harvested guest organ"));
        Find.HistoryEventsManager.RecordEvent(new HistoryEvent(HistoryEventDefOf.Mined, pawn.Named(HistoryEventArgsNames.Doer)));
        Find.HistoryEventsManager.RecordEvent(new HistoryEvent(HistoryEventDefOf.AteHumanMeat, victim.Named(HistoryEventArgsNames.Doer)));
        Check(Logged(HistoryEventDefOf.Mined.label) + Logged(HistoryEventDefOf.AteHumanMeat.label) == "", "but no everyday work, and nothing others do");
        if (ModsConfig.IdeologyActive)
        {
            Find.HistoryEventsManager.RecordEvent(new HistoryEvent(HistoryEventDefOf.CharityRefused_Beggars));
            Check(Logged("beggars refused (or not helped in time)") == "The colony: beggars refused (or not helped in time)", "who is turned away counts too: " + Master.Log[^1].text);
            foreach (var ideo in OurPeople.Select(each => each.Ideo).Distinct())
                foreach (var precept in ideo.PreceptsListForReading.Where(precept => precept.def.issue == IssueDefOf.Charity).ToList()) ideo.RemovePrecept(precept);
            PlaceNear(ThingDefOf.Silver, 500, pawn.Position, Map).SetForbidden(false, false);
            HelpBeggars();
            Check(Logged("beggars helped") == "The colony: beggars helped", "and so does who is helped, also if nobody's beliefs value charity: " + Master.Log[^1].text);
            pawn.Ideo.AddPrecept(PreceptMaker.MakePrecept(DefDatabase<PreceptDef>.GetNamed("Charity_Worthwhile")));
            HelpBeggars();
            Check(Logged("beggars helped") == "The colony: beggars helped, The colony: beggars helped", "and only once if they do: " + Logged("beggars helped"));
        }
        GenGuest.PrisonerRelease(victim);
        Check(Logged("was set free") != "", "to set somebody free is not the same as to banish them: " + Master.Log[^1].text);
        victim.Destroy();

        string line = Line();
        int until = Master.JudgedUntil;
        GameDataSaveLoader.SaveGame("unwritten-attitude");
        yield return Load("unwritten-attitude");
        Check(Line() == line && Master.JudgedUntil == until && AttitudeList.Count == 3, $"feelings survive saving and loading: {Line()}");
        string path = GenFilePaths.FilePathForSavedGame("unwritten-attitude");
        var save = XDocument.Load(path, LoadOptions.PreserveWhitespace);
        var ours = save.Descendants("li").Single(node => (string)node.Attribute("Class") == typeof(GameMaster).FullName);
        foreach (string added in (string[])["attitudes", "judgedUntil"]) ours.Element(added).Remove();
        save.Save(path, SaveOptions.DisableFormatting);
        yield return Load("unwritten-attitude");
        yield return QuietPlan();
        Check(Master.Problem == null && Master.Attitude == null && Master.JudgedUntil > 0, "a save from before starts without any");
        Tell(before.defName);

        void HelpBeggars()
        {
            var quest = QuestUtility.GenerateQuestAndMakeAvailable(DefDatabase<QuestScriptDef>.GetNamed("Beggars"), 500);
            Find.SignalManager.SendSignal(new Signal(quest.PartsListForReading.OfType<QuestPart_BegForItems>().Single().outSignalItemsReceived));
            DestroyPawns(Map, each => each.kindDef == PawnKindDefOf.Beggar);
        }

        IEnumerable Asking(string feeling)
        {
            Say(Answer("[]", ",\"feeling\":" + feeling));
            Master.PlanNow();
            return WaitForTalk();
        }
    }
}
#endif
