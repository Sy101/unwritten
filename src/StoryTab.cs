using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using static Unwritten.Phrase;

namespace Unwritten;

public class MainButtonWorker_Story : MainButtonWorker_ToggleTab
{
    public override bool Visible => base.Visible && GameMaster.Current is { Active: true };
}

public class MainTabWindow_Story : MainTabWindow
{
    internal enum Page { Decisions, Chronicle, Plans, Talk }

    internal static Page page = Page.Decisions;
    internal static bool spoilers;
    internal const float TitleWidth = 760 - 2 * StandardMargin - 270;
    private readonly List<TabRecord> tabs = [];
    private Vector2 scroll;
    private float height;
    private List<(int tick, string when, string text, bool quiet, LogLine chapter)> history = [];
    internal string message = "";

    public override Vector2 RequestedTabSize => new(760, 560);

    public MainTabWindow_Story() => closeOnAccept = false;

    public override void PreOpen()
    {
        base.PreOpen();
        tabs.Clear();
        if (page == Page.Talk && !Settings.Current.talk) page = Page.Decisions;
        foreach (var each in Enum.GetValues<Page>().Where(each => each != Page.Talk || Settings.Current.talk))
            tabs.Add(new TabRecord(Say("Unwritten.StoryPage." + each), () => { page = each; scroll = Vector2.zero; }, () => page == each));
        spoilers = false;
        history = [];
    }

