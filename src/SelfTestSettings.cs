#if DEBUG
using System.Diagnostics;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Unwritten;

public partial class SelfTest
{
    private static readonly Queue<Action> inputs = [];
    private static readonly List<(string text, Rect where)> drawn = [];

    private static void NextInput() { if (inputs.TryDequeue(out var input)) input(); }
    private static void NewDrawing() => drawn.Clear();
    private static void SeeButton(Rect rect, string label) => See("button " + label, rect);
    private static void SeeField(Rect rect, string text) => See("field " + text, rect);
    private static void See(string text, Rect rect)
    {
        if (Event.current.type == EventType.repaint) drawn.Add((text, new Rect(GUIUtility.GUIToScreenPoint(rect.position), rect.size)));
    }
    private static bool Shows(string text) => drawn.Any(each => each.text == text);

    private static IEnumerable Entered()
    {
        while (inputs.Count > 0) yield return 0;
        yield return Frames(5);
    }

    private static IEnumerable Click(string text)
    {
        if (!Shows(text)) { Check(false, $"\"{text}\" is there to click: {string.Join(" | ", drawn.Select(each => each.text))}"); yield break; }
        var spot = drawn.First(each => each.text == text).where.center;
        var place = new Vector2(spot.x, Screen.height - 1 - spot.y);
        inputs.Enqueue(() => InputSystem.QueueMouseMove(place));
        inputs.Enqueue(() => InputSystem.QueueMouseButton(0, true, place));
        inputs.Enqueue(() => InputSystem.QueueMouseButton(0, false, place));
        yield return Entered();
    }

    private static IEnumerable Press(Key key, int times)
    {
        for (int i = 0; i < times; i++)
        {
            inputs.Enqueue(() => InputSystem.QueueKeyChange(key, true));
            inputs.Enqueue(() => InputSystem.QueueKeyChange(key, false));
        }
        return Entered();
    }

    private static IEnumerable Type(string text)
    {
        foreach (char letter in text) inputs.Enqueue(() => InputSystem.QueueTextInput(letter));
        return Entered();
    }

    private static IEnumerable OpenSettings(UnwrittenMod.Page page = UnwrittenMod.Page.AI)
    {
        OurMod.page = page;
        ShowSettings();
        return Frames(30);
    }

    private static IEnumerable LeaveSettings()
    {
        CloseSettings();
        return Frames(5);
    }

    private static IEnumerable SettingsTest()
    {
        var harmony = new Harmony("Sy101.Unwritten.Input");
        var dispatch = AccessTools.TypeByName("RimWorldWaylith.Imgui.ImguiDispatch");
        harmony.Patch(AccessTools.Method(dispatch, "DispatchInput"), new(NextInput));
        harmony.Patch(AccessTools.Method(dispatch, "Draw"), new(NewDrawing));
        harmony.Patch(AccessTools.Method(typeof(Widgets), "ButtonTextWorker"), new(SeeButton));
        harmony.Patch(AccessTools.Method(typeof(Widgets), nameof(Widgets.TextField), [typeof(Rect), typeof(string)]), new(SeeField));
        yield return RequestLimit();
        yield return ModelNames();
        yield return LateModels();
        yield return OtherAisPage();
        yield return FirstSetup();
        yield return OtherStoryteller();
        harmony.UnpatchAll(harmony.Id);
        yield return SavingFails();
        yield return PrayButton();
    }

