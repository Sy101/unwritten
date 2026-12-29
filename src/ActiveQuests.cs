namespace Unwritten;

// Only what the game's own quest tab and alerts show, so that the AI can't give away what the player doesn't know yet.
public static class ActiveQuests
{
    private const int InDetail = 5;

    private static IEnumerable<Quest> All => Find.QuestManager.QuestsListForReading.Where(quest => !quest.hidden && !quest.dismissed && quest.State is QuestState.NotYetAccepted or QuestState.Ongoing)
        .OrderByDescending(quest => quest.State == QuestState.Ongoing).ThenByDescending(quest => quest.appearanceTick);

    public static IEnumerable<string> Report() => All.Select((quest, i) => Briefing.Safely("an active quest", () => Headline(quest) + (i < InDetail ? Details(quest) : "")));

    public static List<string> Lookup(string query) => Briefing.Lines("an active quest", () =>
        All.Where(quest => query != "" && Defences.Has(Text.Clean(quest.name, 60), query)).Take(2).Select(quest => "active quest: " + Headline(quest) + Details(quest, whole: true)));

    private static string Headline(Quest quest) => $"{Text.Clean(quest.name, 60)} ("
        + (quest.State == QuestState.NotYetAccepted ? "offered" + (quest.TicksUntilExpiry < 0 ? "" : $", {Time(quest.TicksUntilExpiry)} left to accept")
            : quest.initiallyAccepted ? $"running for {Time(quest.TicksSinceAccepted)}"
            : $"accepted {Time(quest.TicksSinceAccepted)} ago" + (quest.AccepterPawn is { } by ? " by " + Colony.Tag(by) : "")) + ")";

    private static string Time(int ticks) => ticks < GenDate.TicksPerDay ? $"{Conversation.Hours(ticks)} hours" : $"{Briefing.Days(ticks)} days";

    // Not cut in the middle of a number.
    private static string Short(string text, int max) => Text.Clean(text, max + 1) is var all && all.Length <= max ? all : all[..Math.Max(max / 2, all.LastIndexOf(' '))] + "...";

    private static string Details(Quest quest, bool whole = false)
    {
        var progress = Briefing.Lines("the progress of a quest", () => quest.PartsListForReading.Select(part => Progress(quest, part, whole)));
        var people = Briefing.Lines("the people of a quest", () => quest.QuestLookTargets.Where(CameraJumper.CanJump).Select(target => target.Thing).OfType<Pawn>().Where(pawn => pawn.RaceProps.Humanlike).Select(pawn => Colony.Tag(pawn) + (pawn.Dead ? " (dead)" : "")));
        var factions = Briefing.Lines("the factions of a quest", () => quest.root?.hideInvolvedFactionsInfo != false ? []
            : quest.InvolvedFactions.Where(faction => faction is { Hidden: false, IsPlayer: false }).Select(faction => Text.Clean(faction.Name, 40)));
        string about = Briefing.Safely("the description of a quest", () => Short(quest.description.Resolve(), whole ? 1200 : 160)) ?? "";
        int most = whole ? 10 : 3;
        string Some(string title, List<string> all) => all.Count == 0 ? "" : $". {title}: {all.Take(most).Listed()}{(all.Count > most ? $" and {all.Count - most} more" : "")}";
        return string.Concat(progress.Take(most).Select(line => ". " + line)) + Some("People", people) + Some("Factions", factions) + (about == "" ? "" : ". About: " + about);
    }

    private static string Progress(Quest quest, QuestPart part, bool whole)
    {
        var active = part as QuestPartActivable;
        if (active is { State: not QuestPartState.Enabled }) return "";
        string[] shown = [part.DescriptionPart, .. active == null || quest.State != QuestState.Ongoing ? [] : Now(active, whole)];
        return string.Join(". ", shown.Select(text => Short(text, whole ? 500 : 90)).Where(text => text != ""));
    }

    private static string[] Now(QuestPartActivable part, bool whole)
    {
        string timer = part.ExpiryInfoPart;
        return !part.AlertReport.active ? [timer] : whole ? [timer, part.AlertExplanation] : [timer.NullOrEmpty() ? part.AlertLabel : timer];
    }
}
