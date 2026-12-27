using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using static Unwritten.Phrase;

namespace Unwritten;

[HarmonyPatch(typeof(StorytellerUI), nameof(StorytellerUI.DrawStorytellerSelectionInterface))]
public static class StorytellerScreen
{
    private static string Tooltip => Say("Unwritten.Backup.Tip");

    public static IEnumerable<StorytellerDef> Options => DefDatabase<StorytellerDef>.AllDefs.Where(def => def.listVisible && !Catalog.IsOurs(def)).OrderBy(def => def.listOrder);

    private static readonly FieldInfo Description = AccessTools.Field(typeof(Def), nameof(Def.description));
    private static readonly MethodInfo Label = AccessTools.Method(typeof(Listing_Standard), nameof(Listing_Standard.Label), [typeof(string), typeof(float), typeof(TipSignal?)]);

    private static void Prefix() => Portrait.Show();

    // Not a postfix, because everything below the description has to move down.
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
    {
        bool near = false, done = false;
        foreach (var line in code)
        {
            if (near && !done && line.Calls(Label))
            {
                yield return new CodeInstruction(OpCodes.Ldarg_1); // ref StorytellerDef chosenStoryteller
                yield return new CodeInstruction(OpCodes.Ldind_Ref);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(StorytellerScreen), nameof(Describe)));
                done = true;
                continue;
            }
            near |= line.LoadsField(Description);
            yield return line;
        }
        if (!done) throw new InvalidOperationException("The storyteller screen is not as expected.");
    }

    private static Rect Describe(Listing_Standard list, string text, float maxHeight, TipSignal? tip, StorytellerDef chosen)
    {
        var place = list.Label(text, maxHeight, tip);
        if (!Catalog.IsOurs(chosen) || GameMaster.Current is not { } master) return place;
        try { Choose(list, master, chosen); }
        catch (Exception e) { Log.WarningOnce("[Unwritten] The choices for our storyteller could not be shown. " + e, 0x51A7); }
        finally { (GUI.color, Verse.Text.Anchor, Verse.Text.Font) = (Color.white, TextAnchor.UpperLeft, GameFont.Small); }
        return place;
    }

    private static void Choose(Listing_Standard list, GameMaster master, StorytellerDef chosen)
    {
        list.Gap(6);
        if (Catalog.PersonalityOf(chosen) == "")
        {
            if (list.ButtonTextLabeledPct(Say("Unwritten.Personality"), Say(master.OwnPersonality == "" ? "Unwritten.Balanced" : "Unwritten.YourOwn"), 0.45f, TextAnchor.MiddleLeft, null, Say("Unwritten.Personality.Tip")))
                Find.WindowStack.Add(new Dialog_Personality(master));
            if (list.ButtonTextLabeledPct(Say("Unwritten.Portrait"), Say(master.Portrait == "" ? "Default" : "Unwritten.YourOwn"), 0.45f, TextAnchor.MiddleLeft, null, Say("Unwritten.Portrait.Tip")))
            {
                if (master.Portrait == "") Portrait.Choose(master);
                else Find.WindowStack.Add(new FloatMenu([new FloatMenuOption(Say("Unwritten.OtherPicture"), () => Portrait.Choose(master)), new FloatMenuOption(Say("Default"), () => master.Portrait = "")]));
            }
        }
        if (list.ButtonTextLabeledPct(Say("Unwritten.Backup"), master.Backup.LabelCap, 0.45f, TextAnchor.MiddleLeft, null, Tooltip))
            Find.WindowStack.Add(new FloatMenu(Options.Select(def => new FloatMenuOption(def.LabelCap, () => master.Backup = def)).ToList()));
        GUI.color = ColoredText.SubtleGrayColor;
        list.Label(Say("Unwritten.Backup.Hint"), -1, (TipSignal?)Tooltip);
        GUI.color = Color.white;
        list.Gap(6);
    }
}