    public override void DoWindowContents(Rect inRect)
    {
        preventCameraMotion = page == Page.Talk && GUI.GetNameOfFocusedControl() == "UnwrittenTalk"; // Or W, A, S and D would move the map too.
        if (GameMaster.Current is not { } master) return;
        var settings = Settings.Current;
        bool away = settings.aiOn && !master.Thinking && !master.AiInCharge && master.Problem != null;
        Verse.Text.Font = GameFont.Medium;
        GUI.color = away ? ColorLibrary.Yellow : Color.white;
        Widgets.Label(new Rect(0, 0, TitleWidth, 34), Say("Unwritten.State." + (!settings.aiOn ? "Off" : master.AwaitsClick ? "WaitingForYou" : master.Thinking ? "Planning" : master.AiInCharge ? "InCharge" : away ? "Away" : "Waiting")));
        GUI.color = Color.white;
        Verse.Text.Font = GameFont.Small;

        if (Widgets.ButtonText(new Rect(inRect.width - 125, 0, 125, 32), Say("Unwritten.Settings"))) Find.WindowStack.Add(new Dialog_ModSettings(UnwrittenMod.Instance));
        bool send = master.AwaitsClick;
        string whyNot = send ? null : !settings.aiOn ? Say("Unwritten.AiIsOff") : settings.Untouched ? Settings.NoneChosen.Shown : master.Thinking ? Say("Unwritten.AlreadyPlanning") : settings.AtLimit ? GameMaster.LimitText.Shown : null;
        var planNow = new Rect(inRect.width - 260, 0, 125, 32);
        TooltipHandler.TipRegion(planNow, whyNot ?? (send ? Alert_Send.What : Say("Unwritten.PlanNow.Tip")));
        if (Widgets.ButtonText(planNow, send ? Say("Unwritten.Send") : Say("Unwritten.PlanNow"), active: whyNot == null) && !master.JustClicked)
        {
            if (send) { master.Click(); return; }
            master.PlanNow(byPlayer: true);
            Messages.Message(Say("Unwritten.WillPlan"), MessageTypeDefOf.NeutralEvent, historical: false);
        }

        string details = Details(master);
        float y = 38, detailsHeight = Verse.Text.CalcHeight(details, inRect.width);
        Widgets.Label(new Rect(0, y, inRect.width, detailsHeight), details);
        y += detailsHeight;
        var report = new Rect(inRect.width - 170, y, 170, 28);
        TooltipHandler.TipRegion(report, Say("Unwritten.CopyReport.Tip"));
        if (Widgets.ButtonText(report, Say("Unwritten.CopyReport")))
        {
            GUIUtility.systemCopyBuffer = ProblemReport.Write();
            Messages.Message(Say("Unwritten.ReportCopied"), MessageTypeDefOf.NeutralEvent, historical: false);
        }
        string used = settings.Usage.Shown;
        float usedHeight = Mathf.Max(24, Verse.Text.CalcHeight(used, report.x - 10));
        if (settings.aiOn)
        {
            var usage = new Rect(0, y, report.x - 10, usedHeight);
            GUI.color = ColoredText.SubtleGrayColor;
            Widgets.Label(usage, used);
            GUI.color = Color.white;
            TooltipHandler.TipRegion(usage, Say("Unwritten.Usage.Tip") + (settings.UsageDetails is { } cost ? "\n\n" + cost : ""));
        }
        y += usedHeight + 8 + TabDrawer.TabHeight;

        var body = new Rect(0, y, inRect.width, inRect.height - y);
        Widgets.DrawMenuSection(body);
        TabDrawer.DrawTabs(body, tabs);
        body = body.ContractedBy(12);
        if (page == Page.Plans)
        {
            string label = Say("Unwritten.ShowSpoilers");
            Widgets.CheckboxLabeled(new Rect(body.x, body.y, Wide(label, 150, 34), 26), label, ref spoilers);
            body.yMin += 34;
        }
        else if (page == Page.Chronicle)
        {
            string noChapter = master.WritesChapter ? Say("Unwritten.ChapterInWork") : ChapterWriter.WhyNot(master);
            string copyLabel = Say("Unwritten.CopyHistory"), writeLabel = Say(master.WritesChapter ? "Unwritten.Writing" : "Unwritten.WriteChapter");
            float copyWidth = Wide(copyLabel, 125, 20), writeWidth = Wide(writeLabel, 135, 20);
            var write = new Rect(body.xMax - copyWidth - 10 - writeWidth, body.y, writeWidth, 28);
            TooltipHandler.TipRegion(write, noChapter ?? Say("Unwritten.WriteChapter.Tip", (string)Find.Storyteller.def.LabelCap, settings.Service.Label));
            if (Button(write, writeLabel, noChapter == null)) master.WriteChapter();

            var copy = new Rect(body.xMax - copyWidth, body.y, copyWidth, 28);
            TooltipHandler.TipRegion(copy, Say("Unwritten.CopyHistory.Tip"));
            if (Button(copy, copyLabel, master.History.Count > 0))
            {
                GUIUtility.systemCopyBuffer = History(master);
                Messages.Message(Say("Unwritten.HistoryCopied"), MessageTypeDefOf.NeutralEvent, historical: false);
            }
            body.yMin += 34;
        }
        else if (page == Page.Talk)
        {
            WriteMessage(new Rect(body.x, body.y, body.width, 30), master);
            body.yMin += 40;
        }
        // A long history takes too much time to put together every frame, because of the names in it.
        if (page == Page.Chronicle && history.Count != master.History.Count + master.Chapters.Count) history = Lines(master).ToList();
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
        string whyNot = !Settings.Current.aiOn ? Say("Unwritten.AiIsOff") : Settings.Current.Untouched ? Settings.NoneChosen.Shown : master.Prayers.Waiting.Any(plea => plea.Direct) ? Say("Unwritten.TimeHasToRun", Prayers.Name) : Settings.Current.AtLimit ? GameMaster.LimitText.Shown : null;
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
        int left = master.NextPlanTick - Find.TickManager.TicksGame;
        Phrase next = master.AwaitsClick ? new("Unwritten.ClickSend") : master.Thinking ? new("Unwritten.AwaitsAnswer") : left <= 0 ? new("Unwritten.PlansWhenTimeRuns") : new("Unwritten.NextPlan", left.ToStringTicksToPeriod());
        return new[] { master.Thinking ? null : master.Problem, next, master.AiInCharge ? null : new("Unwritten.BackupUntilThen", backup) }.Where(part => part != null)
            .Aggregate((some, more) => new("Unwritten.NextSentence", some, more)).Shown;
    }

