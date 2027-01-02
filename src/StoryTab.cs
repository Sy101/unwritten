using HarmonyLib;
using UnityEngine;
using static Unwritten.Phrase;

namespace Unwritten;

public class MainTabWindow_Story : MainTabWindow
{
    internal enum Page { Decisions, Chronicle, Plans, Talk }

    internal static Page page = Page.Decisions;
    internal static bool spoilers;
    internal const float TitleWidth = 760 - 2 * StandardMargin - 270, AnimalGap = 8, AnimalWidth = 52;
    private readonly List<TabRecord> tabs = [];
    private Vector2 scroll;
    private Texture2D animal;
    private float animalX;
    private float height;
    private List<Entry> history = [];
    private (int, int, bool) historyOf;
    private readonly Dictionary<string, string> shortened = [];
    internal string message = "";

    // Lines carry ticks, because turning one into a date is slow and only needed for those that are drawn.
    private readonly record struct Entry(string Text, string When = null, int Tick = 0, bool Quiet = false, LogLine Chapter = null);

    public override Vector2 RequestedTabSize => new(760, 596);

    public MainTabWindow_Story() => closeOnAccept = false;

    public override void PreOpen()
    {
        base.PreOpen();
        tabs.Clear();
        if (page == Page.Talk && !Settings.Current.talk) page = Page.Decisions;
        foreach (var each in Enum.GetValues<Page>().Where(each => each != Page.Talk || Settings.Current.talk))
            tabs.Add(new TabRecord(Say("Unwritten.StoryPage." + each), () => { page = each; scroll = Vector2.zero; }, () => page == each));
        spoilers = false;
        (history, historyOf) = ([], default);
        shortened.Clear();
    }

    public override void DoWindowContents(Rect inRect)
    {
        preventCameraMotion = page == Page.Talk && GUI.GetNameOfFocusedControl() == "UnwrittenTalk"; // Or W, A, S and D would move the map too.
        animal = null;
        if (GameMaster.Current is not { } master) return;
        var settings = Settings.Current;
        bool away = master.Active && settings.aiOn && !master.Thinking && !master.AiInCharge && master.Problem != null;
        GUI.color = away ? ColorLibrary.Yellow : Color.white;
        string state = !master.Active ? "NotTelling" : !settings.aiOn ? "Off" : master.AwaitsClick ? "WaitingForYou" : master.Thinking ? "Planning" : master.AiInCharge ? "InCharge" : away ? "Away" : "Waiting";
        string title = Say("Unwritten.State." + state);
        animal = state is "NotTelling" or "Off" or "Away" ? null : Portrait.Animal(master);
        if (animal != null) title = title.TrimEnd('.');
        else if (state == "Planning" && master.AwaitsAnswer) title = title.TrimEnd('.') + GenText.MarchingEllipsis();
        UnwrittenMod.Title(new Rect(0, 0, TitleWidth, 34), title);
        Verse.Text.Font = GameFont.Medium;
        animalX = Verse.Text.CalcSize(title).x + AnimalGap;
        Verse.Text.Font = GameFont.Small;
        GUI.color = Color.white;

        if (Widgets.ButtonText(new Rect(inRect.width - 125, 0, 125, 32), Say("Unwritten.Settings"))) Find.WindowStack.Add(new Dialog_ModSettings(UnwrittenMod.Instance));
        if (!master.Active)
        {
            DrawWithoutAi(inRect, master);
            return;
        }
        bool send = master.AwaitsClick;
        string whyNot = send ? null : settings.WhyNoRequest(master.Thinking ? Say("Unwritten.AlreadyPlanning") : null);
        var planNow = new Rect(inRect.width - 260, 0, 125, 32);
        TooltipHandler.TipRegion(planNow, whyNot ?? (send ? Alert_Send.What : Say("Unwritten.PlanNow.Tip")));
        if (Widgets.ButtonText(planNow, send ? Say("Unwritten.Send") : Say("Unwritten.PlanNow"), active: whyNot == null) && !master.JustClicked)
        {
            if (send) { master.Click(); return; }
            master.PlanNow(byPlayer: true);
            Messages.Message(Say("Unwritten.WillPlan"), MessageTypeDefOf.NeutralEvent, historical: false);
        }

        string details = Details(master) + (Truce.Running is { } truce ? "\n" + Say("Unwritten.TruceLeft", truce.Name, (truce.end - Find.TickManager.TicksGame).ToStringTicksToPeriod()) : "") + (master.Attitude?.Line is { } feeling ? "\n" + feeling.Shown : "");
        float y = 38, detailsHeight = Verse.Text.CalcHeight(details, inRect.width);
        Widgets.Label(new Rect(0, y, inRect.width, detailsHeight), details);
        y += detailsHeight;
        var report = new Rect(inRect.width - 170, y, 170, 28);
        TooltipHandler.TipRegion(report, Say("Unwritten.CopyReport.Tip"));
        if (Widgets.ButtonText(report, Say("Unwritten.CopyReport"))) ProblemReport.Copy();
        string used = settings.Usage.Shown;
        float usedHeight = Mathf.Max(24, Verse.Text.CalcHeight(used, report.x - 10));
        if (settings.aiOn)
        {
            var usage = new Rect(0, y, report.x - 10, usedHeight);
            UnwrittenMod.Gray(usage, used);
            TooltipHandler.TipRegion(usage, Say("Unwritten.Usage.Tip") + (settings.UsageDetails is { } cost ? "\n\n" + cost : ""));
        }
        y += usedHeight + 8;

        string knowLabel = Say("Unwritten.ToKnow"), knows = master.ToKnow == "" ? Say("Unwritten.ToKnow.Example") : master.ToKnow.Replace("\r", "").Replace('\n', ' ');
        var know = new Rect(0, y, Wide(knowLabel, 125, 20), 28);
        if (Widgets.ButtonText(know, knowLabel)) Find.WindowStack.Add(new Dialog_ToKnow(master));
        var known = new Rect(know.xMax + 10, y + 3, inRect.width - know.xMax - 10, 24);
        UnwrittenMod.Gray(known, knows.Truncate(known.width, shortened));
        y += know.height + 8;
        DrawPage(new Rect(0, y, inRect.width, inRect.height - y), master);
    }