    private static IEnumerable RequestLimit()
    {
        Set.callLimit = 40;
        yield return OpenSettings();
        yield return Click("field 40");
        yield return Press(Key.Backspace, 1);
        Check(Shows("field 4") && Set.callLimit == 40, $"a half-typed request limit doesn't count yet: {Set.callLimit}");
        yield return Press(Key.Backspace, 1);
        Check(Shows("field ") && Set.callLimit == 40, $"nor does an empty box: {Set.callLimit}");
        yield return LeaveSettings();
        yield return OpenSettings();
        Check(Shows("field 40") && Set.callLimit == 40, $"opened again, the box shows the limit that applies: {Set.callLimit}");
        yield return Shot("settings-limit", 0);

        yield return Click("field 40");
        yield return Press(Key.Backspace, 2);
        yield return Type("25");
        yield return Click("field 25");
        int whileTyping = Set.callLimit;
        OurMod.page = UnwrittenMod.Page.Advanced;
        yield return Frames(5);
        yield return LeaveSettings();
        Check(whileTyping == 40 && Set.callLimit == 25, $"a typed limit counts once the settings are closed: {whileTyping}, then {Set.callLimit}");
        Set.callLimit = 1000;
    }

    private static IEnumerable ModelNames()
    {
        foreach (string typed in (string[])["", "model(1)"])
        {
            Set.model = typed;
            yield return OpenSettings();
            Check(Shows("button Newest Sonnet") && Set.Model == "sonnet", $"instead of the model name \"{typed}\" the AI page shows the one that is used: {string.Join(" | ", drawn.Select(each => each.text))}");
            yield return Shot("settings-model-" + (typed == "" ? "empty" : "invalid"), 0);
            yield return LeaveSettings();
        }
        Set.model = "sonnet";
    }

