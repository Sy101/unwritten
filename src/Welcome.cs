using UnityEngine;
using static Unwritten.Phrase;

namespace Unwritten;

public class Dialog_Welcome : Window
{
    internal float height;
    internal float Room => InitialSize.y - 2 * Margin - 48;

    public Dialog_Welcome() => (forcePause, absorbInputAroundWindow) = (true, true);

    public override Vector2 InitialSize => new(680, 350);

    internal static void CloseButton(Window window, Rect inRect, string label, string tip)
    {
        var button = new Rect(inRect.center.x - ButtonSize.x / 2, inRect.height - ButtonSize.y, ButtonSize.x, ButtonSize.y);
        TooltipHandler.TipRegion(button, tip);
        if (Widgets.ButtonText(button, label)) window.Close();
    }

    internal static string Status(Settings settings)
    {
        var service = settings.Service;
        if (UnwrittenMod.Instance.Works) return UnwrittenMod.Worked(service);
        if (UnwrittenMod.Instance.Looking) return Say("Unwritten.LookingForAi");
        if (UnwrittenMod.Instance.Failed) return Say("Unwritten.TestFailed");
        if (settings.MissingWith(UnwrittenMod.ShownPath(settings)) is { } missing)
            return !settings.Untouched ? missing.Shown
                : UnwrittenMod.Instance.here is { Count: > 0 } here ? Say("Unwritten.FoundToChoose", string.Join(", ", here.Select(each => each.Program))) : Say("Unwritten.WaysToConnect");
        return service.Program == null ? Say("Unwritten.ChosenNotTested", service.Label)
            : Say("Unwritten.ProgramNotTested", service.Label) + (service.OnPlan ? "\n" + Say("Unwritten.OwnRisk") : "");
    }

    public override void DoWindowContents(Rect inRect)
    {
        var settings = Settings.Current;
        UnwrittenMod.Instance.LookAround(settings);
        UnwrittenMod.Title(new Rect(0, 0, inRect.width, 34), Say("Unwritten.Welcome"));
        Widgets.Label(new Rect(0, 40, inRect.width, 24), Say("Unwritten.ThankYou"));

        height = 76;
        bool works = UnwrittenMod.Instance.Works;
        if (Step(ref height, inRect.width, Say("Unwritten.YourAi"), Status(settings), works, Say(works ? "Unwritten.AiSettings" : "Unwritten.ConnectAi")))
        {
            UnwrittenMod.Instance.page = UnwrittenMod.Page.AI;
            Find.WindowStack.Add(new Dialog_ModSettings(UnwrittenMod.Instance));
        }
        height += 10;
        var teller = Find.Storyteller.def;
        bool ours = Catalog.IsOurs(teller);
        if (Step(ref height, inRect.width, Say("Unwritten.YourStoryteller"), Say(ours ? "Unwritten.PlayedByAi" : "Unwritten.NotPlayedByAi", (string)teller.LabelCap), ours, Say("Unwritten.ChooseStoryteller")))
            Find.WindowStack.Add(new Page_SelectStorytellerInGame());

        CloseButton(this, inRect, Say("Unwritten.StartPlaying"), Say("Unwritten.StartPlaying.Tip"));
    }

    internal static readonly Vector2 ButtonSize = new(190, 38);

    internal static bool Step(ref float height, float width, string title, string status, bool done, string button)
    {
        const float Padding = 14, TitleHeight = 24;
        float textWidth = width - ButtonSize.x - 3 * Padding, statusHeight = Verse.Text.CalcHeight(status, textWidth), text = TitleHeight + statusHeight;
        var box = new Rect(0, height, width, 84);
        height += Mathf.Max(box.height, text + 8);
        Widgets.DrawMenuSection(box);
        float y = box.center.y - text / 2;
        Widgets.Label(new Rect(Padding, y, textWidth, TitleHeight), title);
        if (done) GUI.DrawTexture(new Rect(Padding + Verse.Text.CalcSize(title).x + 6, y + 1, 20, 20), Widgets.CheckboxOnTex);
        UnwrittenMod.Gray(new Rect(Padding, y + TitleHeight, textWidth, statusHeight), status);
        return Widgets.ButtonText(new Rect(box.xMax - Padding - ButtonSize.x, box.center.y - ButtonSize.y / 2, ButtonSize.x, ButtonSize.y), button);
    }

    public override void PostClose()
    {
        base.PostClose();
        UnwrittenMod.Instance.test = null;
        Settings.Current.welcomed = true;
        Settings.Current.Write();
    }
}
