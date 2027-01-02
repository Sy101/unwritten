#if DEBUG
using HarmonyLib;

namespace Unwritten;

public partial class SelfTest
{
    private static string LastMessage() => ((List<Message>)AccessTools.Field(typeof(Messages), "liveMessages").GetValue(null)).LastOrDefault()?.text ?? "";

    private static IEnumerable CheckedChapters()
    {
        string Fixed(string chapter, string entries, int count)
        {
            string text = ChapterWriter.Correct(chapter, Json.Array($"[{entries}]") is { } list ? new JsonObject { ["corrections"] = list } : [], out int corrected);
            return corrected == count ? text : $"{corrected} corrected";
        }
        static string Entry(string sentence, string corrected) => $$"""{"sentence":"{{sentence}}","record":"r","corrected":"{{corrected}}"}""";
        const string Tale = "Rose Wins\nRose won. Osei cried. It rained.\n\nIt rained. A fire came.\n\nThey slept.";
        Check(Fixed(Tale, Entry("Osei cried.", "Mia cried."), 1) == Tale.Replace("Osei", "Mia") && Fixed(Tale, Entry("Rose Wins", "Mia Wins"), 1) == Tale.Replace("Rose Wins", "Mia Wins"), "a corrected sentence takes the place of the wrong one, also in the title");
        Check(Fixed(Tale, Entry("Osei cried.", "") + "," + Entry("They slept.", ""), 2) == "Rose Wins\nRose won. It rained.\n\nIt rained. A fire came.", "what never happened is taken out, without a gap");
        Check(Fixed(Tale, string.Join(",", Entry("It rained.", "It snowed."), Entry("Osei wept.", "Mia wept."), Entry("Rose Wins", ""), Entry("", "More."), Entry("Osei cried.", new string('x', 200)), Entry("Rose won. Osei cried.", "none"), Entry("They slept.", "They woke."), """{"sentence":"Osei cried."}""", """{"sentence":"Osei cried.","corrected":null}""", "7"), 1) == Tale.Replace("slept", "woke"),
            "a sentence that is there twice or not at all, a much longer or shorter one and a missing correction change nothing");
        Check(Fixed(Tale, Entry("Osei wept.", "Mia wept."), 0) == null && Fixed(Tale, "\"Osei wept.\"", 0) == null && Fixed(Tale, Entry("They slept.", "They slept."), 0) == Tale && Fixed(Tale, "", 0) == Tale, "corrections that fit nowhere are not a check, but no mistakes are");
        Check(ChapterWriter.Correct(Tale, [], out _) == null && Fixed(Tale, Entry("Rose won. Osei cried. It rained.", "") + "," + Entry("It rained. A fire came.", ""), 2) == null, "an answer without a list, or one that takes out most of the chapter, is not used");

        LogLine Last() => Master.Chapters[^1];
        void SayChapter() => SayRaw("""{"title":"Rose Wins","text":"Rose won. Osei cried.\n\nThey slept."}""");
        void SayCheck() => SayRaw("""{"corrections":[{"sentence":"Rose Wins","record":"r","corrected":"Mia Wins"},{"sentence":"Rose won.","record":"r","corrected":"Mia won."}]}""");
        const string First = "Rose Wins\nRose won. Osei cried.\n\nThey slept.", Better = "Mia Wins\nMia won. Osei cried.\n\nThey slept.";
        IEnumerable Written()
        {
            Messages.Clear();
            yield return Ticks(1);
            Master.Record("The well ran dry", told: true);
            SayChapter();
            Master.WriteChapter();
            while (Master.WritesChapter && !Master.AwaitsClick) yield return 0;
        }

        MainTabWindow_Story.page = MainTabWindow_Story.Page.Chronicle;
        ShowStory();
        Check(!new Settings().checkChapters, "the fact check is off until the player wants it");
        Set.askFirst = false;
        int asked = Asked;
        yield return Written();
        Check(Asked == asked + 1 && Last().text == First, "without it a chapter is one request");

        Set.checkChapters = true;
        Set.Write();
        Check(SavedSettings().checkChapters, "the choice is saved");
        (asked, int used, int chapters) = (Asked, Set.CallsUsed, Master.Chapters.Count);
        Messages.Clear();
        yield return Ticks(1);
        Master.Record("The well ran dry", told: true);
        Master.ToKnow = "Rose and Mia are sisters.";
        SayChapter();
        SayCheck();
        bool idle = !ProblemReport.AwaitsAnswer;
        Master.WriteChapter();
        Check(idle && ProblemReport.AwaitsAnswer && !Master.AwaitsAnswer, "the AI is at work while it writes a chapter, and idle before");
        while (!Master.ChecksChapter) yield return 0;
        Check(Master.WritesChapter && Last().text == First && LastMessage() == "", "the first version is kept while it is checked, but not announced yet: " + LastMessage());
        while (Master.WritesChapter) yield return 0;
        string report = LastReport;
        Master.ToKnow = "";
        Check(Asked == asked + 2 && Set.CallsUsed == used + 2 && Master.Chapters.Count == chapters + 1 && Last().text == Better, $"with it a chapter is two requests, both count for the limit, and the mistakes are gone: {Asked - asked}, {Set.CallsUsed - used}, {Last().text}");
        Check(HasAll(report, "The well ran dry", "--- WHO IS WHO", $"{Protocol.ToKnowTitle}\n«Rose and Mia are sisters.»", "(check this) ---\n" + First) && !report.Contains("Write the chapter.") && !report.Contains("Secret raid"), "the check gets the same record, what the player wants it to know and the chapter, and none of the secrets");
        Check(LastMessage().Contains("\"Mia Wins\"") && LastMessage().Contains("Corrected sentences: 2"), "the player hears how much was corrected: " + LastMessage());
        Check(ProblemReport.Write().Contains("REQUEST: Checking a chapter, at "), "the problem report has the check");
        yield return Shot("story-chapter-checked");

        foreach (string broken in (string[])["crash", "no list", "limit reached"])
        {
            Messages.Clear();
            yield return Ticks(1);
            Master.Record("The well ran dry", told: true);
            SayChapter();
            if (broken == "crash") Say(null, "crash");
            if (broken == "no list") SayRaw("""{"title":"Mia Wins","text":"Mia won."}""");
            if (broken == "limit reached") Set.callLimit = Set.CallsUsed + 1;
            asked = Asked;
            Master.WriteChapter();
            while (Master.WritesChapter) yield return 0;
            Check(Asked == asked + (broken == "limit reached" ? 1 : 2) && Last().text == First && LastMessage().Contains("could not be checked"), $"{broken}: the first version stays, and the player hears why: {LastMessage()}");
            Set.callLimit = 1000;
        }

        Set.askFirst = true;
        asked = Asked;
        yield return Written();
        yield return Frames(20);
        Check(Asked == asked + 1 && Master.AwaitsClick && Master.SendLetter != null && Last().text == First && Master.ChapterAwaitsClick, "the check waits for a click of its own, and the chapter can be read meanwhile");
        yield return Shot("story-chapter-waits");
        SayCheck();
        Master.Click();
        while (Master.WritesChapter) yield return 0;
        Check(Asked == asked + 2 && !Master.AwaitsClick && Last().text == Better, $"and goes on after it: {Asked - asked}, {Last().text}");

        foreach (string end in (string[])["half a day later", "another service", "the AI is off", "the check is off"])
        {
            asked = Asked;
            yield return Written();
            if (end == "half a day later") SetField("giveUpTick", FieldOf("writer", Master), NowTick - 1);
            if (end == "another service") Set.service = "codex";
            if (end == "the AI is off") Set.aiOn = false;
            if (end == "the check is off") Set.checkChapters = false;
            while (Master.WritesChapter) yield return 0;
            (Set.service, Set.aiOn, Set.checkChapters) = ("claude", true, true);
            Check(Asked == asked + 1 && Last().text == First && !Master.AwaitsClick, $"{end}: the check that nobody sent is dropped, and the chapter stays");
        }
        (Set.askFirst, Set.checkChapters) = (false, false);
        yield return AnsweredWhilePaused();
        yield return SavedBook();
    }

