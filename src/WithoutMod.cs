using HarmonyLib;
using Verse.AI;

namespace Unwritten;

// A save has to load without the mod, so the game finds nothing in it that it doesn't know. What is ours stands beside that, where only we look.
internal static class WithoutMod
{
    private const string OwnClass = "unwrittenClass";

    private static bool Saving => Scribe.mode == LoadSaveMode.Saving;
    private static bool Loading => Scribe.mode == LoadSaveMode.LoadingVars;

    [HarmonyPatch(typeof(Game), "ExposeSmallComponents")]
    private static class Components
    {
        private static bool Own(GameComponent component) => component?.GetType().Assembly == typeof(WithoutMod).Assembly;

        private static void Prefix(Game __instance, out List<GameComponent> __state)
        {
            __state = Saving ? __instance.components : null;
            if (Saving) __instance.components = __state.Where(component => !Own(component)).ToList();
        }

        private static void Postfix(Game __instance, List<GameComponent> __state)
        {
            if (!Saving && !Loading) return;
            var ours = __state?.Where(Own).ToList();
            Scribe_Collections.Look(ref ours, "unwrittenComponents", LookMode.Deep, __instance);
            if (!Loading || ours == null) return; // Older saves have them among the others.
            ours.RemoveAll(component => component == null);
            __instance.components.RemoveAll(empty => ours.Any(loaded => loaded.GetType() == empty.GetType()));
            __instance.components.AddRange(ours);
        }

        private static void Finalizer(Game __instance, List<GameComponent> __state)
        {
            if (__state != null) __instance.components = __state;
        }
    }

    [HarmonyPatch(typeof(ScribeSaver), nameof(ScribeSaver.WriteAttribute))]
    private static class SavedClass
    {
        private static void Prefix(ScribeSaver __instance, string attributeName, ref string value)
        {
            if (attributeName != "Class" || !value.StartsWith("Unwritten.", StringComparison.Ordinal) || Plain(GenTypes.GetTypeInAnyAssembly(value)) is not { } plain) return;
            __instance.WriteAttribute(OwnClass, value);
            value = plain.Name;
        }

        private static Type Plain(Type ours) =>
            typeof(Letter).IsAssignableFrom(ours) ? typeof(StandardLetter) : typeof(Thought_Memory).IsAssignableFrom(ours) ? typeof(Thought_Memory) : null;
    }

    [HarmonyPatch(typeof(BackCompatibility), nameof(BackCompatibility.GetBackCompatibleType))]
    private static class LoadedClass
    {
        private static void Postfix(System.Xml.XmlNode node, ref Type __result)
        {
            if (node?.Attributes?[OwnClass] is { } own && GenTypes.GetTypeInAnyAssembly(own.Value) is { } ours) __result = ours;
        }
    }

    private static void Hide<T>(ref T def, T plain, out T ours) where T : Def
    {
        ours = Saving && def?.defName.StartsWith("Unwritten_", StringComparison.Ordinal) == true ? def : null;
        if (ours != null) def = plain;
    }

    private static void Look<T>(ref T def, T ours) where T : Def, new()
    {
        Scribe_Defs.Look(ref ours, "unwrittenDef");
        if (Loading && ours != null) def = ours;
    }

    [HarmonyPatch(typeof(Letter), nameof(Letter.ExposeData))]
    private static class LetterDefinition
    {
        private static void Prefix(Letter __instance, out LetterDef __state) => Hide(ref __instance.def, LetterDefOf.NeutralEvent, out __state);
        private static void Postfix(Letter __instance, LetterDef __state) => Look(ref __instance.def, __state);
        private static void Finalizer(Letter __instance, LetterDef __state) => __instance.def = __state ?? __instance.def;
    }

    // The game takes away moods and jobs that have no definition, without an error.
    [HarmonyPatch(typeof(Thought), nameof(Thought.ExposeData))]
    private static class ThoughtDefinition
    {
        private static void Prefix(Thought __instance, out ThoughtDef __state) => Hide(ref __instance.def, null, out __state);
        private static void Postfix(Thought __instance, ThoughtDef __state) => Look(ref __instance.def, __state);
        private static void Finalizer(Thought __instance, ThoughtDef __state) => __instance.def = __state ?? __instance.def;
    }

    [HarmonyPatch(typeof(Job), nameof(Job.ExposeData))]
    private static class JobDefinition
    {
        private static void Prefix(Job __instance, out JobDef __state) => Hide(ref __instance.def, null, out __state);
        private static void Postfix(Job __instance, JobDef __state) => Look(ref __instance.def, __state);
        private static void Finalizer(Job __instance, JobDef __state) => __instance.def = __state ?? __instance.def;
    }

    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.ExposeData))]
    private static class CurrentJob
    {
        private static void Prefix(Pawn_JobTracker __instance, out (Job job, JobDriver_Pray driver) __state)
        {
            __state = Saving && __instance.curDriver is JobDriver_Pray driver ? (__instance.curJob, driver) : default;
            if (__state.driver != null) (__instance.curJob, __instance.curDriver) = (null, null);
        }

        private static void Postfix(Pawn_JobTracker __instance, Pawn ___pawn, (Job job, JobDriver_Pray driver) __state)
        {
            var (job, driver) = __state;
            if (!Loading && driver == null) return;
            Scribe_Deep.Look(ref job, "unwrittenJob");
            Scribe_Deep.Look(ref driver, "unwrittenDriver");
            if (!Loading || job == null || driver == null) return;
            (driver.pawn, driver.job) = (___pawn, job);
            (__instance.curJob, __instance.curDriver) = (job, driver);
        }

        private static void Finalizer(Pawn_JobTracker __instance, (Job job, JobDriver_Pray driver) __state)
        {
            if (__state.driver != null) (__instance.curJob, __instance.curDriver) = __state;
        }
    }
}
