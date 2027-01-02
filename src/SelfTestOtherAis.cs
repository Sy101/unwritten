#if DEBUG
using System.Diagnostics;
using UnityEngine.InputSystem;

namespace Unwritten;

public partial class SelfTest
{
    private static void Try(params (string service, string model)[] ais) => Set.backupAis = [.. ais.Select(each => new BackupAi { service = each.service, model = each.model })];

    private static IEnumerable OtherAis()
    {
        List<string> got = [];
        Queue<JsonObject> local = [];
        using var server = UseLocal(got, () => local.TryDequeue(out var next) ? next : null);
        var (address, program, limit) = (Set.address, Set.program, Set.callLimit);
        UseAi("claude", "sonnet");
        Set.keys.Remove("openai"); // Or a real request would go there.
        IEnumerable Round()
        {
            PlanList.Clear(); // Only a few may wait at a time.
            return PlanRound();
        }
        int Failures() => (int)FieldOf("failures", Master);
        JsonObject Planned(string title) => Answer($"[{PlanEvent(title, 5, LetterStep("x", "y"))}]");

        Say(null, "limit");
        int asked = Asked;
        yield return Round();
        Check(got.Count == 0 && Asked == asked + 1 && ProblemSays("Usage limit reached") && !ProblemSays("Newest Sonnet"), $"without a list nobody else is asked, and the problem reads as before: {Master.Problem}");

        Try(("local", "qwen3:8b"));
        foreach (string trouble in new[] { "limit", "crash", "garbage", "hang", "signed out", "not installed" })
        {
            bool unsent = trouble is "signed out" or "not installed";
            if (trouble == "signed out") Login("none");
            else if (trouble == "not installed") Set.program = @"C:\nowhere\x.exe";
            else Say(null, trouble);
            local.Enqueue(Planned("Plan after " + trouble));
            int had = got.Count, used = Set.CallsUsed;
            asked = Asked;
            yield return Round();
            Login(null);
            Set.program = program;
            Check(got.Count == had + 1 && Asked == asked + (unsent ? 0 : 1) && Set.CallsUsed == used + (unsent ? 1 : 2) && InPlans("Plan after " + trouble) && Master.Problem == null && Failures() == 0
                && LastDecision.StartsWith($"Another AI made this plan: {Service.Get("local").Label.English}, qwen3:8b. Newest Sonnet: "), $"{trouble}: the next AI makes the plan, each request counts, and the player reads why: {Set.CallsUsed - used} requests, {Master.Problem} {LastDecision}");
        }
        Check(got[^1].Contains("CAN HAPPEN NOW") && got[^1].Contains("THE FACTS AGAIN") && got[^1].StartsWith("Bearer local-key"), "it gets the whole report, with the reminder for local models and its own key");
        yield return StoryShot("story-other-ai");

        asked = Asked;
        int before = got.Count;
        yield return QuietPlan();
        Check(Asked == asked + 1 && got.Count == before && !LastDecision.StartsWith("Another AI"), "the next plan is from the first AI again: " + LastDecision);

        Try(("claude", "sonnet"), ("claude", "haiku"), ("local", "qwen3:8b"));
        SayLookup("events", "trader");
        Say(null, "crash");
        SayPlan([PlanEvent("Bad", 2, EventStep("RaidEnmy"))]);
        Say(null, "crash");
        local.Enqueue(Planned("Corrected elsewhere"));
        asked = Asked;
        yield return Round();
        var models = UsedModels().Skip(asked).Select(each => each.Split(' ')[0]).ToList();
        Check(models.SequenceEqual(["sonnet", "sonnet", "haiku", "haiku"]) && got.Count == before + 1, $"the same service with another model counts as another AI, but the same model is not asked twice: {Commas(models)}");
        Check(File.ReadAllText(FakeFiles("prompt")[asked + 2]).Contains("HERE ARE THE RESULTS") && got[^1].Contains("HERE ARE THE RESULTS") && got[^1].Contains("=== MISTAKES ===") && InPlans("Corrected elsewhere") && !InPlans("Bad"), "what was looked up and what has to be corrected goes along to the next AI: " + Master.Problem);
        Check(HasAll(LastDecision, "Local model", "Newest Sonnet: ", "Newest Haiku: "), "and all who failed are named: " + LastDecision);

        Try(("local", "qwen3:8b"));
        SayPlan([PlanEvent("Good part", 2, LetterStep("x", "y")), PlanEvent("Bad", 2, EventStep("RaidEnmy"))]);
        Say(null, "crash");
        before = got.Count;
        yield return Round();
        Check(got.Count == before + 2 && InPlans("Good part") && Master.Problem == null && !LastDecision.StartsWith("Another AI"), $"if nobody can correct a plan, its good parts still happen, and a local model that breaks is asked once more without the schema: {got.Count - before} {Master.Problem} {LastDecision}");

        Say(null, "limit");
        int failed = Failures();
        yield return Round();
        int wait = Master.NextPlanTick - NowTick;
        Check(Failures() == failed + 1 && wait <= 4 * GenDate.TicksPerHour && HasAll(Master.Problem.English, "Newest Sonnet: ", "qwen3:8b: ") && LastDecision.StartsWith("No new plan. "), $"if all fail, it is one failure with the usual wait, and both reasons are there: {wait}, {Master.Problem}");
        yield return StoryShot("story-all-failed");

        Set.callLimit = Set.CallsUsed + 1;
        Say(null, "crash");
        before = got.Count;
        yield return Round();
        Check(got.Count == before && ProblemSays("request limit per") && Master.NextPlanTick - NowTick <= GenDate.TicksPerHour, "the request limit is for all AIs together: " + Master.Problem);
        Set.callLimit = limit;

        Try(("claude", "haiku"), ("claude", "opus"), ("local", "qwen3:8b"));
        for (int i = 0; i < 3; i++) Say(null, "hang");
        (asked, before) = (Asked, got.Count);
        yield return Round();
        Check(Asked == asked + 3 && got.Count == before && ProblemSays("took too long"), $"many slow AIs don't add up: {Asked - asked} asked, {Master.Problem}");

        Try(("openai", ""), ("local", "qwen3:8b"));
        Say(null, "crash");
        local.Enqueue(Planned("Past the missing key"));
        yield return Round();
        Check(InPlans("Past the missing key") && LastDecision.Contains("no API key for OpenAI"), "one without a key is passed over: " + LastDecision);

        Try(("local", "qwen3:8b"));
        Say(null, "crash");
        local.Enqueue(Planned("Once the settings are closed"));
        before = got.Count;
        ShowSettings();
        Master.PlanNow();
        yield return WaitForTalk();
        var talk = Talk(Master);
        var reply = (Task)FieldOf("waiting", talk);
        while (!reply.IsCompleted) yield return 0;
        yield return Frames(20);
        var untilThen = ((Stopwatch)FieldOf("clock", talk)).Elapsed;
        SetField("longest", talk, untilThen);
        var open = Stopwatch.StartNew();
        while (open.Elapsed < 2 * untilThen) yield return 0;
        bool waited = got.Count == before && Master.Thinking;
        CloseSettings();
        yield return WhileThinking();
        Check(waited && got.Count == before + 1 && Master.Problem == null, $"nobody on the list is asked while the player may still be changing it, and however long that takes, the next AI is asked after it: {got.Count - before}, {Master.Problem}");

        Set.askFirst = true;
        PlanList.Clear();
        Say(null, "hang");
        local.Enqueue(Planned("From the newly chosen AI"));
        (asked, before) = (Asked, got.Count);
        Master.PlanNow(byPlayer: true);
        yield return WaitForTalk();
        while (Asked == asked) yield return 0;
        UseAi("local", "qwen3:8b");
        OurMod.WriteSettings();
        yield return Ticks(300);
        Check(got.Count == before && Master.AwaitsClick && !Master.Thinking && Master.Problem == null, $"choosing another AI while the old one hangs drops that request, and the new one needs its own click: {Master.Problem}");
        Master.PlanNow(byPlayer: true);
        yield return WaitForTalk();
        yield return WhileThinking();
        Check(got.Count == before + 1 && InPlans("From the newly chosen AI") && Failures() == 0, $"then the new one makes the plan: {got.Count - before}, {Master.Problem}");
        local.Enqueue(JsonNode.Parse("""{"lookups":[{"kind":"log","query":"x"}],"events":[]}""").AsObject());
        before = got.Count;
        string here = Set.address;
        Master.PlanNow(byPlayer: true);
        yield return WaitForTalk();
        Set.address = "http://localhost:1/v1";
        yield return WhileThinking(untilAsked: true);
        Set.address = here;
        Check(got.Count == before + 1 && !Master.Thinking && ProblemSays("settings for the AI"), $"with another address, the old one gets nothing more: {got.Count - before}, {Master.Problem}");
        UseAi("claude", "sonnet");

        PlanList.Clear();
        asked = Asked;
        Set.program = @"C:\nowhere\x.exe";
        Master.PlanNow();
        for (int i = 0; i < 600 && !Master.Thinking; i++) yield return Ticks(1);
        bool scanning = Master.Thinking && Talk(Master) == null;
        Set.program = program;
        yield return Ticks(900);
        Check(scanning && Asked == asked && Master.AwaitsClick, $"an AI that can be asked again meanwhile still needs its click: {scanning}, {Asked - asked}");
        var old = Master.SendLetter;
        Master.SendLetter = null;
        old?.Choices.First().action();
        Check(old != null && Master.AwaitsClick, "a letter that no longer counts sends nothing");

        foreach (string then in new[] { "click", "removed", "other model", "too late", "off" })
        {
            PlanList.Clear();
            if (then == "click")
            {
                SayLookup("log", "x");
                local.Enqueue(JsonNode.Parse("""{"lookups":[{"kind":"log","query":"x"}],"events":[]}""").AsObject());
                local.Enqueue(Answer($"[{PlanEvent("Bad", 2, EventStep("RaidEnmy"))}]"));
                local.Enqueue(Planned("Clicked twice"));
            }
            Say(null, "crash");
            (asked, before) = (Asked, got.Count);
            Set.program = then == "off" ? @"C:\nowhere\x.exe" : program;
            Master.PlanNow(byPlayer: then != "off");
            yield return WaitForTalk();
            yield return WhileThinking(untilAsked: true);
            yield return Frames(20);
            Check(got.Count == before && Asked == asked + (then == "click" ? 2 : then == "off" ? 0 : 1) && Master.AwaitsClick && Master.SendLetter?.Text.Resolve() is { } text && HasAll(text, "Newest Sonnet: ", "The mod wants to ask Local model"), $"the next AI needs a click of its own, also after a lookup, which says who is asked and why: {Master.SendLetter?.Text.Resolve()}");
            if (then == "click")
            {
                yield return StoryShot("story-send-other-ai");
                var chapter = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(ChapterWriter));
                SetField("<AwaitsClick>k__BackingField", chapter, true);
                SetField("writer", Master, chapter);
                string question = Master.Question.English;
                SetField("writer", Master, null);
                Check(question.Contains(Set.Service.Label.English) && !question.Contains("Local model"), "while a chapter waits too, the click is for that, and says so: " + question);
                Master.Click();
            }
            if (then == "removed") Try();
            if (then == "other model") Try(("local", "qwen3:4b"));
            if (then == "too late") SetField("giveUpTick", Talk(Master), NowTick - 1);
            if (then == "off") Set.aiOn = false;
            yield return Frames(5);
            yield return WhileThinking();
            Check(got.Count == before + (then == "click" ? 3 : 0) && !Master.Thinking && (then != "click" || InPlans("Clicked twice")), $"after \"{then}\" it is asked only if the player clicked, and then one click covers the rest of the plan: {got.Count - before}, {Master.Problem}");
            Set.aiOn = true;
            Set.program = program;
            foreach (string left in Directory.GetFiles(Fake, "answer-*.json")) File.Delete(left);
            Try(("local", "qwen3:8b"));
            while (Master.JustClicked) yield return 0;
        }

