#if DEBUG
namespace Unwritten;

public partial class SelfTest
{
    // Clicks as in SettingsTest, which calls this.
    private static IEnumerable OtherStoryteller()
    {
        var before = (Set.service, Set.model, Set.program, Set.serviceChosen, Set.talk);
        var (usual, due, chapters) = (Find.Storyteller.def.defName, Master.NextPlanTick, (List<LogLine>)Master.Chapters);
        var (realHistory, realChapters) = (HistoryList.ToList(), chapters.ToList());
        HistoryList.Clear();
        chapters.Clear();
        Tell("Cassandra");
        NewPlayer();
        Set.talk = true;
        MainTabWindow_Story.page = MainTabWindow_Story.Page.Talk;
        string[] forOurs = ["button Plan now", "button Send", "button What the storyteller should know"];

        var button = DefDatabase<MainButtonDef>.GetNamed("Unwritten_Story").Worker;
        Check(button.Visible && !button.Disabled, "the Story button is there with a storyteller of the game");
        button.InterfaceTryActivate();
        yield return Shot("story-other-new");
        Check(Shows("button Choose storyteller") && Shows("button Connect your AI") && !forOurs.Append("button Write a chapter").Any(Shows), "its tab offers the way to the AI, and nothing that needs it: " + string.Join(" | ", drawn.Select(each => each.text)));
        yield return Click("button Connect your AI");
        Check(Find.WindowStack.IsOpen<Dialog_ModSettings>(), "one click leads to the settings of the AI");
        yield return LeaveSettings();

        Set.serviceChosen = true;
        HistoryList.Add(new LogLine { tick = NowTick - 5 * GenDate.TicksPerDay, text = "Greta #987654321 and Osei #987654322 got married", lasting = true });
        chapters.Add(new LogLine { tick = NowTick - 4 * GenDate.TicksPerDay, alreadyTold = 0, text = "The Wedding\nThey danced until the lamps went out." });
        Master.Record("Somebody planted a tree", told: true);
        yield return Shot("story-other");
        int asked = Asked;
        yield return Click("button Write a chapter");
        bool writes = Master.WritesChapter;
        Master.PlanNow();
        yield return Ticks(600);
        Check(Set.aiOn && !writes && Asked == asked && !Master.Thinking && !Master.AwaitsClick && !Shows("button Connect your AI") && !forOurs.Any(Shows), $"the story so far is there to read, but nothing asks the AI: {Asked - asked} requests");

        foreach (var window in Find.WindowStack.Windows.OfType<Dialog_GiveName>().ToList()) window.Close(false);
        Find.Storyteller.def = null;
        yield return Frames(5);
        Check(Shows("button Choose storyteller") && Shows("button Write a chapter") && Dialog_Welcome.NotPlayedByAi.StartsWith("Your storyteller is not"), "the tab also works when the mod of the storyteller is gone");
        Tell("Cassandra");
        yield return Click("button Choose storyteller");
        Check(Find.WindowStack.IsOpen<Page_SelectStorytellerInGame>(), "one click leads to the game's storyteller screen");
        yield return Shot("story-other-choose");
        SetField("nextPlanTick", Master, due);
        Tell(usual);
        CloseWindow<Page_SelectStorytellerInGame>();
        yield return Frames(5);
        Check(Shows("button Plan now") && !Shows("button Choose storyteller"), "with one of ours the open tab is the usual one again");

        CloseStory();
        MainTabWindow_Story.page = MainTabWindow_Story.Page.Decisions;
        HistoryList.Clear();
        HistoryList.AddRange(realHistory);
        chapters.Clear();
        chapters.AddRange(realChapters);
        (Set.service, Set.model, Set.program, Set.serviceChosen, Set.talk) = before;
        SetField("lookAgain", OurMod, 0f); // NewPlayer stopped the search, and LocalPrograms needs it.
    }
}
#endif