    private void DrawWithoutAi(Rect inRect, GameMaster master)
    {
        float y = 44;
        Dialog_Welcome.StorytellerStep(ref y, inRect.width);
        y += 10;
        if (Settings.Current.MissingWith(UnwrittenMod.ShownPath(Settings.Current)) != null)
        {
            Dialog_Welcome.AiStep(ref y, inRect.width);
            y += 10;
        }
        if (master.History.Count + master.Chapters.Count == 0) return;
        page = Page.Chronicle;
        DrawPage(new Rect(0, y, inRect.width, inRect.height - y), master);
    }

    private void DrawPage(Rect body, GameMaster master)
    {
        body.yMin += TabDrawer.TabHeight;
        Widgets.DrawMenuSection(body);
        TabDrawer.DrawTabs(body, master.Active ? tabs : tabs.FindAll(tab => tab.Selected));
        body = body.ContractedBy(12);
        if (page == Page.Plans)
        {
            string label = Say("Unwritten.ShowSpoilers");
            Widgets.CheckboxLabeled(new Rect(body.x, body.y, Wide(label, 150, 34), 26), label, ref spoilers);
            body.yMin += 34;
        }
        else if (page == Page.Chronicle)
        {
            string noChapter = master.ChecksChapter ? Say(master.ChapterAwaitsClick ? "Unwritten.ChapterAwaitsCheck" : "Unwritten.ChapterInCheck") : master.WritesChapter ? Say("Unwritten.ChapterInWork") : ChapterWriter.WhyNot(master);
            string copyLabel = Say("Unwritten.CopyHistory"), saveLabel = Say("Unwritten.SaveBook"), writeLabel = Say(master.ChapterAwaitsClick ? "Unwritten.WriteChapter" : master.ChecksChapter ? "Unwritten.Checking" : master.WritesChapter ? "Unwritten.Writing" : "Unwritten.WriteChapter");
            float copyWidth = Wide(copyLabel, 125, 20), writeWidth = Wide(writeLabel, 135, 20), saveWidth = Wide(saveLabel, 125, 20);
            var write = new Rect(body.xMax - copyWidth - 10 - writeWidth, body.y, writeWidth, 28);
            TooltipHandler.TipRegion(write, noChapter ?? Say("Unwritten.WriteChapter.Tip", (string)Find.Storyteller.def.LabelCap, Settings.Current.Service.Label) + (Settings.Current.checkChapters ? "\n\n" + Say("Unwritten.CheckCosts") : ""));
            if (Button(write, writeLabel, noChapter == null)) master.WriteChapter();

            var save = new Rect(write.x - 10 - saveWidth, body.y, saveWidth, 28);
            TooltipHandler.TipRegion(save, Say("Unwritten.SaveBook.Tip"));
            if (Button(save, saveLabel, master.Chapters.Count > 0)) StoryBook.SaveAndShow(master);

            var copy = new Rect(body.xMax - copyWidth, body.y, copyWidth, 28);
            TooltipHandler.TipRegion(copy, Say("Unwritten.CopyHistory.Tip"));
            if (Button(copy, copyLabel, master.History.Count > 0)) UnwrittenMod.Copy(History(master), "Unwritten.HistoryCopied");
            body.yMin += 34;
        }
        else if (page == Page.Talk)
        {
            WriteMessage(new Rect(body.x, body.y, body.width, 30), master);
            body.yMin += 40;
        }
        // A long history takes too much time to put together every frame, because of the names in it.
        var now = (master.History.Count, master.Chapters.Count, master.WritesChapter); // A check can change a title.
        if (page == Page.Chronicle && historyOf != now) (history, historyOf) = (Lines(master).ToList(), now);
        DrawLines(body, page == Page.Chronicle ? history : Lines(master).ToList(), page switch
        {
            Page.Talk => Say("Unwritten.NoTalk", Prayers.Name),
            Page.Decisions => Say("Unwritten.NoDecisions"),
            Page.Chronicle => Say("Unwritten.NoHistory"),
            _ when spoilers => Say("Unwritten.NoPlans"),
            _ => (master.Plans.Count switch { 0 => Say("Unwritten.NoEvents"), 1 => Say("Unwritten.OneEvent"), var count => Say("Unwritten.SomeEvents", $"{count}") })
                + master.AddOn.Progress,
        });
    }