        Set.askFirst = null;
        UseAi("openai", "gpt-6.2-sol");
        bool alone = Set.AskFirst;
        Try(("claude", "haiku"));
        Check(!alone && Set.AskFirst && !new Settings { service = "openai", askFirst = false, backupAis = Set.backupAis }.AskFirst, "a plan on the list asks before it sends too, unless the player decided otherwise");
        Try(("gone", "x"), ("mistral", "mistral-large-4-0"), ("local", "qwen3:8b"));
        Set.Write();
        var loaded = SavedSettings();
        Check(loaded.backupAis.Select(each => each.service + " " + each.model).SequenceEqual(["mistral mistral-large-4-0", "local qwen3:8b"]) && loaded.service == "openai", "the list is there after a restart, without a service the mod no longer has: " + Commas(loaded.backupAis.Select(each => each.service)));
        Check(!new Settings { backupAis = Set.backupAis }.BackupAis.Any(), "as long as no first AI is chosen, none of them is asked");

        Try();
        server.Dispose();
        (Set.address, Set.askFirst) = (Service.LocalAddress, false);
        Set.keys.Remove("local");
        UseAi("claude", "sonnet");
        yield return QuietPlan();
    }

    private static IEnumerable OtherAisPage()
    {
        IEnumerable Add(Service service)
        {
            yield return Click("button +  Add an AI");
            var options = (List<FloatMenuOption>)FieldOf("options", Find.WindowStack.Windows.OfType<FloatMenu>().Single());
            options.Single(option => option.Label == service.Label.Shown).action();
            CloseWindow<FloatMenu>();
            yield return Frames(5);
        }
        foreach (var window in Find.WindowStack.Windows.OfType<Dialog_GiveName>().ToList()) window.Close(false);
        Set.askFirst = null;
        UseAi("openrouter", Service.Get("openrouter").DefaultModel);
        Set.Key = "sk-test-0123456789wxyz";
        yield return OpenSettings(UnwrittenMod.Page.Advanced);
        yield return ShotFits("settings-other-ais-none", "without other AIs, the advanced settings fit");
        yield return Add(Service.Get("openrouter"));
        Check(Set.backupAis is [{ service: "openrouter", model: "~openai/gpt-sol-latest" }], $"the same service comes with a model that is not in use yet: {Set.backupAis.FirstOrDefault()?.model}");
        yield return Shot("settings-other-ais-one", 0);
        yield return Click("button Newest GPT Sol");
        CloseWindow<FloatMenu>();
        OurMod.typing = "1. " + Service.Get("openrouter").Label.Shown;
        yield return Frames(5);
        yield return Click("field ~openai/gpt-sol-latest");
        yield return Press(Key.End, 1);
        yield return Type("x:free");
        yield return Click("button OK");
        Check(OurMod.typing == null && Set.backupAis[0].model == "~openai/gpt-sol-latestx:free", $"any other model can be typed: {Set.backupAis[0].model}");

        yield return Add(Service.Get("claude"));
        var warning = Find.WindowStack.Windows.OfType<Dialog_MessageBox>().SingleOrDefault();
        Check(Set.backupAis.Count == 1 && warning?.text.Resolve().Contains("Anthropic has not approved it") == true, "a plan is only added after the player has read what the risk is");
        yield return Shot("settings-other-ais-risk", 0);
        warning?.buttonAAction();
        CloseWindow<Dialog_MessageBox>();
        yield return Add(Service.Get("local"));
        yield return Shot("settings-other-ais", 0);
        Check(Set.backupAis.Select(each => each.service).SequenceEqual(["openrouter", "claude", "local"]) && Set.service == "openrouter" && Set.AskFirst, $"they are asked in the order they were added: {Commas(Set.backupAis.Select(each => each.service))}");
        Set.backupAis[2].model = @"C:\new\Muse Glimmer.gguf";
        UseAi("claude-key", "sonnet"); // So that the plan is asked with the test's own program too.
        Login("none");
        OurMod.TestConnection(Set.Using(Set.backupAis[1]));
        while (!OurMod.test.IsCompleted) yield return 0;
        yield return Frames(5);
        Check(OurMod.test?.Result?.English.Contains("not signed in") == true && Shows("button Copy command") && !OurMod.Failed, "the connection of each can be tested, which says nothing about the first AI");
        Check(Shows("button Muse Glimmer.gguf"), "a local model that is called by its file is shown without its folder");
        yield return Shot("settings-other-ais-signed-out", 0);
        Login(null);
        yield return LeaveSettings();
        Check(SavedSettings().service == "claude-key" && SavedSettings().backupAis.Select(each => each.model).SequenceEqual(Set.backupAis.Select(each => each.model)), "saved with the settings, and the first AI stays the first");
        Set.askFirst = false;
        Try();
        Set.keys.Remove("openrouter");
        UseAi("claude", "sonnet");
        OurMod.page = UnwrittenMod.Page.AI;
    }
}
#endif
