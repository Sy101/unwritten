#if DEBUG
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using HarmonyLib;
using UnityEngine;

namespace Unwritten;

public partial class SelfTest
{
    private static readonly List<string> visited = [];
    private static bool DontOpen(string url) { visited.Add(url); return false; }

    private static void NewPlayer()
    {
        (Set.service, Set.model, Set.program, Set.serviceChosen) = ("claude", "sonnet", FakeProgram, false);
        OurMod.here = null;
        SetField("looked", OurMod, null);
        SetField("lookAgain", OurMod, float.MaxValue); // Or a local model on this computer is chosen meanwhile.
    }

    // Clicks as in SettingsTest, which calls this.
    private static IEnumerable FirstSetup()
    {
        const string SignInButton = "button Sign in with your browser", Key = "sk-or-v1-test0123456789wxyz";
        var harmony = new Harmony("Sy101.Unwritten.Browser");
        harmony.Patch(AccessTools.Method(typeof(Application), nameof(Application.OpenURL)), new(DontOpen));
        var before = (Set.service, Set.model, Set.correctionModel, Set.program, Set.serviceChosen);

        NewPlayer();
        yield return OpenSettings();
        Check(Shows(SignInButton) && Shows("button Set it up") && Shows("button Other ways") && !Service.All.Any(service => Shows("button " + service.Label.Shown)), "a new player sees two free choices and one way to the rest: " + string.Join(" | ", drawn.Select(each => each.text)));
        yield return ShotFits("setup-choices", "and they fit without scrolling");
        yield return Click("button Other ways");
        var others = Find.WindowStack.WindowOfType<FloatMenu>();
        var names = ((List<FloatMenuOption>)FieldOf("options", others)).Select(option => option.Label).ToList();
        Check(names.Count == Service.All.Length - 1 && new[] { "Claude plan", "ChatGPT plan", "Google AI plan" }.All(plan => names.Any(name => name.Contains(plan))), "the plans and keys are all behind the other ways: " + Commas(names));
        yield return Shot("setup-other-ways", 5);
        CloseWindow<FloatMenu>();
        yield return Frames(5);
        yield return Click("button Set it up");
        Check(Set is { service: "local", Untouched: false } && visited.Count == 0, "a model on the own computer is one click");
        yield return ShotFits("setup-own-computer", "without a program the page names a model, and fits");
        yield return Click("button Open our guide");
        Check(visited is [Service.LocalGuide], "and opens our guide: " + Commas(visited));
        visited.Clear();

        NewPlayer();
        (Set.service, Set.model) = ("openrouter", "~openai/gpt-sol-latest"); // As in settings from before the player had to choose.
        yield return Frames(5);
        yield return Click(SignInButton);
        int Port() => int.Parse(Regex.Match(visited[^1], @"localhost%3A(\d+)%2Fcallback").Groups[1].Value);
        bool Listening(int port) => IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(each => each.Port == port);
        Check(visited.Count == 1 && visited[0].StartsWith("https://openrouter.ai/auth?") && visited[0].Contains("&limit=5") && Set is { service: "openrouter", model: Service.FreeModels, AskFirst: false }, "one click opens the browser and chooses the free models");
        int port = Port();
        Check(Listening(port) && !Shows(SignInButton), "the mod waits for the answer");
        yield return ShotFits("setup-waiting", "while it waits the settings fit");
        using (var browser = new HttpClient())
        {
            var visit = browser.GetAsync($"http://127.0.0.1:{port}/callback?code=evil&state=evil");
            while (!visit.IsCompleted) yield return 0;
            Check(visit.Result.StatusCode == System.Net.HttpStatusCode.BadRequest && OurMod.signIn is { IsCompleted: false }, "somebody else's answer changes nothing");
        }
        yield return Click("button Cancel");
        Check(OurMod.signIn == null && !Listening(port) && Shows(SignInButton), "cancelled, nothing listens any more");
        yield return Click(SignInButton);
        port = Port();
        bool listened = Listening(port);
        yield return LeaveSettings();
        Check(visited.Count == 2 && listened && !Listening(port), "nor once the settings are closed");

        yield return OpenSettings();
        OurMod.signIn = Task.FromResult<(string, Phrase)>((null, new("Unwritten.WebServiceSaid", "OpenRouter", "403", "Authorization code expired")));
        yield return ShotFits("setup-failed", "a sign-in that failed says why, and can be tried again", () => Shows(SignInButton) && Shows("button Paste"));
        OurMod.signIn = Task.FromResult<(string, Phrase)>((Key, null));
        yield return Frames(5);
        Check(Set.Key == Key && SavedSettings().keys["openrouter"] == Key && OurMod.signIn == null && Set.Missing == null, "the key arrives in the settings and is saved at once");
        (Set.model, Set.correctionModel) = ("~openai/gpt-sol-latest", Service.FreeModels);
        Check(Set.Correcting.timeout.TotalSeconds == 180 && Set.Planning.timeout.TotalSeconds < 180, "the slow free models get more time, whatever they are used for");
        (Set.model, Set.correctionModel) = (Service.FreeModels, "");
        Check(!Log.Messages.Any(message => message.text.Contains(Key)) && !ProblemReport.Write().Contains(Key), "but is in no log and no problem report");
        yield return ShotFits("setup-signed-in", "signed in, the settings fit");
        yield return LeaveSettings();

        Set.keys.Remove("openrouter");
        (Set.service, Set.model, Set.correctionModel, Set.program, Set.serviceChosen) = before; // Without the path, the tests after this would ask the real Claude Code.
        harmony.UnpatchAll(harmony.Id);
    }
}
#endif
