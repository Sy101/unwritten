#if DEBUG
namespace Unwritten;

public partial class SelfTest
{
    private static IEnumerable WhatToKnow()
    {
        bool Told(string text) => LastReport.ReplaceLineEndings("\n").Contains($"\n\n{Protocol.ToKnowTitle}\n«{text}»") && LastArguments.Contains(Protocol.ToKnowTitle);

        bool Reminded() => Briefing.Reminder(Master, Map).Contains("what the player wants you to know");

        Check(Master.ToKnow == "" && !Reminded(), "a colony begins with nothing the storyteller should know");
        yield return QuietPlan();
        Check(!(LastReport + LastArguments).Contains(Protocol.ToKnowTitle), "and then the AI hears nothing of it");
        MainTabWindow_Story.page = MainTabWindow_Story.Page.Decisions;
        yield return StoryShot("toknow-story-empty");
        Find.WindowStack.Add(new Dialog_ToKnow(Master));
        yield return ShotThenClose<Dialog_ToKnow>("toknow-window-empty");

        Master.ToKnow = new string('x', 2 * GameMaster.MaxToKnow);
        Check(Master.ToKnow.Length == GameMaster.MaxToKnow, "what is too long is cut");
        const string Wish = "We are exiled nobles of House Varn, and nobody here says why.\nNo insect attacks.\nLeave Ann's baby out of it.";
        Master.ToKnow = Wish.Replace("exiled", "<b>exiled</b>");
        Check(Master.ToKnow == Wish, "what the player writes is cleaned: " + Master.ToKnow);
        Master.ToKnow = "We are «Varn».";
        Check(Briefing.ToKnow(Master).EndsWith("\n«We are \"Varn\".»"), "marks in it can't end it early: " + Briefing.ToKnow(Master));
        Master.ToKnow = Wish;
        Check(Reminded(), "a local model is told at the end that it may use it");
        foreach (string teller in (string[])["Unwritten_Drusilla", Catalog.Ours.defName])
        {
            Tell(teller);
            yield return QuietPlan();
            Check(Told(Wish) && Master.Problem == null, $"{Find.Storyteller.def.label} gets it with the plan. {Master.Problem}");
        }

        Master.Prayers.Say(new Plea { way = Way.Prayer, who = "Somebody", tone = "begs for help", words = "Help us." });
        Say(Answer("[]", ""","answer":{"text":"No."}"""));
        yield return PlanRound();
        Check(Told(Wish) && LastReport.IndexOf(Protocol.ToKnowTitle) < LastReport.IndexOf("=== SPOKEN TO YOU ==="), "and with a prayer, before what was said");

        Master.Record("Somebody planted a tree", told: true);
        SayRaw("""{"title":"The Tree","text":"There was a tree."}""");
        Master.WriteChapter();
        while (Master.WritesChapter) yield return 0;
        Check(Told(Wish) && LastReport.Contains("--- THE RECORD"), "and with a chapter");

        bool nothingNew = ChapterWriter.WhyNot(Master) != null;
        Master.Record("Somebody watered it", told: true);
        GameDataSaveLoader.SaveGame("unwritten-toknow");
        Check(new GameMaster(Current.Game).ToKnow == "", "the next colony doesn't take it over");
        yield return Load("unwritten-toknow");
        Check(Master.ToKnow.ReplaceLineEndings("\n") == Wish, "but it is saved with this one: " + Master.ToKnow);
        Check(nothingNew && Master.Log.Last(line => line.told).tick == Master.Chapters[^1].tick && ChapterWriter.WhyNot(Master) == null, "what came in the same moment as a chapter, but after it, is still to be told after loading");
        yield return StoryShot("toknow-story");
        Find.WindowStack.Add(new Dialog_ToKnow(Master));
        yield return ShotThenClose<Dialog_ToKnow>("toknow-window");
        Master.ToKnow = "";
    }
}
#endif
