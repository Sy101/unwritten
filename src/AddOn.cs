using System.Collections;
using System.Text;
using HarmonyLib;

namespace Unwritten;

public class AddOn
{
    public static Func<AddOn> Make = () => new AddOn(); // Another mod sets this while mods load, before there is a game.

    public virtual bool Alone => false; // Nothing of ours may run, only the add-on.
    public virtual void Tick() { }
    public virtual void Update() { }
    public virtual void Stop() { }
    public virtual void Loaded() { }
    public virtual void ExposeData() { }

    public virtual bool AwaitsClick => false;
    public virtual void Click() { }

    // What Read returns runs once the plan counts.
    public virtual void Offer(ref string rules, ref string schema) { }
    public virtual Action Read(JsonObject answer, int mapId) => null;
    public virtual void Cancel(HashSet<int> ids) { }
    public virtual void Forget(Pawn gone) { }

    public virtual IEnumerable<string> OpenLetters => [];
    public virtual void Report(StringBuilder text) { }

    public virtual string Progress => "";
    public virtual IEnumerable<(string when, string text)> Upcoming => [];
}

internal static class Scripts
{
    // As in Unity: a script that comes out of a script is played to its end, and anything else waits for the next frame.
    internal static IEnumerable<int> Play(IEnumerable script)
    {
        foreach (object step in script) foreach (int _ in step is IEnumerable part ? Play(part) : [0]) yield return 0;
    }
}

// Letters of an add-on that is gone stay as ordinary ones, instead of an error for each.
[HarmonyPatch(typeof(BackCompatibility))]
internal static class LostLetters
{
    [HarmonyPostfix, HarmonyPatch(nameof(BackCompatibility.GetBackCompatibleType))]
    private static void Class(string providedClassName, ref Type __result)
    {
        if (__result == null && providedClassName == "Unwritten.ChoiceLetter_Custom") __result = typeof(StandardLetter);
    }

    [HarmonyPostfix, HarmonyPatch(nameof(BackCompatibility.BackCompatibleDefName))]
    private static void Definition(ref string __result)
    {
        if (__result == "Unwritten_CustomChoice" && DefDatabase<LetterDef>.GetNamedSilentFail(__result) == null) __result = "NeutralEvent";
    }
}