    internal static string History(GameMaster master) =>
        Say("Unwritten.HistoryOf", Faction.OfPlayer.Name) + "\n\n" + string.Join("\n", master.History.Select(line => $"{When(line.tick)}: {line.Shown}"));

    // Drawn here because its head reaches above the area that DoWindowContents can draw in.
    protected override void LateWindowOnGUI(Rect inRect)
    {
        if (animal == null) return;
        const int Steps = 8, StepsPerSecond = 12;
        const float TitleBottom = 25, Height = AnimalWidth * 3 / 4;
        int picture = Exchange.AnyUnderway ? (int)(Time.realtimeSinceStartup * StepsPerSecond) % Steps : Steps;
        Widgets.DrawTexturePart(new Rect(inRect.x + animalX, inRect.y + TitleBottom - Height, AnimalWidth, Height), new Rect(picture / (Steps + 1f), 0, 1 / (Steps + 1f), 1), animal);
    }

    private static float Wide(string label, float least, float more) => Mathf.Max(least, Verse.Text.CalcSize(label).x + more);

    // The game's own button looks the same whether it can be clicked or not.
    private static bool Button(Rect rect, string label, bool active)
    {
        GUI.color = active ? Color.white : Color.gray;
        bool clicked = Widgets.ButtonText(rect, label, active: active);
        GUI.color = Color.white;
        return clicked;
    }

    private void WriteMessage(Rect row, GameMaster master)
    {
        string whyNot = Settings.Current.WhyNoRequest(master.Prayers.Waiting.Any(plea => plea.Direct) ? Say("Unwritten.TimeHasToRun", Prayers.Name) : null);
        bool enter = Event.current.type == EventType.KeyDown && Event.current.keyCode is KeyCode.Return or KeyCode.KeypadEnter && GUI.GetNameOfFocusedControl() == "UnwrittenTalk";
        if (enter) Event.current.Use();
        GUI.SetNextControlName("UnwrittenTalk");
        message = Widgets.TextField(row.LeftPartPixels(row.width - 110), message, Prayers.MaxWords);
        var send = row.RightPartPixels(100);
        if (whyNot != null) TooltipHandler.TipRegion(send, whyNot);
        if (!(Widgets.ButtonText(send, Say("Unwritten.Send"), active: whyNot == null) || enter) || whyNot != null || message.Trim() == "") return;
        master.Prayers.Say(new Plea { way = Way.Direct, words = message });
        message = "";
    }