    private static IEnumerable AnsweredWhilePaused()
    {
        string[] deals = ["Bread deal", "Cloth deal", "Stone deal"];
        List<string> told = [];
        void Answer(string deal) => ((ChoiceLetter_Story)Letter(deal)).Choices.First().action();
        IEnumerable Chapter(string answeredMeanwhile = null)
        {
            SayRaw("""{"title":"A Deal","text":"They said yes."}""");
            Master.WriteChapter();
            if (answeredMeanwhile != null) Answer(answeredMeanwhile);
            while (Master.WritesChapter) yield return 0;
            told.Add(Commas(deals.Where(deal => LastReport.Contains($"answered \"{deal}\""))));
        }

        yield return Ticks(1);
        int tick = NowTick;
        foreach (string deal in deals) RunSteps(deal, AskStep(deal, "Pay?", Choice("Yes"), Choice("No")));
        Answer(deals[0]);
        yield return Chapter(answeredMeanwhile: deals[1]);
        yield return Chapter();
        bool nothingNew = ChapterWriter.WhyNot(Master) != null;
        Answer(deals[2]);
        yield return Chapter();
        bool paused = NowTick == tick;
        yield return Ticks(1);
        Master.Record("The well ran dry", told: true);
        yield return Chapter();
        Check(paused && nothingNew && told.SequenceEqual([.. deals, ""]), $"while the game is paused, each answer is in the next chapter and in no other: {string.Join(" | ", told)}");
    }

