using UnityEngine;
using static Unwritten.Phrase;

namespace Unwritten;

public class Personality : DefModExtension
{
    public const int MaxLength = 1500;

    [NoTranslate] public string text; // Only the AI reads it.
    [NoTranslate] public string running;
}

public abstract class Dialog_Write : Window
{
    private readonly string title, help;
    private readonly int max;
    protected string text;
    private Vector2 scroll;

    public override Vector2 InitialSize => new(760, 660);

    protected Dialog_Write(string title, string help, string text, int max)
    {
        (this.title, this.help, this.max, this.text) = (title, help, max, text.Replace("\r", "")); // Loading a save adds \r, which would count as characters.
        (forcePause, absorbInputAroundWindow, closeOnClickedOutside, closeOnAccept, closeOnCancel) = (true, true, false, false, false);
    }

    protected abstract void Save();
    protected virtual void More(Rect box, Rect buttons) { }

    public override void DoWindowContents(Rect inRect)
    {
        UnwrittenMod.Title(new Rect(0, 0, inRect.width, 34), title);
        float y = 40, helpHeight = Verse.Text.CalcHeight(help, inRect.width);
        Widgets.Label(new Rect(0, y, inRect.width, helpHeight), help);
        y += helpHeight + 8;

        var box = new Rect(0, y, inRect.width, inRect.height - y - 74);
        var view = new Rect(0, 0, box.width - 20, Mathf.Max(box.height, Verse.Text.CalcHeight(text, box.width - 30) + 30));
        Widgets.BeginScrollView(box, ref scroll, view);
        GUI.SetNextControlName("UnwrittenText"); // Without a name it loses the focus whenever the text outgrows the box.
        text = Widgets.TextArea(view, text);
        Widgets.EndScrollView();
        if (text.Length > max) text = text[..max];
        UnwrittenMod.Gray(new Rect(0, inRect.height - 66, inRect.width, 24), Say("Unwritten.Characters", $"{text.Length}", $"{max}"));

        var buttons = new Rect(0, inRect.height - 36, inRect.width, 36);
        if (Widgets.ButtonText(buttons.LeftPartPixels(150), Say("Cancel"))) Close();
        More(box, buttons);
        if (!Widgets.ButtonText(buttons.RightPartPixels(150), Say("Save"))) return;
        Save();
        Close();
    }
}

public class Dialog_Personality(GameMaster master) : Dialog_Write(Say("Unwritten.OwnPersonality"), Say("Unwritten.OwnPersonality.Help"), master.OwnPersonality == "" ? Protocol.Balanced : master.OwnPersonality, Personality.MaxLength)
{
    protected override void Save() => master.OwnPersonality = text;

    protected override void More(Rect box, Rect buttons)
    {
        if (Widgets.ButtonText(new Rect(buttons.center.x - 75, buttons.y, 150, buttons.height), Say("Unwritten.StartFrom")))
            UnwrittenMod.Menu(DefDatabase<StorytellerDef>.AllDefs.Where(Catalog.IsOurs).OrderBy(def => def.listOrder)
                .Select(def => new FloatMenuOption(def == Catalog.Ours ? Say("Unwritten.Balanced") : def.LabelCap, () => text = Catalog.PersonalityOf(def) is { Length: > 0 } own ? own : Protocol.Balanced)));
    }
}

public class Dialog_ToKnow(GameMaster master) : Dialog_Write(Say("Unwritten.ToKnow"), Say("Unwritten.ToKnow.Help"), master.ToKnow, GameMaster.MaxToKnow)
{
    protected override void Save() => master.ToKnow = text;

    protected override void More(Rect box, Rect buttons)
    {
        if (text == "" && GUI.GetNameOfFocusedControl() != "UnwrittenText") UnwrittenMod.Gray(box.ContractedBy(6), Say("Unwritten.ToKnow.Example"));
    }
}