    private static string Details(GameMaster master)
    {
        string backup = master.Backup.LabelCap;
        if (!Settings.Current.aiOn) return Say("Unwritten.TurnAiOn", backup);
        if (Settings.Current.Untouched) return Say("Unwritten.ChooseAi", backup);
        int left = master.NextPlanTick - Now;
        Phrase next = master.AwaitsClick ? new("Unwritten.ClickSend") : master.Thinking ? new("Unwritten.AwaitsAnswer") : left <= 0 ? new("Unwritten.PlansWhenTimeRuns") : new("Unwritten.NextPlan", left.ToStringTicksToPeriod());
        return (master.WhyBackupAi is { } why ? why.Shown + "\n" : "") + new[] { master.Thinking ? null : master.Problem, next, master.AiInCharge ? null : new("Unwritten.BackupUntilThen", backup) }.Where(part => part != null)
            .Aggregate((some, more) => new("Unwritten.NextSentence", some, more)).Shown;
    }

    private static IEnumerable<Entry> Lines(GameMaster master)
    {
        switch (page)
        {
            case Page.Decisions:
                foreach (var line in master.Decisions.Reverse()) yield return new(line.Shown, Tick: line.tick, Quiet: line.problem);
                break;
            case Page.Chronicle:
                int number = master.Chapters.Count;
                foreach (var line in master.History.Concat(master.Chapters).OrderBy(line => line.tick).Reverse())
                    yield return master.Chapters.Contains(line) ? new(Say("Unwritten.Chapter", $"{number--}", ChapterWriter.TitleOf(line)), Tick: line.tick, Chapter: line) : new(line.Shown, Tick: line.tick);
                break;
            case Page.Talk:
                foreach (var plea in master.Prayers.All.Where(plea => plea.Direct).Reverse())
                {
                    yield return new(plea.waiting ? "..." : plea.answer == "" ? Say("Unwritten.IgnoredYou") : plea.answer, Prayers.Name, Quiet: plea.waiting);
                    yield return new(plea.words, Say("Unwritten.You"));
                }
                break;
            case Page.Plans when spoilers:
                foreach (var item in master.Plans.OrderBy(item => item.tick)) yield return new(item.title.Shown, Say(Steps.WaitsUntil(item) != null ? "Unwritten.Within" : "Unwritten.In", Math.Max(0, (Steps.WaitsUntil(item) ?? item.tick) - Now).ToStringTicksToPeriod()));
                foreach (var (when, text) in master.AddOn.Upcoming) yield return new(text, when);
                foreach (var roll in master.Held) yield return new(roll.what.Shown, Say("Unwritten.Undecided"));
                foreach (var entry in master.Sky) yield return new(Say("Unwritten.WeatherFor", (string)DefDatabase<WeatherDef>.GetNamedSilentFail(entry.weather)?.LabelCap ?? entry.weather, entry.ticks.ToStringTicksToPeriod()), Say("Unwritten.WeatherAhead"));
                if (master.Notes != "") yield return new(Text.ForPlayer(master.Notes), Say("Unwritten.Notes"));
                break;
        }
    }

    internal static string When(int tick) => GenDate.DateShortStringAt(GenDate.TickGameToAbs(tick), Find.CurrentMap != null ? Find.WorldGrid.LongLatOf(Find.CurrentMap.Tile) : Vector2.zero);

