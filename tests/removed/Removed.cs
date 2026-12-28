using System.Collections;
using System.Diagnostics;
using HarmonyLib;

namespace Removed;

// Not a GameComponent, or the saves of this test would name a class that is gone in the next game.
[HarmonyPatch(typeof(Game), nameof(Game.UpdatePlay))]
[StaticConstructorOnStartup]
public static class Test
{
    private static readonly List<string> Results = [];
    private static IEnumerator<int> script;

    static Test() => new Harmony("Unwritten.Removed").PatchAll(typeof(Test).Assembly);

    private static void Postfix()
    {
        if (LongEventHandler.AnyEventNowOrWaiting) return;
        Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
        script ??= Script().GetEnumerator();
        bool more = false;
        try { more = script.MoveNext(); }
        catch (Exception e) { Results.Add("FAIL the test itself broke: " + e); }
        if (more) return;
        string start = Results.Any(line => line.StartsWith("FAIL")) ? "FAIL" : "PASS";
        File.WriteAllText(Path.Combine(GenFilePaths.SaveDataFolderPath, "selftest.txt"), $"{start} {Results.Count} checks\n{string.Join("\n", Results)}\n");
        Root.Shutdown();
    }

    private static void Check(bool ok, string what) => Results.Add((ok ? "ok   " : "FAIL ") + what);

    private static void NoErrors(string when)
    {
        var errors = Log.Messages.Where(message => message.type == LogMessageType.Error).Select(message => message.text.Split('\n')[0])
            .Where(text => !text.StartsWith("Tried loading mod with the same packageId")).Distinct().ToList();
        Check(errors.Count == 0, $"no errors {when}: {string.Concat(errors.Select(error => "\n       " + error))}");
        Log.Clear();
    }

    private static IEnumerable<int> Load(string name)
    {
        GameDataSaveLoader.LoadGame(name);
        yield return 0;
        while (LongEventHandler.AnyEventNowOrWaiting) yield return 0;
        for (int i = 0; i < 5; i++) yield return 0;
        Prefs.AutomaticPauseMode = AutomaticPauseMode.Never;
    }

    private static IEnumerable<int> Play(int ticks)
    {
        while (ticks > 0)
        {
            for (var clock = Stopwatch.StartNew(); ticks > 0 && clock.ElapsedMilliseconds < 200; ticks--) Find.TickManager.DoSingleTick();
            yield return 0;
        }
    }

    private static IEnumerable<int> Script()
    {
        NoErrors("before loading");
        foreach (int _ in Load("unwritten-full")) yield return 0;
        NoErrors("when the colony is loaded without the mod");
        var letters = Find.LetterStack.LettersListForReading;
        Check(Find.Maps.Count > 0 && Find.CurrentMap.mapPawns.FreeColonistsCount > 0 && Find.Storyteller.def == StorytellerDefOf.Cassandra, "the colony is there, with its backup storyteller: " + Find.Storyteller.def);
        Check(new[] { "Shelter?", "Still there?", "Thieves" }.All(label => letters.Any(letter => letter is StandardLetter && letter.Label.Resolve() == label)) && letters.All(letter => letter.GetType().Assembly == typeof(Letter).Assembly), "open questions are ordinary letters now: " + string.Join(", ", letters.Select(letter => $"{letter.Label} ({letter.GetType().Name})")));
        foreach (var letter in letters.ToList())
        {
            letter.OpenLetter();
            for (int i = 0; i < 5; i++) yield return 0;
            Find.WindowStack.TryRemove(typeof(Dialog_NodeTreeWithFactionInfo), false);
        }
        NoErrors("when its letters are read");
        foreach (int _ in Play(GenDate.TicksPerDay + GenDate.TicksPerHour)) yield return 0;
        NoErrors("in a day of play");
        GameDataSaveLoader.SaveGame("unwritten-plain");
        string save = File.ReadAllText(GenFilePaths.FilePathForSavedGame("unwritten-plain"));
        var left = save.Split('\n').Where(line => line.Contains("Unwritten_") || line.Contains("\"Unwritten.") || line.Contains("<unwritten")).Select(line => line.Trim()).Distinct().ToList();
        Check(left.Count == 0, "saved again, nothing of the mod is left: " + string.Join(" ", left.Take(8)));
        foreach (int _ in Load("unwritten-plain")) yield return 0;
        foreach (int _ in Play(GenDate.TicksPerHour)) yield return 0;
        NoErrors("when that is loaded once more");
    }
}