    // Lines carry ticks, because turning one into a date is slow and only needed for those that are drawn.
    private static IEnumerable<(int tick, string when, string text, bool quiet, LogLine chapter)> Lines(GameMaster master)
    {
        switch (page)
        {
            case Page.Decisions:
                foreach (var line in master.Decisions.Reverse()) yield return (line.tick, null, line.Shown, line.problem, null);
                break;
            case Page.Chronicle:
                int number = master.Chapters.Count;
                foreach (var line in master.History.Concat(master.Chapters).OrderBy(line => line.tick).Reverse())
                    yield return master.Chapters.Contains(line) ? (line.tick, null, Say("Unwritten.Chapter", $"{number--}", ChapterWriter.TitleOf(line)), false, line) : (line.tick, null, line.Shown, false, null);
                break;
            case Page.Talk:
                foreach (var plea in master.Prayers.All.Where(plea => plea.Direct).Reverse())
                {
                    yield return (0, Prayers.Name, plea.waiting ? "..." : plea.answer == "" ? Say("Unwritten.IgnoredYou") : plea.answer, plea.waiting, null);
                    yield return (0, Say("Unwritten.You"), plea.words, false, null);
                }
                break;
            case Page.Plans when spoilers:
                foreach (var item in master.Plans.OrderBy(item => item.tick)) yield return (0, Say("Unwritten.In", Math.Max(0, item.tick - Find.TickManager.TicksGame).ToStringTicksToPeriod()), item.title.Shown, false, null);
                foreach (var (when, text) in master.AddOn.Upcoming) yield return (0, when, text, false, null);
                foreach (var roll in master.Held) yield return (0, Say("Unwritten.Undecided"), roll.what.Shown, false, null);
                foreach (var entry in master.Sky) yield return (0, Say("Unwritten.WeatherAhead"), Say("Unwritten.WeatherFor", (string)DefDatabase<WeatherDef>.GetNamedSilentFail(entry.weather)?.LabelCap ?? entry.weather, entry.ticks.ToStringTicksToPeriod()), false, null);
                if (master.Notes != "") yield return (0, Say("Unwritten.Notes"), Text.ForPlayer(master.Notes), false, null);
                break;
        }
    }

    internal static string When(int tick) => GenDate.DateShortStringAt(GenDate.TickGameToAbs(tick), Find.CurrentMap != null ? Find.WorldGrid.LongLatOf(Find.CurrentMap.Tile) : Vector2.zero);

    private void DrawLines(Rect rect, List<(int tick, string when, string text, bool quiet, LogLine chapter)> lines, string none)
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
            float rowHeight = Mathf.Max(28, Verse.Text.CalcHeight(lines[i].text, view.width - whenWidth) + 8);
            if (lines[i].when is { } who) rowHeight = Mathf.Max(rowHeight, Verse.Text.CalcHeight(who, whenWidth - 8) + 8);
            var row = new Rect(0, y, view.width, rowHeight);
            y += rowHeight;
            if (row.yMax < scroll.y || row.y > scroll.y + rect.height) continue;
            if (i % 2 == 1) Widgets.DrawLightHighlight(row);
            GUI.color = ColoredText.SubtleGrayColor;
            string when = WhenOf(lines[i]);
            if (i == 0 || when != WhenOf(lines[i - 1])) Widgets.Label(new Rect(4, row.y + 4, whenWidth - 8, rowHeight), when);
            if (!lines[i].quiet) GUI.color = Color.white;
            if (lines[i].chapter is { } chapter)
            {
                GUI.color = Mouse.IsOver(row) ? Widgets.MouseoverOptionColor : Widgets.NormalOptionColor;
                TooltipHandler.TipRegion(row, Say("Unwritten.OpenChapter"));
                if (Widgets.ButtonInvisible(row)) ChapterWriter.Read(chapter);
            }
            Widgets.Label(new Rect(whenWidth, row.y + 4, view.width - whenWidth, rowHeight), lines[i].text);
            GUI.color = Color.white;
        }
        height = y;
        Widgets.EndScrollView();

        static string WhenOf((int tick, string when, string text, bool quiet, LogLine chapter) line) => line.when ?? When(line.tick);
    }
}

public class Alert_Send : Alert
{
    public static string What => Say("Unwritten.WantsToAsk", Settings.Current.Service.Label);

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
        new DiaOption(Say("Unwritten.Send")) { resolveTree = true, action = () => GameMaster.Current?.Click() },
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