    private void DrawLines(Rect rect, List<Entry> lines, string none)
    {
        if (lines.Count == 0)
        {
            (GUI.color, Verse.Text.Anchor) = (Color.gray, TextAnchor.UpperCenter);
            Widgets.Label(new Rect(rect.x, rect.y + 10, rect.width, rect.height - 10), none);
            (GUI.color, Verse.Text.Anchor) = (Color.white, TextAnchor.UpperLeft);
            return;
        }
        // Dates are longer in some languages, and only some have two digits for the day.
        float whenWidth = Mathf.Max(110, Enumerable.Range(0, 4).Max(quadrum => Verse.Text.CalcSize(When(quadrum * GenDate.TicksPerQuadrum)).x) + 25);
        var view = new Rect(0, 0, rect.width - 20, height);
        Widgets.BeginScrollView(rect, ref scroll, view);
        float y = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            float rowHeight = Mathf.Max(28, Verse.Text.CalcHeight(line.Text, view.width - whenWidth) + 8);
            if (line.When is { } who) rowHeight = Mathf.Max(rowHeight, Verse.Text.CalcHeight(who, whenWidth - 8) + 8);
            var row = new Rect(0, y, view.width, rowHeight);
            y += rowHeight;
            if (row.yMax < scroll.y || row.y > scroll.y + rect.height) continue;
            if (i % 2 == 1) Widgets.DrawLightHighlight(row);
            GUI.color = ColoredText.SubtleGrayColor;
            string when = WhenOf(line);
            if (i == 0 || when != WhenOf(lines[i - 1])) Widgets.Label(new Rect(4, row.y + 4, whenWidth - 8, rowHeight), when);
            if (!line.Quiet) GUI.color = Color.white;
            if (line.Chapter is { } chapter)
            {
                GUI.color = Mouse.IsOver(row) ? Widgets.MouseoverOptionColor : Widgets.NormalOptionColor;
                TooltipHandler.TipRegion(row, Say("Unwritten.OpenChapter"));
                if (Widgets.ButtonInvisible(row)) ChapterWriter.Read(chapter);
            }
            Widgets.Label(new Rect(whenWidth, row.y + 4, view.width - whenWidth, rowHeight), line.Text);
            GUI.color = Color.white;
        }
        height = y;
        Widgets.EndScrollView();

        static string WhenOf(Entry line) => line.When ?? When(line.Tick);
    }
}

public class Alert_Send : Alert
{
    public static string What => GameMaster.Current?.Question.Shown;

    public Alert_Send()
    {
        defaultLabel = Say("Unwritten.SendRequest");
        defaultPriority = AlertPriority.Medium;
    }

    public override TaggedString GetExplanation() => $"{What}\n\n{Say("Unwritten.SendRequest.Tip")}";

    public override AlertReport GetReport() => GameMaster.Current is { AwaitsClick: true };

    protected override void OnClick() => GameMaster.Current?.Click();
}

public class ChoiceLetter_Send : ChoiceLetter
{
    public override IEnumerable<DiaOption> Choices =>
    [
        new DiaOption(Say("Unwritten.Send")) { resolveTree = true, action = () => { if (GameMaster.Current is { } master && master.SendLetter == this) master.Click(); } },
        Option_Postpone,
    ];

    public override void Removed()
    {
        if (GameMaster.Current is { } master && master.SendLetter == this) master.SendLetter = null;
    }
}

// Only there while the letters are drawn, because the archive and other mods take what is in the list for something that happened in the colony.
[HarmonyPatch(typeof(LetterStack), nameof(LetterStack.LettersOnGUI))]
public static class SendLetterHook
{
    private static void Prefix(List<Letter> ___letters, out Letter __state)
    {
        __state = GameMaster.Current?.SendLetter;
        if (__state != null) ___letters.Add(__state);
    }

    private static void Finalizer(List<Letter> ___letters, Letter __state) => ___letters.Remove(__state);
}

public class Alert_StandIn : Alert
{
    public Alert_StandIn()
    {
        defaultLabel = Say("Unwritten.TellerAway");
        defaultPriority = AlertPriority.Medium;
    }

    public override TaggedString GetExplanation() =>
        $"{Say("Unwritten.StandsIn", (string)GameMaster.Current?.Backup.LabelCap)}\n\n{GameMaster.Current?.Problem?.Shown}\n\n{Say("Unwritten.TriesAgain")}";

    public override AlertReport GetReport() => GameMaster.Current is { Active: true, AiInCharge: false, Problem: not null } && Settings.Current.aiOn;

    protected override void OnClick() => Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("Unwritten_Story"));
}