    private static IEnumerable SavedBook()
    {
        string folder = Path.Combine(GenFilePaths.SaveDataFolderPath, "UnwrittenBooks"), name = Faction.OfPlayer.Name;
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        File.WriteAllText(folder, "");
        Messages.Clear();
        StoryBook.SaveAndShow(Master);
        Check(!Find.WindowStack.IsOpen<Dialog_MessageBox>() && LastMessage().Contains("could not be saved"), "a book that can't be saved is told to the player: " + LastMessage());
        File.Delete(folder);

        foreach (string colony in (string[])["New: \"A/B\\C\" <1>?*|", "CON", "...", "Base #2", "新しい町"])
        {
            Faction.OfPlayer.Name = colony;
            string first = StoryBook.Save(Master), text = File.ReadAllText(first);
            File.WriteAllText(first, "mine");
            string second = StoryBook.Save(Master);
            Check(Path.GetDirectoryName(first) == Path.GetFullPath(folder) && first != second && File.ReadAllText(first) == "mine" && File.ReadAllText(second) == text && text.StartsWith(colony) && Text.ForPlayer(first) == first, $"the colony {colony} gets a file, and a second one next to it: {Path.GetFileName(first)}, {Path.GetFileName(second)}");
        }
        Faction.OfPlayer.Name = name;
        string book = StoryBook.Write(Master);
        SaveText("book.txt", book);
        int[] places = [.. Master.Chapters.Select((chapter, i) => book.IndexOf($"Chapter {i + 1}: {ChapterWriter.TitleOf(chapter)}\n{MainTabWindow_Story.When(chapter.tick)}\n\n{ChapterWriter.TextOf(chapter)}"))];
        Check(places.Length > 2 && places[0] > 0 && places.SequenceEqual(places.Order()), "the book has every chapter with its title and date, in order");
        StoryBook.SaveAndShow(Master);
        yield return ShotThenClose<Dialog_MessageBox>("book-saved");
    }
}
#endif