    private static IEnumerable LateModels()
    {
        string address = $"http://localhost:{FreePort()}";
        using var server = new System.Net.HttpListener();
        server.Prefixes.Add(address + "/");
        server.Start();
        (Set.service, Set.model, Set.address) = ("local", "qwen3:8b", address);
        foreach (string meanwhile in (string[])["nothing", "closed", "another address"])
        {
            yield return OpenSettings();
            var asked = server.GetContextAsync();
            yield return Click("button qwen3:8b");
            while (!asked.IsCompleted) yield return 0;
            if (meanwhile == "closed") yield return LeaveSettings();
            if (meanwhile == "another address") Set.address = "http://localhost:1";
            yield return Frames(5);
            asked.Result.Response.Close(System.Text.Encoding.UTF8.GetBytes("""{"object":"list","data":[{"id":"qwen3:8b"},{"id":"gemma3:12b"}]}"""), false);
            for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < 1;) yield return 0;
            if (meanwhile == "closed") yield return OpenSettings(UnwrittenMod.Page.Story);
            Check(Find.WindowStack.IsOpen<FloatMenu>() == (meanwhile == "nothing"), $"a late list of models only comes up where it was asked for. Meanwhile: {meanwhile}");
            if (meanwhile == "nothing")
            {
                Set.takenModel = "qwen3:8b";
                bool advised = Set.NeedsAdvice;
                ((List<FloatMenuOption>)FieldOf("options", Find.WindowStack.WindowOfType<FloatMenu>())).First(option => option.Label == "qwen3:8b").action();
                Check(advised && !Set.NeedsAdvice, "once the player picks a model, even the same one, no other is recommended");
            }
            CloseWindow<FloatMenu>();
            yield return LeaveSettings();
            Set.address = address;
        }
        server.Stop();
        (Set.service, Set.model, Set.address) = ("claude", "sonnet", Service.LocalAddress);
        OurMod.page = UnwrittenMod.Page.AI;
    }

    private static string settingsFile, unsaved;
    private static void SeeUnsaved()
    {
        try { unsaved = File.ReadAllText(settingsFile); }
        catch (IOException e) { unsaved = e.Message; }
    }

    private static IEnumerable SavingFails()
    {
        string file = (string)AccessTools.Method(typeof(LoadedModManager), "GetSettingsFilename").Invoke(null, [OurMod.Content.FolderName, nameof(UnwrittenMod)]);
        string[] Files() => Directory.GetFiles(GenFilePaths.ConfigFolderPath, "Mod_*UnwrittenMod*");
        Login("api_key");
        UseAi("claude-key", "sonnet");
        Set.keys["openai"] = "sk-test-0123456789wxyz";
        Set.Write();
        string before = File.ReadAllText(file);
        int asked = Asked, used = Set.CallsUsed;
        SayPlan([PlanEvent("Paid plan", 5, LetterStep("x", "y"))]);
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) yield return PlanRound();
        Check(Asked == asked + 1 && Set.CallsUsed == used + 1 && Master.Problem == null && InPlans("Paid plan"), $"while the settings file is in use, the request is sent and its paid answer used: {Asked - asked} sent, {Set.CallsUsed - used} counted, {Master.Problem}");
        Check(File.ReadAllText(file) == before, "and the file stays as it was");
        Check(Log.Messages.Any(message => message.text.Contains("could not be saved")) && !Log.Messages.Any(message => message.text.Contains("sk-test-0123456789wxyz") && message.text.Contains("saved")), "the log says so, without what is in the file");
        Set.Write();
        var loaded = SavedSettings();
        Check(loaded.CallsUsed == Set.CallsUsed && loaded.Usage.English == Set.Usage.English && loaded.keys.Count == Set.keys.Count && Files().Length == 1, $"the next time it is saved whole, with nothing left beside it: {Commas(Files().Select(Path.GetFileName))}");

        var harmony = new Harmony("Sy101.Unwritten.Saving");
        harmony.Patch(AccessTools.Method(typeof(ScribeSaver), nameof(ScribeSaver.FinalizeSaving)), new(SeeUnsaved));
        (settingsFile, unsaved, before) = (file, null, File.ReadAllText(file));
        Set.Write();
        harmony.UnpatchAll(harmony.Id);
        Check(unsaved == before, "until the new file is whole, the old one stays, so a crash can't lose the keys");
        Login(null);
        UseAi("claude", "sonnet");
    }

    private static IEnumerable PrayButton()
    {
        var one = OurPeople.First(pawn => !pawn.Downed);
        bool all = Set.everyonePrays;
        Set.everyonePrays = true;
        string folder = Path.Combine(GenFilePaths.SaveDataFolderPath, "UnwrittenPortraits"), chosen = Path.Combine(GenFilePaths.SaveDataFolderPath, "pray-test.png");
        var picture = new Texture2D(58, 62, TextureFormat.RGBA32, false);
        picture.SetPixels32(Enumerable.Repeat(new Color32(200, 40, 40, 255), 58 * 62).ToArray());
        File.WriteAllBytes(chosen, picture.EncodeToPNG());
        Find.Selector.ClearSelection();
        Find.Selector.Select(one);
        Texture Icon() => one.GetGizmos().OfType<Command_Action>().Single(button => button.defaultLabel == "Pray").icon;

        Master.Portrait = "";
        var normal = Icon();
        Master.Portrait = Portrait.Add(chosen);
        var own = Icon();
        Check(own != normal && own == Catalog.Ours.portraitTinyTex, "the Pray button shows the colony's own portrait");
        yield return Shot("pray-own-portrait");
        Master.Portrait = "";
        Check(Icon() == normal, "and the normal one in a colony without");

        Master.Portrait = Portrait.Add(chosen);
        File.Delete(Path.Combine(folder, Master.Portrait));
        Portrait.Show("");
        bool missing = Icon() == normal;
        Portrait.Add(chosen);
        Check(missing && Icon() != normal, "a missing portrait is back once the same picture is chosen again");

        var harmony = new Harmony("Sy101.Unwritten.Picture");
        harmony.Patch(AccessTools.Method(typeof(Portrait), nameof(Portrait.Show), [typeof(string)]), new(Break));
        Check(Icon() != null, "a picture that can't be read doesn't cost a colonist their buttons");
        harmony.UnpatchAll(harmony.Id);
        Master.Portrait = "";
        Portrait.Show();
        Set.everyonePrays = all;
    }
}
#endif
