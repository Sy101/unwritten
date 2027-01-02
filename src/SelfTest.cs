#if DEBUG
global using System.Collections;
using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse.AI.Group;

namespace Unwritten;

public partial class SelfTest(Game game) : GameComponent
{
    private static readonly bool Enabled = Environment.GetCommandLineArgs().Contains("-unwrittentest");
    private static readonly bool Live = Environment.GetCommandLineArgs().Contains("-unwrittenlive");
    private static readonly string[] Only = (Environment.GetEnvironmentVariable("UNWRITTEN_ONLY") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
    internal static Func<IEnumerable> Other;
    private static bool On => Enabled || Live || Bench || Long;
    internal static readonly string Fake = Environment.GetEnvironmentVariable("UNWRITTEN_FAKE");
    private static readonly List<string> Results = [];
    private static IEnumerator script;
    private static int answers;
    private readonly Game game = game;

    internal static Map Map => Find.CurrentMap;
    internal static GameMaster Master => GameMaster.Current;
    internal static Settings Set => Settings.Current;

    public override void StartedNewGame()
    {
        if (!On) return;
        Set.welcomed = true;
        UnwrittenMod.LookAt = []; // Or the AI programs that really run on this computer are found and chosen.
        (Set.serviceChosen, Set.askFirst) = (true, false);
        game.storyteller.def = Catalog.Ours;
        game.storyteller.Notify_DefChanged();
        Prefs.PauseOnLoad = false;
        Prefs.AutomaticPauseMode = AutomaticPauseMode.Never;
    }

    public override void GameComponentUpdate()
    {
        if (!On || Map == null || LongEventHandler.AnyEventNowOrWaiting) return;
        Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
        script ??= Scripts.Play(Other != null ? Other()
            : Long ? LongRun()
            : Bench ? Benchmark()
            : Live ? LiveScript()
            : Saved == "unwritten-plain" ? BackAgain()
            : Saved != null ? WithoutAddOn()
            : Mods ? ModScript()
            : OnlyPrayers != "" ? PrayersAlone()
            : OnlyLanguages ? EveryLanguage()
            : Only.Length > 0 ? OnlyParts()
            : Script()).GetEnumerator();
        bool more = false;
        try { more = script.MoveNext(); }
        catch (Exception e) { Results.Add("FAIL the test itself broke: " + e); }
        if (!more) Finish();
    }

    private static void Finish()
    {
        var errors = Log.Messages.Where(message => message.type == LogMessageType.Error).Select(message => message.text.Split('\n')[0])
            .Where(text => !text.StartsWith("Tried loading mod with the same packageId")).Distinct().ToList(); // Depends on what else is installed on this computer.
        if (!Long) Check(errors.Count == 0, $"no errors in the log: {string.Join(" | ", errors.Take(8))}"); // In weeks of play the game logs errors of its own.
        bool ok = !Results.Any(line => line.StartsWith("FAIL"));
        SaveText("selftest.txt", $"{(ok ? "PASS" : "FAIL")} {Results.Count} checks\n{string.Join("\n", Results)}\n");
        Root.Shutdown();
    }

    internal static void Check(bool ok, string what) => Results.Add((ok ? "ok   " : "FAIL ") + what);

    internal static void Say(JsonNode answer, string mode = "answer") =>
        File.WriteAllText(Path.Combine(Fake, $"answer-{++answers:000}.json"), new JsonObject { ["mode"] = mode, ["answer"] = answer }.ToJsonString());

    internal static JsonObject Answer(string events = "[]", string more = "") =>
        JsonNode.Parse($$"""{"lookups":[],"events":{{events}},"rolls":[],"notes":"n","reason":"test"{{more}}}""").AsObject();

    internal static void SayRaw(string json) => Say(JsonNode.Parse(json));

    private static void SayPlan(string[] events, string more = "") => Say(Answer($"[{string.Join(",", events)}]", more));

    private static void SayLookup(string kind, string query) => SayRaw($$"""{"lookups":[{"kind":"{{kind}}","query":"{{query}}"}],"events":[],"rolls":[],"notes":"","reason":""}""");

    internal static string PlanEvent(string title, int hours, params string[] steps) => $$"""{"title":"{{title}}","in_hours":{{hours}},"steps":[{{string.Join(",", steps)}}]}""";
    internal static string EventStep(string name, string more = "") => $$"""{"do":"event","name":"{{name}}"{{more}}}""";
    internal static string LetterStep(string title, string text, string more = "") => $$"""{"do":"letter","title":"{{title}}","text":"{{text}}"{{more}}}""";
    private static string AskStep(string title, string text, params string[] choices) => LetterStep(title, text, $",\"choices\":[{string.Join(",", choices)}]");
    private static string Choice(string label, params string[] steps) => $$"""{"label":"{{label}}","steps":[{{string.Join(",", steps)}}]}""";
    private static string DealStep(string title, params string[] steps) => AskStep(title, "Pay?", Choice("Yes", steps), Choice("No"));
    private static string GiveStep(string name, int amount) => $$"""{"do":"items","name":"{{name}}","amount":{{amount}}}""";
    private static string TakeStep(string name, int amount) => $$"""{"do":"take_items","name":"{{name}}","amount":{{amount}}}""";
    private static string DelayStep(int hours) => $$"""{"do":"delay","hours":{{hours}}}""";
    private static string ChanceStep(int percent, string steps, string otherwise = "") => $$"""{"do":"chance","percent":{{percent}},"steps":[{{steps}}],"otherwise":[{{otherwise}}]}""";
    private static string PawnStep(string kind, string who, string name = "") => $$"""{"do":"{{kind}}","who":"{{who}}","name":"{{name}}"}""";

    private static Scene SceneUntil(string title, int wait = 0, Map map = null, bool promised = false) =>
        new(Master, map ?? Map, new Planned { title = title, promised = promised, giveUpTick = NowTick + wait });
    internal static void RunSteps(string title, string steps, int wait = 0, Map map = null) => Steps.RunList(Json.Array($"[{steps}]"), SceneUntil(title, wait, map));

    private static List<string> Mistakes(JsonArray steps, Check check)
    {
        check.At = "test";
        Steps.CheckList(steps, check);
        return check.Errors;
    }

    internal static int NowTick => Find.TickManager.TicksGame;
    internal static UnwrittenMod OurMod => UnwrittenMod.Instance;
    private static bool ProblemSays(string words) => Master.Problem.English.Contains(words);
    private static List<Letter> LetterList => Find.LetterStack.LettersListForReading;
    internal static List<Pawn> OurPeople => Map.mapPawns.FreeColonistsSpawned;
    private static Pawn SameOne(Pawn before) => OurPeople.Find(pawn => pawn.thingIDNumber == before.thingIDNumber);
    internal static string LastDecision => Master.Decisions[^1].text;
    private static List<LogLine> HistoryList => (List<LogLine>)Master.History;
    private static int CountHeld(string kind) => Master.Held.Count(roll => roll.kind == kind);
    internal static List<Planned> PlanList => (List<Planned>)Master.Plans;
    private static Planned PlanTitled(string title) => PlanList.Find(item => item.title.English == title);
    internal static bool InPlans(string title) => PlanTitled(title) != null;
    private static int Unplan(string title) => PlanList.RemoveAll(item => item.title.English == title);
    private static void AddPlan(int id, string title, int tick, string steps) => PlanList.Add(new Planned { id = id, title = title, tick = tick, giveUpTick = tick, steps = $"[{steps}]" });

    internal static object FieldOf(string name, object of) => AccessTools.Field(of.GetType(), name).GetValue(of);
    internal static void SetField(string name, object of, object value) => AccessTools.Field(of.GetType(), name).SetValue(of, value);

    internal static void ShowSettings() => Find.WindowStack.Add(new Dialog_ModSettings(OurMod));
    internal static void CloseSettings() => CloseWindow<Dialog_ModSettings>();
    private static void ShowStorytellers() => Find.WindowStack.Add(new Page_SelectStorytellerInGame());
    internal static void ShowStory() => Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("Unwritten_Story"));

    internal static void CloseStory() => Find.MainTabsRoot.EscapeCurrentTab(false);

    internal static IEnumerable Shot(string name, int wait = 40)
    {
        yield return Frames(wait);
        ScreenshotTaker.TakeNonSteamShot(name);
        yield return Frames(20);
    }

    internal static IEnumerable ShotThenClose<T>(string name, int wait = 40)
    {
        yield return Shot(name, wait);
        CloseWindow<T>();
    }

    internal static IEnumerable StoryShot(string name)
    {
        foreach (var window in Find.WindowStack.Windows.OfType<Dialog_GiveName>().ToList()) window.Close(false);
        ShowStory();
        yield return Shot(name);
        CloseStory();
    }

    private static IEnumerable ShotFits(string name, string what, Func<bool> also = null)
    {
        yield return Frames(40);
        ScreenshotTaker.TakeNonSteamShot(name);
        Check(OurMod.height <= 528 && also?.Invoke() != false, $"{what}: {OurMod.height:0}"); // 528 is the room a page has in the game's settings window.
        yield return Frames(20);
    }

    private static void UseAi(string service, string model) => (Set.service, Set.model) = (service, model);
    private static void CorrectWith(string model, string effort) => (Set.correctionModel, Set.correctionEffort) = (model, effort);
    internal static void Login(string state) => Environment.SetEnvironmentVariable("UNWRITTEN_LOGIN", state);

    private static IEnumerable TestResult()
    {
        OurMod.TestConnection(Set);
        while (!OurMod.test.IsCompleted) yield return 0;
    }

    internal static string FakeProgram => Environment.GetEnvironmentVariable("UNWRITTEN_PROGRAM");
    internal static List<string> FakeFiles(string kind) => Directory.GetFiles(Fake, kind + "-*.txt").Order().ToList();
    internal static int Asked => FakeFiles("prompt").Count;
    internal static string LastReport => File.ReadAllText(FakeFiles("prompt")[^1]);
    internal static string ReportOf(Scan scan) => Briefing.Write(Master, scan, Map, out _);
    internal static string LastArguments => File.ReadAllText(FakeFiles("args")[^1]);

    internal static IEnumerable Ticks(int count)
    {
        while (count > 0)
        {
            var clock = Stopwatch.StartNew();
            for (; count > 0 && clock.ElapsedMilliseconds < 60; count--) Find.TickManager.DoSingleTick();
            yield return 0;
        }
    }

    internal static IEnumerable Frames(int count)
    {
        while (count-- > 0)
        {
            Messages.Clear();
            yield return 0;
        }
    }

    // Somebody can die by chance in the long test, and a plan without a letter about them is sent back.
    internal static IEnumerable PlanRound(bool letterDue = false)
    {
        if (!letterDue) NoLetterDue();
        Master.PlanNow();
        for (int i = 0; i < 200 && !Master.Thinking; i++) yield return Ticks(10);
        yield return WaitForTalk();
        var clock = Stopwatch.StartNew();
        while (Master.Thinking && clock.Elapsed.TotalSeconds < 300) yield return 0;
    }

    internal static IEnumerable QuietPlan(bool letterDue = false)
    {
        Say(Answer());
        return PlanRound(letterDue);
    }

    private static IEnumerable WhileThinking(bool untilAsked = false)
    {
        for (var clock = Stopwatch.StartNew(); Master.Thinking && !(untilAsked && Master.AwaitsClick) && clock.Elapsed.TotalSeconds < 60;) yield return 0;
    }

    private static IEnumerable WaitForTalk()
    {
        for (int i = 0; i < 3000 && Talk(Master) == null; i++) yield return Ticks(1);
    }

    private static void StartTalk()
    {
        Master.PlanNow();
        for (int i = 0; i < 6000 && Talk(Master) == null; i++) Find.TickManager.DoSingleTick();
    }

    private static Settings SavedSettings() => LoadedModManager.ReadModSettings<Settings>(OurMod.Content.FolderName, nameof(UnwrittenMod));

    private static Faction PermanentEnemy() => Find.FactionManager.AllFactionsVisible.First(faction => faction.def.permanentEnemy && faction.def.humanlikeFaction);

    internal static Thing PlaceNear(ThingDef def, int count, IntVec3 cell, Map map)
    {
        var thing = ThingMaker.MakeThing(def);
        thing.stackCount = count;
        GenPlace.TryPlaceThing(thing, cell, map, ThingPlaceMode.Near);
        return thing;
    }

    internal static T SpawnNear<T>(T thing, IntVec3 cell, int radius, Map map = null) where T : Thing
    {
        GenSpawn.Spawn(thing, CellFinder.RandomClosewalkCellNear(cell, map ?? Map, radius), map ?? Map);
        return thing;
    }

    internal static Thing Sword(QualityCategory quality, IntVec3 cell)
    {
        var sword = ThingMaker.MakeThing(ThingDef.Named("MeleeWeapon_LongSword"), ThingDefOf.Steel);
        sword.TryGetComp<CompQuality>().SetQuality(quality, ArtGenerationContext.Outsider);
        GenPlace.TryPlaceThing(sword, cell, Map, ThingPlaceMode.Near);
        return sword;
    }

    private static Thing Reactor(Map map)
    {
        var reactor = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Ship_Reactor), new IntVec3(10, 0, 10), map, WipeMode.Vanish);
        reactor.SetFaction(Faction.OfPlayer);
        return reactor;
    }

    private static int Stocked(Map map, ThingDef def) => Colony.Stock(map, def).Sum(thing => thing.stackCount);

    private static ThingDef AnyMachine => DefDatabase<ThingDef>.AllDefs.First(def => def.HasComp(typeof(CompBreakdownable)) && def.size.Area == 1 && !def.MadeFromStuff);

    private static IEnumerable<Thought_Story> StoryMoods(Pawn pawn) => pawn.needs.mood.thoughts.memories.Memories.OfType<Thought_Story>();

    private static void Mood(Pawn pawn, float level) => pawn.needs.mood.CurLevel = level;

    private static void Sadden(Pawn pawn) => Mood(pawn, pawn.mindState.mentalBreaker.BreakThresholdMinor - 0.01f);

    private static bool RollBreak(Pawn pawn)
    {
        // Worse breaks can knock someone out or make them leave.
        foreach (string field in (string[])["ticksBelowExtreme", "ticksBelowMajor", "ticksBelowMinor"]) SetField(field, pawn.mindState.mentalBreaker, field == "ticksBelowMinor" ? 3000 : 0);
        return pawn.mindState.mentalBreaker.TryDoRandomMoodCausedMentalBreak();
    }

    private static void Recover(Pawn pawn) => pawn.mindState.mentalStateHandler.CurState?.RecoverFromState();

    private static void BringToBreak(Pawn pawn)
    {
        Recover(pawn);
        SetField("ticksUntilCanDoMentalBreak", pawn.mindState.mentalBreaker, 0);
        WakeAll();
        Mood(pawn, 0.01f);
    }

    internal static Letter Letter(string label) => LetterList.FirstOrDefault(letter => letter.Label.Resolve().Contains(label));

    private static void WakeAll()
    {
        foreach (var pawn in OurPeople.ToList()) if (!pawn.Awake()) RestUtility.WakeUp(pawn);
    }

    private static int FreePort()
    {
        using var any = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        any.Start();
        return ((IPEndPoint)any.LocalEndpoint).Port;
    }

    private static string Completion(string content) =>
        new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["content"] = content } }) }.ToJsonString();

    // Not in the add-on's own tests: a mod that names a network class rehearses without its settings.
    internal static IDisposable UseLocal(List<string> got, Func<JsonObject> answer)
    {
        (Set.service, Set.model, Set.address) = ("local", "qwen3:8b", $"http://localhost:{FreePort()}");
        Set.Key = "local-key";
        var server = new HttpListener();
        server.Prefixes.Add(Set.Address + "/");
        server.Start();
        Task.Run(async () =>
        {
            while (server.IsListening)
            {
                var context = await server.GetContextAsync();
                string sent = context.Request.Headers["Authorization"] + " " + await new StreamReader(context.Request.InputStream).ReadToEndAsync();
                var said = answer();
                if (said == null) context.Response.StatusCode = 500;
                context.Response.Close(System.Text.Encoding.UTF8.GetBytes(Completion(said?.ToJsonString())), false);
                got.Add(sent);
            }
        });
        return server;
    }

    internal static List<string> UsedModels() => FakeFiles("args").Select(File.ReadAllLines).Select(args => args[Array.IndexOf(args, "--model") + 1] + " " + args[Array.IndexOf(args, "--effort") + 1]).ToList();

    internal static void CloseEmpty(ChoiceLetter empty, Action whileOpen = null)
    {
        empty.StartTimeout(1);
        Find.LetterStack.ReceiveLetter(empty);
        whileOpen?.Invoke();
        empty.Choices.FirstOrDefault(option => !option.disabled)?.action();
        Check(Letter("Nothing to choose") == null, "a question without choices can be closed: " + empty.def.defName);
        if (Letter("Nothing to choose") != null) Find.LetterStack.RemoveLetter(empty);
    }

    internal static readonly string Saved = Environment.GetEnvironmentVariable("UNWRITTEN_SAVED");

    internal static IEnumerable Load(string name)
    {
        GameDataSaveLoader.LoadGame(name);
        yield return 0;
        while (LongEventHandler.AnyEventNowOrWaiting) yield return 0;
        yield return Frames(5);
        Prefs.AutomaticPauseMode = AutomaticPauseMode.Never;
    }

    private static IEnumerable WithoutAddOn()
    {
        Set.program = FakeProgram;
        (Set.timeoutSeconds, Set.callLimit) = (5, 1000);
        yield return Load(Saved);
        Check(Master.AddOn.GetType() == typeof(AddOn) && Map.mapPawns.FreeColonistsCount > 0, "the colony loads without the add-on");
        Check(PlanList.All(Steps.Known) && Master.Decisions.Any(line => line.text.Contains("the mod it needs is missing")), "what only the add-on could run is cancelled, and the player is told: " + Master.Decisions.LastOrDefault()?.text);
        Check(Letter("A voice on the radio") is StandardLetter, "its open question is an ordinary letter now");
        yield return QuietPlan();
        string told = LastArguments + LastReport.Split("--- RECENT DAYS ---")[0].Replace("custom event \"The hunted stranger\"", "") + LastReport.Split("--- YOUR NOTES ---")[^1];
        Check(Master.Problem == null && !told.Contains("custom", StringComparison.OrdinalIgnoreCase), $"the AI goes on planning and hears nothing of custom events: {Master.Problem} {string.Join(" | ", told.Split('\n').Where(line => line.Contains("custom", StringComparison.OrdinalIgnoreCase)))}");
        yield return Ticks(GenDate.TicksPerHour);
        GameDataSaveLoader.SaveGame("unwritten-without");
        Check(!File.ReadAllText(GenFilePaths.FilePathForSavedGame("unwritten-without")).Contains("ChoiceLetter_Custom"), "saved again, nothing of it is left");
    }

    private static void Prepare()
    {
        Set.program = FakeProgram;
        (Set.model, Set.effort, Set.timeoutSeconds) = ("claude-opus-5-5", "high", 5);
        Set.callLimit = 1000;
        foreach (var def in DefDatabase<FactionDef>.AllDefs) def.allowedArrivalTemperatureRange = new FloatRange(-300, 300); // The random map can be too hot or cold for raiders and allies.
    }

    private static (Faction North, Faction South, Faction Pirates) TestFactions()
    {
        Faction Named(string name, string def)
        {
            if (Find.FactionManager.AllFactionsListForReading.Find(faction => faction.Name == name) is { } known) return known;
            FactionGenerator.CreateFactionAndAddToManager(FactionDef.Named(def));
            var made = Find.FactionManager.AllFactionsListForReading.Last();
            made.Name = name;
            return made;
        }
        return (Named("Northern Pact", "OutlanderCivil"), Named("Southern League", "OutlanderCivil"), Named("Red Knives", "Pirate"));
    }

    private static IEnumerable OnlyParts()
    {
        Prepare();
        TestFactions();
        SpawnNear(ThingMaker.MakeThing(AnyMachine), OurPeople.First().Position, 8).SetFaction(Faction.OfPlayer);
        if (!Only.Contains(nameof(EveryBlock))) Find.TickManager.DebugSetTicksGame(NowTick + 20 * GenDate.TicksPerDay); // The game allows no quests or raids in the first days. EveryBlock skips them itself.
        IncidentWorker_Broken.CheckBreaks = false;
        yield return QuietPlan();
        foreach (string part in Only)
        {
            var method = AccessTools.Method(typeof(SelfTest), part);
            yield return method.Invoke(null, method.GetParameters().Select(each => each.DefaultValue).ToArray()) ?? 0;
        }
    }

    private static IEnumerable Script()
    {
        Prepare();
        CorrectWith("claude-haiku-5-5", "max");
        var people = OurPeople.ToList();
        var (one, two, three) = (people[0], people[1], people[2]);
        one.Name = new NameTriple("Ann", "<b>Ann</b> {0}", "Smith");

        Check(Master.Active && Find.Storyteller.storytellerComps.All(comp => comp is StorytellerComp_Silent or not (StorytellerComp_OnOffCycle or StorytellerComp_CategoryMTB)), "our storyteller runs, without the game's random timers");
        Check(Catalog.Events.Any(def => !Catalog.FromTheGame(def)), $"events of other mods are found: {Catalog.Events.Count(def => !Catalog.FromTheGame(def))} of {Catalog.Events.Count}, quests {Catalog.Quests.Count}");

        string sky = Rolls.PossibleWeather(Map).First(def => def != Map.weatherManager.curWeather && def.defName != "Clear").defName;
        SetField("curWeatherDuration", Map.weatherDecider, 10 * GenDate.TicksPerDay);

        SayRaw($$"""{"lookups":[{"kind":"colonist","query":"#{{two.thingIDNumber}}"},{"kind":"items","query":"herbal medicine"},{"kind":"events","query":"trader"},{"kind":"nonsense","query":"x"}],"events":[],"rolls":[],"notes":"","reason":""}""");
        SayPlan([PlanEvent("Bad", 2, EventStep("RaidEnmy"), GiveStep("gold", 4000), TakeStep("steel", 5)), PlanEvent("Fine", 1, LetterStep("Fine", "This part is fine."))]);
        string pay = Choice("Pay him", TakeStep("steel", 30), DelayStep(1), GiveStep("herbal medicine", 7), """{"do":"mood","who":"all","amount":4,"hours":24,"text":"helped a stranger"}""",
            ChanceStep(99, LetterStep("He was grateful", """He waves.\nThen he leaves.""", ""","tone":"good" """), LetterStep("He was grateful", "He nods.")));
        SayPlan([
            PlanEvent("Pods", 1, EventStep("resource pod crash", ""","title":"A <i>gift</i> {0}","text":"Someone up {there} likes you." """)),
            PlanEvent("Stranger", 2, LetterStep("A stranger asks", "He wants steel.", $$""","tone":"neutral","hours":10,"choices":[{{pay}},{{Choice("Pay with gold", TakeStep("gold", 4999))}},{{Choice("Send him away")}}]""")),
            PlanEvent("Broken mod event", 1, EventStep("UnwrittenTest_Throws"), LetterStep("After the crash", "The story goes on.")),
        ], ""","weather":[{"name":"SKY","hours":5},{"name":"clear","hours":9},{"name":"SKY","hours":7}],"chronicle_add":"They landed." """.Replace("SKY", sky));
        yield return PlanRound();

        var reports = FakeFiles("prompt").ConvertAll(File.ReadAllText);
        Check(reports.Count == 3 && Master.AiInCharge, $"lookup, plan and correction took 3 calls: {reports.Count} {Master.Problem}");
        Check(UsedModels().SequenceEqual(["claude-opus-5-5 high", "claude-opus-5-5 high", "claude-haiku-5-5 max"]), "planning and correcting each use their own model and reasoning level: " + Commas(UsedModels()));
        CorrectWith("", "");
        Check(Set.Correcting == Set.Planning, "without a choice, a correction is done like the planning");
        Check(reports[0].Contains("Ann (0)") && !reports[0].Contains("<b>"), "colonist names are cleaned in the report");
        Check(reports[0].Length < 30_000, $"the report is small: {reports[0].Length} characters");
        Check(reports[1].Contains("MedicineHerbal") && reports[1].Contains(two.LabelShort) && reports[1].Contains("unknown kind"), "lookups are answered from the game");
        Check(reports[2].Contains("RaidEnmy") && reports[2].Contains("gifts in this event are worth 40") && reports[2].Contains("only allowed inside a choice"), "mistakes are sent back with reasons");
        IncidentWorker_Broken.CheckBreaks = false;
        Check(!reports[0].Contains("UnwrittenTest_BadCheck") && reports[0].Contains("UnwrittenTest_Throws"), "an event that breaks while checked is left out");
        Check(PlanList.Count == 3 && Master.Sky.Count == 2, $"three events and two more weathers are planned: {PlanList.Count}, {Master.Sky.Count}");
        string Sky() => Map.weatherManager.curWeather.defName;
        Check(Sky() == sky, "the first weather starts with the plan: " + Sky());
        Set.leftToGame.Add("weather");
        bool started = Rolls.StartPlannedWeather(Map);
        Set.leftToGame.Remove("weather");
        var storm = GameConditionMaker.MakeCondition(DefDatabase<GameConditionDef>.AllDefs.First(def => def.conditionClass == typeof(GameCondition_ForceWeather)), 1000);
        ((GameCondition_ForceWeather)storm).weather = WeatherDefOf.Clear;
        Map.gameConditionManager.RegisterCondition(storm);
        started |= Rolls.StartPlannedWeather(Map);
        Map.gameConditionManager.ActiveConditions.Remove(storm);
        Check(!started && Sky() == sky && Master.Sky.Count == 2, "but not while weather is left to the game or something forces it");
        Map.weatherDecider.StartNextWeather();
        Check(Sky() == "Clear", "the AI's weather replaces the game's roll: " + Sky());
        var flood = ThingDef.Named("TorrentialRainFlood");
        var rain = DefDatabase<WeatherDef>.GetNamed("TorrentialRain");
        Map.weatherManager.TransitionTo(rain);
        Map.weatherManager.curWeatherAge = 5000;
        int floods = Map.listerThings.ThingsOfDef(flood).Count; // None on a map without open water.
        bool goesOn = Rolls.StartWeather(Map, rain, 5 * GenDate.TicksPerHour) && Map.listerThings.ThingsOfDef(flood).Count == floods;
        int lasts = (int)FieldOf("curWeatherDuration", Map.weatherDecider);
        Check(goesOn && Map.weatherManager.curWeatherAge == 5000 && Map.weatherManager.lastWeather != rain && lasts == 5000 + 5 * GenDate.TicksPerHour && Rolls.WeatherHoursLeft(Map) == 5, $"weather that is already there goes on for the planned time: {lasts}, floods {floods}");
        SetField("fireDanger", Map.fireWatcher, 100f);
        int later = Master.Sky.Count;
        Master.Sky.InsertRange(0, new[] { rain, WeatherDefOf.Clear }.Select(def => new SkyPlan { mapId = Map.uniqueID, weather = def.defName, ticks = 5 * GenDate.TicksPerHour }));
        bool wet = Rolls.StartPlannedWeather(Map), dry = Rolls.StartPlannedWeather(Map);
        SetField("fireDanger", Map.fireWatcher, 0f);
        Check(wet && !dry && Sky() == rain.defName && Master.Sky.Count == later + 1 && Master.Sky[0].weather == "Clear", $"during a large fire only planned rain replaces the game's roll, and the rest waits: {wet}, {dry}, {Sky()}, {Master.Sky.Count - later}");
        Master.Sky.RemoveAt(0);
        Rolls.StartWeather(Map, WeatherDefOf.Clear, 9 * GenDate.TicksPerHour);
        Check(Sky() == "Clear" && Map.listerThings.ThingsOfDef(flood).Count == 0, "and ends with everything that came with it");
        PlaceNear(ThingDefOf.Steel, 60, one.Position, Map);
        int steel = Stocked(Map, ThingDefOf.Steel);
        yield return Ticks(3 * GenDate.TicksPerHour);
        var gift = Letter("gift") as ChoiceLetter;
        Check(gift != null && gift.Label.Resolve() == "A gift (0)" && gift.Text.Resolve().StartsWith("Someone up (there) likes you."), "the event carries the AI's letter, cleaned: " + gift?.Label.Resolve());
        Check(Letter("After the crash") != null && !InPlans("Broken mod event"), "an event that throws is skipped, the rest goes on, and it never comes back");
        var question = Letter("A stranger asks") as ChoiceLetter_Story;
        var options = question?.Choices.ToList() ?? [];
        Check(options.Count == 4 && !options[0].disabled && options[1].disabled, $"the choice letter shows its options, and one is too expensive: {options.Count}");
        LetterList.OfType<ChoiceLetter_Story>().FirstOrDefault()?.OpenLetter();
        yield return ShotThenClose<Dialog_NodeTreeWithFactionInfo>("choice");

        WakeAll();
        Mood(three, 0.01f);
        Check(!RollBreak(three) && !three.InMentalState && CountHeld("mental_break") == 1, "a mental break is held for the AI");
        Check(!RollBreak(three) && CountHeld("mental_break") == 1, "rolling again does not add a second one");
        int firstGift = Find.UniqueIDsManager.GetNextThingID();
        var special = DefDatabase<ThingDef>.AllDefs.Where(def => Steps.IsItem(def) && (typeof(Book).IsAssignableFrom(def.thingClass) || def.HasComp<CompUniqueWeapon>())).ToList();
        foreach (var def in special) RunSteps("Special gifts", GiveStep(def.defName, 1));
        string Snapshot() => string.Join("|", PlanList.Select(item => $"{item.id},{item.tick},{item.title},{item.steps}")) + "#" + string.Join("|", Master.Held.Select(roll => $"{roll.id},{roll.what},{roll.step}"))
            + "#" + string.Join("|", Master.Sky.Select(entry => entry.weather)) + "#" + Master.Notes + string.Join("|", Plot.Lines(Master.Plot)) + "#" + Master.Log.Count + "#" + string.Join("|", Master.Chronicle.Concat(HistoryList).Select(line => line.text)) + "#" + Master.NextPlanTick + "#" + Master.lastSettlementTick + "#" + Master.worldStory + "#" + Master.worldStoryEnd
            + "#" + Master.Log.Count(line => line.told) + "#" + string.Join("|", Master.Chapters.Select(line => line.text.Replace("\r", "")));
        Master.lastSettlementTick = 123;
        (Master.worldStory, Master.worldStoryEnd) = (7, 456);
        Master.Plot = new Plot { goal = "Who owns Ytt", driver = "The clan", stages = ["A demand", "A theft", "A war"], now = 2, since = NowTick };
        ((List<LogLine>)Master.Chapters).Add(new LogLine { tick = NowTick, text = "The Landing\nThey fell.\n\nThey got up." });
        string before = Snapshot();
        for (int round = 0; round < 2; round++) // Twice, because a line break in a saved text changes again the second time.
        {
            GameDataSaveLoader.SaveGame("unwritten");
            yield return Load("unwritten");
        }
        Check(before == Snapshot(), "plans, held rolls, weather and memory survive saving and loading" + (before == Snapshot() ? "" : $"\n  {before}\n  {Snapshot()}"));
        (one, two, three) = (SameOne(one), SameOne(two), SameOne(three));
        question = Letter("A stranger asks") as ChoiceLetter_Story;
        options = question?.Choices.ToList() ?? [];
        Check(options.Count == 4, "the open question survives too");
        if (options.Count > 0) options[0].action();
        yield return Ticks(GenDate.TicksPerHour * 3 / 2);
        int steelLeft = Stocked(Map, ThingDefOf.Steel);
        string feeling = Commas(StoryMoods(one).Select(thought => $"{thought.LabelCap} {thought.MoodOffset()}"));
        Check(steelLeft == steel - 30 && Letter("He was grateful") != null && feeling == "Helped a stranger 4", $"the consequences inside the choice happen after loading: steel {steel} to {steelLeft}, mood {feeling}");

        var given = Map.listerThings.AllThings.Where(thing => thing.thingIDNumber > firstGift && special.Contains(thing.def)).ToList();
        var poor = given.Where(thing => (thing.TryGetQuality(out var quality) && quality != QualityCategory.Normal) || (thing is Book book && (book.Title.NullOrEmpty() || book.DescriptionDetailed.NullOrEmpty())));
        Check(special.Count > 0 && given.Select(thing => thing.def).Distinct().Count() == special.Count && !poor.Any(), $"books have a content and unique weapons are of normal quality, also after loading: {given.Count} of {special.Count}, wrong: {Commas(poor.Select(thing => thing.LabelCap))}");

        CloseEmpty((ChoiceLetter)LetterMaker.MakeLetter("Nothing to choose", "x", DefDatabase<LetterDef>.GetNamed("Unwritten_Choice")));

        WakeAll();
        Mood(three, 0.01f);
        RollEverything(one, two, three);
        yield return 0;
        var kinds = Master.Held.Select(roll => roll.kind).ToHashSet();
        Check(new[] { "mental_break", "inspiration", "party", "social_fight", "illness", "breakdown", "prison_break" }.All(kinds.Contains), "held kinds: " + Commas(kinds));
        var rolls = new JsonArray();
        foreach (var roll in Master.Held)
            rolls.Add(roll.kind switch
            {
                "mental_break" => new JsonObject { ["id"] = roll.id, ["action"] = "change", ["to"] = Steps.BreaksFor(three).Where(name => name != (string)JsonNode.Parse(roll.step)["name"]).OrderByDescending(name => name.Contains("Wander")).First() },
                "inspiration" => new JsonObject { ["id"] = roll.id, ["action"] = "release" },
                "breakdown" => new JsonObject { ["id"] = roll.id, ["action"] = "delay", ["hours"] = 3 },
                _ => new JsonObject { ["id"] = roll.id, ["action"] = "drop" },
            });
        string changed = (string)rolls.First(roll => (string)roll["action"] == "change")["to"];
        var decided = Answer();
        decided["rolls"] = rolls;
        Say(decided);
        WakeAll();
        yield return PlanRound();
        Check(LastReport.Contains("is about to have a mental break"), "held rolls are in the report");
        Mood(three, 0.01f);
        WakeAll();
        yield return Ticks(130);
        Check(Master.Held.Count == 0 && three.MentalStateDef == DefDatabase<MentalBreakDef>.GetNamed(changed).mentalState, $"the changed break happens: {changed}, now {three.MentalStateDef?.defName}");
        Check(two.Inspired, "the released inspiration happens");
        var machine = Map.listerBuildings.allBuildingsColonist.Select(building => building.GetComp<CompBreakdownable>()).First(comp => comp != null);
        Check(!machine.BrokenDown, "the delayed breakdown waits");
        yield return Ticks(3 * GenDate.TicksPerHour + 100);
        Check(machine.BrokenDown, "and then happens");

        BringToBreak(three);
        RollBreak(three);
        Check(CountHeld("mental_break") == 1, $"a new break is held again: {three.LabelShort} downed {three.Downed}, awake {three.Awake()}, state {three.MentalStateDef}, mood allows {Colony.MoodAllows(three)}, in charge {Master.AiInCharge}, plans {string.Join("; ", PlanList.Select(item => item.rollKey))}");
        var since = (Dictionary<int, int>)FieldOf("breakHeldSince", Master);
        since[three.thingIDNumber] -= GameMaster.MaxHoldTicks;
        foreach (var roll in Master.Held.Where(roll => roll.kind == "mental_break")) roll.since -= GameMaster.MaxHoldTicks;
        foreach (int _ in Ticks(251)) { Mood(three, 0.01f); yield return 0; }
        Check(CountHeld("mental_break") == 0 && !three.InMentalState, "after two days the held break is given back to the game");
        WakeAll();
        Mood(three, 0.01f);
        Check(RollBreak(three) && three.InMentalState && !since.ContainsKey(three.thingIDNumber), "and the game's own roll goes through");

        Recover(three);
        WakeAll();
        Sadden(three);
        RunSteps("Too much", PawnStep("mental_break", "#" + three.thingIDNumber, "Berserk"));
        Check(three.InMentalState && three.MentalStateDef.defName != "Berserk", $"a break that no longer fits becomes a similar one: {three.MentalStateDef?.defName}");

        var chronicle = (List<LogLine>)Master.Chronicle;
        var old = new LogLine { tick = NowTick, text = new string('x', 3100) };
        chronicle.Add(old);
        HistoryList.Add(old);
        var full = Answer("[]", ""","chronicle_rewrite":"In short, they landed.","chronicle_add":"Then it snowed." """);
        full["notes"] = new string('n', 3000);
        Say(full);
        yield return PlanRound();
        Check(!chronicle.Any(line => line.text.Contains("xxx")) && chronicle.TakeLast(2).Select(line => line.text).SequenceEqual(["In short, they landed.", "Then it snowed."]), "a shorter chronicle and the condensed days are both kept: " + string.Join(" / ", chronicle.Select(line => line.text)));

        Check(HistoryList.Contains(old) && HistoryList[^1].text == "Then it snowed." && HistoryList.All(line => line.text != "In short, they landed."), "the player's history keeps the long version: " + HistoryList.Count);
        HistoryList.Remove(old);

        string notes = Master.Notes;
        for (int i = 0; i < 3; i++) SayRaw("""{"lookups":[{"kind":"log","query":"x"}],"events":[],"rolls":[],"weather":[{"name":"clear","hours":5}],"notes":"","chronicle_add":"Asking.","reason":"I need more."}""");
        int asks = Asked;
        yield return PlanRound();
        Check(notes.Length == GameMaster.MaxNotes && LastReport.Contains(notes), "long notes are in the next report");
        Check(LastReport.Contains("The player's language is English."), "the report says which language to write in");
        Check(System.Text.RegularExpressions.Regex.IsMatch(LastReport, @"WEATHER \(now: \w+, for \d+ more hours\)"), "the report says how long the weather lasts, because the AI may have promised it to the player");
        Check(File.ReadAllText(Path.Combine(Fake, $"parts-{Asked:000}.txt")) == "3", "each answer to a question is a part of its own, so that the report is read from the cache");
        Check(Asked == asks + 3 && ProblemSays("kept asking") && Master.Notes == notes, "a third question is a failed try and keeps the notes: " + Master.Problem);
        SayRaw("{}");
        yield return PlanRound();
        Check(ProblemSays("empty") && Master.Notes == notes, "so is an empty answer: " + Master.Problem);
        SayRaw("""{"weather":[{"name":"nonsense"}]}""");
        Say(null, "crash");
        asks = Asked;
        yield return PlanRound();
        Check(Asked == asks + 2 && Master.Problem != null && Master.Notes == notes, "and one with nothing right in it, when the correction never comes: " + Master.Problem);
        SayRaw("""{"lookups":[],"events":[],"rolls":[],"notes":"","reason":"A quiet day."}""");
        yield return PlanRound();
        Check(Master.Problem == null && Master.AiInCharge, "a quiet day is a plan: " + Master.Problem);

        Say(null, "wrong");
        Say(null, "wrong");
        yield return PlanRound();
        Check(Master.AiInCharge && Master.Problem == null, "an answer full of wrong types does no harm: " + Master.Problem);
        foreach (string mode in (string[])["garbage", "crash", "limit", "hang"])
        {
            Say(null, mode);
            var clock = Stopwatch.StartNew();
            yield return PlanRound();
            Check(Master.Problem != null && clock.Elapsed.TotalSeconds < 12, $"{mode}: {Master.Problem}");
        }
        int next = Master.NextPlanTick;
        Master.PlanSoon();
        Check(Master.NextPlanTick == next && next > NowTick + 4 * GenDate.TicksPerHour, $"after failures a big moment doesn't bring the next try forward: {next - NowTick} ticks left");
        Check(Master.AiInCharge, "the last good plan still counts after a failure");
        SetField("coveredUntil", Master, 0);
        Check(!Master.AiInCharge, "when it runs out, the stand-in takes over");
        BringToBreak(three);
        Check(RollBreak(three), "and the game's own dice count again");
        int fired = 0;
        var standIn = new StandIn();
        standIn.Run(Master);
        var comps = (List<StorytellerComp>)FieldOf("comps", standIn);
        Check(comps.Any(comp => comp is StorytellerComp_OnOffCycle) && !comps.Any(comp => comp is StorytellerComp_DeepDrillInfestation or StorytellerComp_NoxiousHaze or StorytellerComp_SingleOnceFixed or StorytellerComp_ThreatsGenerator or StorytellerComp_Triggered
            || comp.props is StorytellerCompProperties_FactionInteraction { incident.Worker: IncidentWorker_RaidFriendly }), $"the stand-in has the normal parts, without doubles: {comps.Count}");
        var ours = Find.Storyteller.storytellerComps;
        Check(ours.Count(comp => comp is StorytellerComp_NoxiousHaze) == (ModsConfig.BiotechActive ? 1 : 0), "noxious haze comes from our storyteller");
        Find.Storyteller.storytellerComps = comps;
        int now = NowTick;
        for (int day = 0; day < 25 * 60; day++)
        {
            Find.TickManager.DebugSetTicksGame(now + day * 1000);
            foreach (var comp in comps) fired += Find.Storyteller.MakeIncidentsForInterval(comp, Find.Storyteller.AllIncidentTargets.ToList()).Count();
            if (day % 100 == 0) yield return 0;
        }
        Find.TickManager.DebugSetTicksGame(now);
        Find.Storyteller.storytellerComps = ours;
        Check(fired > 5, $"in 25 days the stand-in would bring {fired} events");

        int Raids()
        {
            int raids = 0;
            for (int hour = 0; hour < 15 * 60; hour++)
            {
                Find.TickManager.DebugSetTicksGame(now + hour * 1000);
                raids += ours.Sum(comp => Find.Storyteller.MakeIncidentsForInterval(comp, [Map]).Count(incident => incident.def == IncidentDefOf.RaidEnemy));
            }
            Find.TickManager.DebugSetTicksGame(now);
            return raids;
        }
        int calm = Raids();
        var reactor = Reactor(Map);
        reactor.TryGetComp<CompHibernatable>().State = HibernatableStateDefOf.Starting;
        int siege = Raids();
        reactor.Destroy();
        Check(calm == 0 && siege >= 8, $"in 15 days with the ship starting up there are {siege} raids, and {calm} without it");
        yield return Frames(20);
        ShowStory();
        yield return Shot("standin");
        string copied = ProblemReport.Write();
        Check(copied.Contains("Problem: " + Master.Problem) && copied.Contains("nothing came back") && copied.Contains("CAN HAPPEN NOW") && copied.Contains("- 0 hours ago: No new plan.") && NothingPrivate(copied), $"a problem report has the problem, the request and no user name: {copied.Length} characters");

        int asked = Asked;
        (Set.callLimit, Set.callPeriod) = (1, Period.Week);
        yield return PlanRound();
        Check(Asked == asked && ProblemSays("limit") && ProblemSays("week"), "at the limit, Claude is not started: " + Master.Problem);
        int lines = Master.Decisions.Count;
        yield return PlanRound();
        Check(Master.Decisions.Count == lines, "the limit is written down once, not every hour");
        (Set.callLimit, Set.callPeriod) = (1000, Period.Hour);
        var times = (List<long>)FieldOf("callTimes", Set);
        int hour = Set.CallsUsed;
        times.Add(DateTime.UtcNow.AddHours(-2).Ticks);
        times.Add(DateTime.UtcNow.AddDays(-2).Ticks);
        int Used(Period period) { Set.callPeriod = period; return Set.CallsUsed - hour; }
        Check((Used(Period.Week), Used(Period.Day), Used(Period.Hour)) == (2, 1, 0), "requests are counted per hour, day or week");
        Check(new[] { "sonnet", "claude-opus-5-6", "us.anthropic.x-v1:0", "opus[1m]" }.All(Settings.ModelName.IsMatch) && !new[] { "", "--tools", "a b" }.Any(Settings.ModelName.IsMatch), "a model name can't be an option");

        // No Say here: a cancelled talk may not take its answer, which would then reach the next check.
        var paid = new Planned { id = -6, title = "Paid for", tick = NowTick + GenDate.TicksPerDay, giveUpTick = NowTick + 2 * GenDate.TicksPerDay, steps = $"[{LetterStep("Paid for", "As agreed.")}]" };
        PlanList.Add(paid);
        StartTalk();
        var asking = (Task)FieldOf("waiting", Talk(Master));
        string State() => $"{FieldOf("failures", Master)} failures, {Master.Decisions.Count} decisions, {Master.Problem}";
        string state = State();
        Set.aiOn = false;
        yield return Frames(5);
        Check(!Master.Thinking && State() == state && PlanList.Contains(paid), $"switching the AI off stops a plan at once, also while paused, and keeps what was planned: {state} / {State()}");
        while (!asking.IsCompleted) yield return 0; // Until then the fake Claude could still take the next answer.
        paid.tick = NowTick;
        yield return Ticks(120);
        Check(Letter("Paid for") != null, "what was planned still happens while the AI is off");
        Set.aiOn = true;
        for (int i = 0; i < 600 && !Master.Thinking; i++) Find.TickManager.DoSingleTick();
        bool again = Master.Thinking;
        Set.aiOn = false;
        for (int i = 0; i < 6000 && Master.Thinking; i++) Find.TickManager.DoSingleTick(); // All in one frame, so the report is finished and not just dropped.
        Check(again && !Master.Thinking, "switched on again it plans soon, and a report finished after switching off is not sent");
        Set.aiOn = true;

        SayPlan([PlanEvent("Rain of gifts", 3, EventStep("ResourcePodCrash"))], ""","weather":[{"name":"Clear","hours":20}]""");
        yield return PlanRound();
        Check(Master.AiInCharge && Master.Problem == null, "one good answer puts the AI back in charge");
        var held = (List<HeldRoll>)Master.Held;
        held.Add(new HeldRoll { id = -5, kind = "party", key = "test", step = """{"do":"party"}""", what = "A test roll", since = NowTick });
        int due = Master.NextPlanTick;
        yield return Ticks(GenDate.TicksPerHour + 300);
        Check(Master.NextPlanTick < due && Master.NextPlanTick >= due - GenDate.TicksPerDay + 20_000, $"a roll that waits an hour brings the next plan forward: {due - Master.NextPlanTick} ticks");
        held.Clear();
        held.Add(new HeldRoll { id = -5, kind = "illness", key = "test", step = LetterStep("Nobody decided", "It happens anyway."), what = "A test roll", since = NowTick - GameMaster.MaxHoldTicks });
        yield return Ticks(400);
        Check(!held.Any(roll => roll.id == -5) && Letter("Nobody decided") != null, $"a roll that nobody decided for two days happens after all: letter {Letter("Nobody decided") != null}, held {Commas(held.Select(roll => roll.kind))}");
        held.Clear();
        yield return Shot("story");
        foreach (bool shown in new[] { false, true })
        {
            MainTabWindow_Story.page = MainTabWindow_Story.Page.Plans;
            MainTabWindow_Story.spoilers = shown;
            yield return Shot(shown ? "story-spoilers" : "story-coming");
        }
        MainTabWindow_Story.page = MainTabWindow_Story.Page.Chronicle;
        var shownLines = HistoryList;
        var realLines = shownLines.ToList();
        shownLines.Clear();
        int today = NowTick;
        shownLines.Add(new LogLine { tick = today - 9 * GenDate.TicksPerDay, text = "Three strangers crawled out of their pods and slept under a half-built roof. Rain put out their only fire." });
        shownLines.Add(new LogLine { tick = today - 5 * GenDate.TicksPerDay, text = "Greta #987654321 and Osei #987654322 got married", lasting = true });
        shownLines.Add(new LogLine { tick = today - 2 * GenDate.TicksPerDay, text = "Raiders came at dawn. The wall held, but the storehouse burned with most of the rice." });
        shownLines.Add(new LogLine { tick = today, text = "Osei #987654322 died", lasting = true });
        string history = MainTabWindow_Story.History(Master);
        SaveText("history.txt", history);
        Check(history.StartsWith(Faction.OfPlayer.Name) && !history.Contains('#') && history.IndexOf("Greta and Osei got married") is > 0 and var wedding && history.EndsWith("Osei died") && history.IndexOf("Three strangers") < wedding,
            "the copied history has the colony's name and is in order, without the AI's numbers: " + history);
        yield return Shot("story-history");
        shownLines.Clear();
        shownLines.AddRange(realLines);

        Set.askFirst = true;
        string hero = Colony.Tag(Colony.People()[0]);
        Master.Record("You cancelled \"Secret raid\"");
        Master.Record($"{hero} planted a tree", told: true);
        int chapters = Master.Chapters.Count, sent = Asked;
        Say(null, "crash");
        Master.WriteChapter();
        while (Master.WritesChapter) yield return 0;
        yield return Frames(20);
        Check(Asked == sent + 1 && Master.Chapters.Count == chapters && ChapterWriter.WhyNot(Master) == null, "a chapter that fails is not tried again by itself, and the player may");
        Check(ProblemReport.Write().Contains("REQUEST: Writing a chapter, at "), "the problem report has the failed chapter");
        SayRaw($$"""{"title":"The Tree","text":"{{hero}} dug a hole.\n\nBy evening there was a tree in it, no taller than a hand, and everybody had an opinion about where it should have gone."}""");
        Set.service = "claude-key";
        Login("api_key");
        Master.WriteChapter();
        Master.WriteChapter();
        while (Master.WritesChapter) yield return 0;
        string request = LastReport;
        Check(Set.UsageDetails?.Contains(": 12,000 tokens sent and 800 written") == true, "a chapter is in the cost: " + Set.Usage);
        Login(null);
        Set.service = "claude";
        ((Dictionary<string, Spent>)FieldOf("spent", Set)).Clear();
        Check(Asked == sent + 2 && Master.Chapters.Count == chapters + 1 && !Master.Chapters[^1].text.Contains('#'), $"a chapter takes one request, also with a double click: {Asked - sent - 1}, {Master.Chapters[^1].text}");
        Check(request.Contains($"{Text.ForPlayer(hero)} planted a tree") && request.Contains($"{Text.ForPlayer(hero)}: ") && request.Contains("They fell.") && !request.Contains("Secret raid") && !request.Contains("started by") && !request.Contains("Prevented: "),
            "it gets what the player saw, who is who and the last chapter, but none of the AI's secrets");
        Check(ChapterWriter.WhyNot(Master) != null, "without news there is no next one: " + ChapterWriter.WhyNot(Master));
        Set.askFirst = false;
        SaveText("chapter-request.txt", request);
        yield return Shot("story-chapters");
        ChapterWriter.Read(Master.Chapters[^1]);
        yield return ShotThenClose<Dialog_MessageBox>("story-chapter-open");
        yield return CheckedChapters();
        yield return CheckedLetters();
        MainTabWindow_Story.page = MainTabWindow_Story.Page.Decisions;
        CloseStory();

        Set.welcomed = false;
        Find.WindowStack.Add(new Dialog_MessageBox("The scenario's introduction"));
        yield return Frames(5);
        bool patient = !Find.WindowStack.IsOpen<Dialog_Welcome>();
        foreach (var window in Find.WindowStack.Windows.Where(window => window.forcePause).ToList()) Find.WindowStack.TryRemove(window, false);
        yield return Frames(40);
        var welcome = Find.WindowStack.WindowOfType<Dialog_Welcome>();
        Check(patient && welcome != null && welcome.height > 100 && welcome.height <= welcome.Room, $"the welcome comes after the introduction, and its text fits: {welcome?.height:0} of {welcome?.Room:0}");
        Check(!OurMod.Works && Dialog_Welcome.Status(Set).Contains("not tested yet"), "it says that the AI was found, and no more: " + Dialog_Welcome.Status(Set));
        yield return Shot("welcome", 0);
        var (service, model) = (Set.service, Set.model);
        foreach (var each in Service.All)
        {
            UseAi(each.Id, each.DefaultModel);
            yield return Frames(3);
            Check(welcome.height <= welcome.Room, $"what the welcome says about {each.Id} fits in its box: {welcome.height:0}");
        }
        UseAi(service, model);
        string real = Set.program;
        Set.program = @"C:\nowhere\claude.exe";
        var usual = Find.Storyteller.def;
        Find.Storyteller.def = StorytellerDefOf.Cassandra;
        bool picked = Set.serviceChosen;
        Set.serviceChosen = true;
        Check(Dialog_Welcome.Status(Set) == "Claude Code was not found on this computer.", "it says what is missing for the service the player chose: " + Dialog_Welcome.Status(Set));
        Set.serviceChosen = picked;
        yield return Shot("welcome-nothing", 5);
        Set.program = real;
        Find.Storyteller.def = usual;
        Login("none");
        yield return TestResult();
        Login(null);
        Check(OurMod.Failed && Dialog_Welcome.Status(Set).Contains("found a problem"), "after a test that failed it doesn't say that nothing was tested: " + Dialog_Welcome.Status(Set));
        ShowSettings();
        yield return TestResult();
        CloseSettings();
        yield return Frames(5);
        Check(OurMod.Works && Dialog_Welcome.Status(Set) == "Claude Code is signed in with your Claude plan.", "after the test the welcome shows what it found: " + Dialog_Welcome.Status(Set));
        yield return Shot("welcome-tested", 0);
        welcome?.Close(false);
        Check(OurMod.test == null, "and it is forgotten once the welcome is closed");
        yield return Frames(5);
        Check(!Find.WindowStack.IsOpen<Dialog_Welcome>() && SavedSettings().welcomed, "once closed, the welcome never comes again");

        ShowSettings();
        foreach (var page in Enum.GetValues<UnwrittenMod.Page>())
        {
            OurMod.page = page;
            yield return Frames(40);
            if (page == UnwrittenMod.Page.AI)
            {
                asked = Asked;
                while (!OurMod.plan.IsCompleted) yield return 0;
                yield return Frames(5);
                Check(OurMod.plan.Result?.Count == 3 && Asked == asked, "the settings know how much of the plan is used, without a request");
            }
            ScreenshotTaker.TakeNonSteamShot("settings-" + page.ToString().ToLowerInvariant());
            Check(OurMod.height is > 100 and <= 528, $"the {page} settings fit without scrolling: {OurMod.height:0}");
            yield return Frames(20);
            if (page != UnwrittenMod.Page.Advanced) continue;
            (Set.correctionModel, Set.correctionEffort, OurMod.typing) = ("--no", "xhigh", "Correct a plan");
            yield return ShotFits("settings-typing", "while a model name is typed they still fit, and what can't be one is not used", () => Set.Correcting.model == Set.Planning.model);
            (Set.correctionModel, Set.correctionEffort, OurMod.typing) = ("", "", null);
        }
        OurMod.page = UnwrittenMod.Page.AI;
        CloseSettings();

        string typed = Set.program;
        Set.program = Path.Combine(GenFilePaths.SaveDataFolderPath, "Unwritten-late.exe");
        File.Delete(Set.program);
        bool early = UnwrittenMod.ShownPath(Set) != null;
        ShowSettings();
        yield return ShotFits("settings-not-installed", "the settings fit when nothing is installed");
        CloseSettings();

        Settings With(Action<Settings> choose)
        {
            var player = new Settings();
            choose(player);
            player.Take(new Found(Service.LmStudioAddress, "qwen3:8b", "LM Studio"));
            return player;
        }
        Check(new Settings { program = FakeProgram } is { Untouched: true, Missing.English: "No AI is chosen yet." }, "a plan is not used before the player chooses it, also when its program is there");
        Check(With(_ => { }) is { service: "local", model: "qwen3:8b", address: Service.LmStudioAddress, Untouched: false, AskFirst: false }, "a new player starts with the local model that is on their computer");
        Check(Service.All.All(each => new Settings { service = each.Id }.AskFirst == each.OnPlan && new Settings { service = each.Id, askFirst = !each.OnPlan }.AskFirst != each.OnPlan && each.OnPlan == (each.Risk != null)), "a plan asks before it sends and says what the risk is, unless the player decides otherwise");
        (Set.serviceChosen, Set.askFirst) = (false, null);
        ShowSettings();
        yield return Shot("settings-new");
        OurMod.PickService(Set, Service.Get("claude"));
        yield return Shot("settings-risk");
        var risk = Find.WindowStack.WindowOfType<Dialog_MessageBox>();
        Check(Set.Untouched && risk != null, "choosing a plan first shows the risk");
        risk?.buttonAAction();
        risk?.Close(false);
        Set.Write();
        var fresh = SavedSettings();
        Check(Set is { Untouched: false, service: "claude" } && fresh is { Untouched: false, askFirst: null, AskFirst: true }, "and then it is chosen, also after a restart, and asks before it sends");
        Set.askFirst = false;
        (Set.service, Set.correctionModel) = ("gone", "gone-small");
        Set.keys["gone"] = "x";
        Set.Write();
        fresh = SavedSettings();
        Check(fresh is { Untouched: true, askFirst: false, correctionModel: "" } && !fresh.keys.ContainsKey("gone"), "a service the mod no longer has is never replaced by a plan, and the player's own choice about asking is kept");
        (Set.service, Set.correctionModel, Set.serviceChosen) = ("claude", "", false);
        Set.keys.Remove("gone");
        CloseSettings();
        int requests = Asked;
        Master.PlanNow(byPlayer: true);
        yield return Ticks(600);
        Check(Asked == requests && !Master.Thinking && Master.Problem.English.StartsWith(Settings.NoneChosen.English) && ChapterWriter.WhyNot(Master) == Settings.NoneChosen.English, "while no AI is chosen, nothing is sent: " + Master.Problem);
        Set.serviceChosen = true;
        Set.Write();
        Check(With(s => s.serviceChosen = true).service == "claude", "what the player chose stays");
        Check(With(s => (s.service, s.model, s.serviceChosen) = ("local", "", true)) is { model: "qwen3:8b", address: Service.LmStudioAddress } && With(s => (s.service, s.model, s.address) = ("local", "", "http://other:1/v1")).model == "",
            "for a local model the address and the only model are filled in, but never over an address the player typed");
        File.WriteAllText(Set.program, "");
        bool planning = Set.Missing == null;
        for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < 1.2;) yield return 0;
        Check(!early && planning && UnwrittenMod.ShownPath(Set) == Set.program, "planning finds a new program at once, the settings within a second");
        File.Delete(Set.program);
        Set.program = typed;
        Check(UnwrittenMod.ShownPath(Set) == typed, "and a typed location counts at once");

        asked = Asked;
        int used = Set.CallsUsed;
        Login("none");
        ShowSettings();
        yield return TestResult();
        yield return Shot("settings-signed-out");
        Check(OurMod.test?.Result?.English.Contains("not signed in") == true && OurMod.height <= 528, $"the connection test says that Claude Code is signed out, and the settings still fit: {OurMod.height:0}");
        string chosen = Set.model;
        Set.model = "haiku";
        yield return Frames(5);
        Check(OurMod.test == null, "its result is gone once something changes");
        Set.model = chosen;
        CloseSettings();
        yield return PlanRound();
        lines = Master.Decisions.Count;
        yield return PlanRound();
        int wait = Master.NextPlanTick - NowTick;
        Check(ProblemSays("not signed in") && Asked == asked && Set.CallsUsed == used && Master.Decisions.Count == lines && (int)FieldOf("failures", Master) == 1 && wait <= 4 * GenDate.TicksPerHour,
            $"signed out, no request is used, it is written down once, and the wait stays short: {wait} ticks, {Set.CallsUsed - used} requests, {Master.Problem}");
        Login(null);
        ShowSettings();
        yield return TestResult();
        Check(OurMod.test.Result == null && Set.CallsUsed == used, "signed in again, the test finds nothing wrong: " + OurMod.test.Result);
        yield return ShotThenClose<Dialog_ModSettings>("settings-signed-in");
        Check(Master.NextPlanTick <= NowTick, "closing the settings after a failure plans again at once");
        yield return QuietPlan();
        Check(Master.Problem == null && Asked == asked + 1, "and the AI is back: " + Master.Problem);
        int planned = Master.NextPlanTick;
        OurMod.WriteSettings();
        Check(Master.NextPlanTick == planned, "without a failure, closing the settings changes nothing");

        asked = Asked;
        Set.askFirst = true;
        SayLookup("log", "x");
        SayPlan([PlanEvent("Bad", 2, EventStep("RaidEnmy"))]);
        SayPlan([PlanEvent("One click", 5, LetterStep("x", "y"))]);
        int calls = Set.CallsUsed;
        Master.PlanNow();
        yield return Ticks(600);
        Check(Asked == asked && !Master.Thinking && Master.AwaitsClick && new Alert_Send().GetReport().active, "nothing is sent before the click, and an alert asks for it");
        bool Kept() => LetterList.Concat<IArchivable>(Find.Archive.ArchivablesListForReading).Any(letter => letter is ChoiceLetter_Send);
        Check(Master.SendLetter != null && !Master.Log.Any(line => line.text.Contains("AI request ready")), "one letter asks for it too, and the AI's history says nothing of it");
        yield return Frames(5);
        Check(!Kept(), "that letter is not among those of the colony, where other mods read what happened");
        Set.service = "openai";
        yield return Frames(5);
        bool renamed = Master.SendLetter is { } other && other.Text.Resolve().Contains("OpenAI");
        Set.service = "claude";
        yield return Frames(5);
        Check(renamed && Master.SendLetter is { } back && back.Text.Resolve().Contains("Claude plan"), "the letter always names the service that would get it");
        yield return StoryShot("story-send");
        Master.SendLetter.Choices.First().action();
        Check(Master.SendLetter == null && !Kept(), "sent from the letter, it is gone");
        yield return WaitForTalk();
        yield return WhileThinking(untilAsked: true);
        Check(Asked == asked + 3 && Set.CallsUsed == calls + 3 && !Master.Thinking && !Master.AwaitsClick && Master.Problem == null && InPlans("One click"), $"one click covers the whole plan, with what the AI looks up and corrects, and each request counts: {Asked - asked} requests, {Master.Problem}");
        Unplan("One click");
        Master.Click();
        Master.PlanNow();
        yield return Ticks(600);
        yield return Frames(20);
        Check(Asked == asked + 3 && Master.AwaitsClick && !Master.Thinking, "a click too many does not send the next one");
        bool second = Master.SendLetter != null;
        Master.SendLetter?.OpenLetter();
        yield return ShotThenClose<Dialog_NodeTreeWithFactionInfo>("send-letter");
        // The game draws too many letters as one.
        var letters = LetterList;
        var others = letters.ToList();
        letters.Clear();
        yield return Frames(10);
        float top = Find.LetterStack.LastTopY;
        if (Master.SendLetter is { } unanswered) Find.LetterStack.RemoveLetter(unanswered);
        yield return Frames(10);
        Check(Find.LetterStack.LastTopY - top == 42, $"it is drawn like any other letter until it is dismissed: {top} and {Find.LetterStack.LastTopY}");
        letters.AddRange(others);
        Check(second && Master.SendLetter == null && Master.AwaitsClick && new Alert_Send().GetReport().active, "the next plan gets a letter of its own, which doesn't come back once dismissed, but the alert stays");
        object until = FieldOf("coveredUntil", Master);
        SetField("coveredUntil", Master, 0);
        Check(!Master.AiInCharge, "without a click, the backup storyteller takes over once the last plan has run out");
        SetField("coveredUntil", Master, until);
        while (Master.JustClicked) yield return 0;
        Master.Click();
        Set.aiOn = false;
        yield return Frames(5);
        Set.aiOn = true;
        yield return Ticks(600);
        Check(Asked == asked + 3 && Master.AwaitsClick, "nor does one from before the AI was switched off");
        foreach (string change in new[] { "service", "model", "key", "model for corrections" })
        {
            void Other(bool on)
            {
                if (change == "service") Set.service = on ? "claude-key" : "claude";
                else if (change == "model") Set.model = on ? "opus" : "sonnet";
                else if (change == "key") Set.Key = on ? "sk-other" : "";
                else Set.correctionModel = on ? "haiku" : "";
            }
            SayLookup("log", "x");
            int had = Asked;
            Master.PlanNow(byPlayer: true);
            yield return WaitForTalk();
            bool sending = Master.Thinking && Master.AwaitsAnswer && !Master.AwaitsClick;
            Other(true);
            yield return WhileThinking(untilAsked: true);
            Other(false);
            Check(sending && !Master.Thinking && Asked == had + 1 && ProblemSays("settings for the AI"), $"with another {change}, nothing more is sent on the old click: {Asked - had}, {Master.Problem}");
            asked = Asked;
            Other(true);
            Master.PlanNow(byPlayer: true);
            Other(false);
            yield return Ticks(600);
            Check(Asked == asked && !Master.Thinking && Master.AwaitsClick, $"a click for one {change} sends nothing to another");
        }
        {
            Say(null, "hang");
            int had = Asked;
            Master.PlanNow(byPlayer: true);
            yield return WaitForTalk();
            while (Asked == had) yield return 0;
            Set.aiOn = false;
            yield return Frames(5);
            Set.aiOn = true;
            yield return Ticks(600);
            Check(Asked == had + 1 && !Master.Thinking && Master.AwaitsClick, $"switched off and on again during a plan, the AI needs a new click: {Asked - had}");
        }
        foreach (bool scanning in new[] { true, false })
        {
            Set.askFirst = false;
            if (!scanning) SayLookup("log", "x");
            int had = Asked;
            Master.PlanNow();
            if (scanning) for (int i = 0; i < 600 && !Master.Thinking; i++) yield return Ticks(1);
            else yield return WaitForTalk();
            bool underWay = Master.Thinking && Talk(Master) == null == scanning;
            Set.askFirst = true;
            if (scanning) yield return Ticks(900);
            yield return WhileThinking(untilAsked: true);
            Check(underWay && Master.AwaitsClick && !Master.AwaitsAnswer && Asked == had + (scanning ? 0 : 1), $"if the player wants to be asked only once a plan is {(scanning ? "in preparation" : "running")}, it waits for a click: {Asked - had}");
        }
        SetField("giveUpTick", Talk(Master), NowTick - 1);
        yield return Frames(5);
        Check(!Master.Thinking && ProblemSays("not sent in time"), "a waiting request is dropped after half a day: " + Master.Problem);
        Set.askFirst = false;
        yield return QuietPlan();
        Check(Master.Problem == null, "without the option the AI plans by itself again: " + Master.Problem);

        yield return BrokenReports();

        yield return EveryBlock();
        Feelings();
        LetterLinks();
        yield return WhatTheAiKnows();

        yield return RicherChoices();
        yield return WhoComes();
        yield return Truces();
        yield return EventFields();
        yield return WhoStays();
        yield return OddEvents();
        yield return EndingConditions();
        yield return LastingChanges();
        yield return ShortRemarks();
        three = SameOne(three);
        yield return Theft();
        yield return QuestsInTheReport();
        yield return StoryForRimTalk();

        yield return TwoColonies();
        yield return PlansAndMemory();
        yield return IfAndWait();
        three = SameOne(three); // All three load a save, which makes new pawns.

        yield return WebService();
        yield return OtherAis();
        yield return ReportWindow();
        yield return SettingsTest();
        yield return LocalPrograms();

        yield return FightRecords();
        three = SameOne(three) ?? OurPeople.First(pawn => pawn.DevelopmentalStage.Adult());
        three.health.RemoveAllHediffs(); // On a cold map they can be down by now.

        Find.Storyteller.def = StorytellerDefOf.Cassandra;
        BringToBreak(three);
        asked = Asked;
        Check(RollBreak(three), "with Cassandra the game's dice are untouched");
        yield return Ticks(600);
        Check(Asked == asked && !Master.Thinking, "and Claude is not started");
        Find.Storyteller.def = Catalog.Ours;

        yield return PrayersTest();
        yield return Attitudes();

        bool Rescue()
        {
            foreach (QueuedIncident queued in Find.Storyteller.incidentQueue) if (queued.FiringIncident.def.defName == "StrangerInBlackJoin") return true;
            return false;
        }
        var standing = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction.Where(pawn => pawn.RaceProps.Humanlike && !pawn.Downed).ToList();
        foreach (var pawn in standing.Skip(1)) pawn.health.AddHediff(HediffDefOf.Anesthetic);
        bool tooSoon = Rescue();
        standing[0].health.AddHediff(HediffDefOf.Anesthetic);
        Check(!tooSoon && Rescue(), $"the man in black is on his way once all {standing.Count} are down");
        yield return Ticks(240);
        Check(!Rescue() && OurPeople.Any(pawn => pawn.kindDef.defName == "StrangerInBlack" && !pawn.Downed), "and he arrives");

        yield return WhatToKnow();
        yield return RhythmAndBackup();
        yield return EveryLanguage();
    }

    private static bool NothingPrivate(string report) => !new[] { Environment.UserName, Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), "sk-test" }.Any(each => report.Contains(each, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable WebService()
    {
        const string Secret = "sk-test-0123456789wxyz";
        var times = (List<long>)FieldOf("callTimes", Set);
        int asked = Asked;
        UseAi("openai", "gpt-6.2-sol");
        yield return PlanRound();
        Check(Asked == asked && ProblemSays("no API key for OpenAI"), "without a key nothing is asked: " + Master.Problem);
        yield return StoryShot("story-no-key");
        ShowSettings();
        yield return ShotThenClose<Dialog_ModSettings>("settings-no-key");

        (Set.Key, Set.program) = (Secret, @"D:\npm\node.exe");
        CorrectWith("gpt-6-luna", "medium");
        Set.Write();
        var loaded = SavedSettings();
        Check(loaded.Service.Id == "openai" && loaded.Model == "gpt-6.2-sol" && loaded.Key == Secret && loaded.Missing == null && loaded.program == Set.program && loaded.CallsUsed == Set.CallsUsed && Set.CallsUsed > 0, "service, model, key, a typed path and the requests used are still there after a restart");
        Check(loaded.Correcting == Set.Correcting && Set.Correcting.model == "gpt-6-luna", $"so is the model for corrections: {loaded.Correcting}");
        CorrectWith("", "");

        ShowSettings();
        yield return Shot("settings-openai");
        Set.program = FakeProgram;
        foreach (string id in (string[])["antigravity", "claude-key"])
        {
            UseAi(id, Service.Get(id).DefaultModel);
            yield return ShotFits("settings-" + id, $"the settings of {id} fit without scrolling");
        }
        int port = FreePort();
        (Set.service, Set.model, Set.address) = ("local", "", $"http://localhost:{port}");
        Check(Set.Key == "" && Set.Missing.English.Contains("No local model"), "another service does not get that key, and a local one needs a model");
        Check(Set.Address == $"http://localhost:{port}/v1", "an address without /v1 is completed");
        yield return ShotFits("settings-local", "the settings fit while no local model is chosen");
        Set.model = "qwen3:8b";
        yield return ShotThenClose<Dialog_ModSettings>("settings-other");

        static void Reply(HttpListenerContext to, string text) => to.Response.Close(System.Text.Encoding.UTF8.GetBytes(text), false);
        const string Ok = """{"usage":{"prompt_tokens":10000,"completion_tokens":2000,"total_tokens":12000},"choices":[{"message":{"content":"{\"ok\":true}"}}]}""";
        using var server = new HttpListener();
        server.Prefixes.Add(Set.Address + "/");
        server.Start();
        int used = Set.CallsUsed;
        IEnumerable TestOnline()
        {
            OurMod.TestConnection(Set);
            var test = server.GetContextAsync();
            while (!test.IsCompleted) yield return 0;
            Reply(test.Result, Ok);
            while (!OurMod.test.IsCompleted) yield return 0;
        }
        yield return TestOnline();
        Check(OurMod.Works && Set.CallsUsed == used + 1, "the connection test of a web service sends one request, which counts: " + OurMod.test.Result);
        var body = Task.Run(async () =>
        {
            var context = await server.GetContextAsync();
            string sent = await new StreamReader(context.Request.InputStream).ReadToEndAsync();
            Reply(context, Completion(Answer($"[{PlanEvent("From the web", 5, LetterStep("Web", "Hello."))}]").ToJsonString()));
            return sent;
        });
        yield return PlanRound();
        Check(Asked == asked && Master.Problem == null && InPlans("From the web"), "a web service makes the plan, without Claude Code: " + Master.Problem);
        Check(body.IsCompletedSuccessfully && JsonNode.Parse(body.Result) is { } request && (string)request["model"] == "qwen3:8b" && ((string)request["messages"][1]["content"]).Contains("CAN HAPPEN NOW"), "it got the model name and the report");
        Check(Set.UsageDetails == null && Set.Usage.English.EndsWith("in the last hour."), "a local model has no cost: " + Set.Usage);

        var harmony = new Harmony("Sy101.Unwritten.Address");
        string local = Set.Address;
        harmony.Patch(AccessTools.PropertyGetter(typeof(Settings), nameof(Settings.Address)), postfix: new(OurServer));
        ourServer = local;
        UseAi("openai", "gpt-6.2-sol");
        Check(Set.UsageDetails == null, "before the first request there is no cost");
        yield return TestOnline();
        Check(Set.Usage.English.EndsWith(" 12,000 tokens so far, about $0.04 (estimate)."), "a connection test at OpenAI costs what its tokens do: " + Set.Usage);
        harmony.UnpatchAll(harmony.Id);

        Login("api_key");
        UseAi("claude-key", "sonnet");
        asked = Asked;
        SayLookup("events", "trader");
        SayPlan([PlanEvent("Bad", 2, EventStep("RaidEnmy"))]);
        yield return QuietPlan();
        Login(null);
        Check(Asked == asked + 3 && Set.Usage.English.EndsWith(" 38,400 tokens so far, about $0.10 (estimate).") && Set.UsageDetails.Contains(": 36,000 tokens sent and 2,400 written"), $"lookup, plan and correction all count: {Asked - asked} requests. {Set.Usage} {Set.UsageDetails}");
        Set.callLimit = new Settings().callLimit;
        times.RemoveRange(0, times.Count - 3);
        yield return StoryShot("story-cost");
        ShowSettings();
        yield return ShotFits("settings-cost", "with the cost, the settings still fit");
        Set.Answered(Set.Service, new AiReply(null, "x", Used: new Used(1_234_567, 80_000, null)));
        yield return Frames(40);
        ScreenshotTaker.TakeNonSteamShot("settings-cost-unknown");
        Check(Set.Usage.English.EndsWith(" 1,352,967 tokens so far, about $0.10 (estimate). The price of 1,314,567 of them is not known.") && OurMod.height <= 528, $"a model without a price adds only its tokens: {Set.Usage} {OurMod.height:0}");
        yield return Frames(20);
        CloseSettings();
        yield return StoryShot("story-cost-unknown");
        loaded = SavedSettings();
        Check(loaded.Usage.English == Set.Usage.English && loaded.UsageDetails == Set.UsageDetails, "the cost is still there after a restart: " + loaded.Usage);
        loaded.service = "openai";
        Check(loaded.Usage.English.EndsWith(" 12,000 tokens so far, about $0.04 (estimate)."), "and each service has its own: " + loaded.Usage);
        loaded.service = "claude";
        Check(loaded.UsageDetails == null, "but a plan has none");
        Set.callLimit = 1000;

        UseAi("local", "qwen3:8b");
        Set.Key = Secret;
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Log.Warning($"[Unwritten] A test: {home} {Secret}");
        Task.Run(async () => Reply(await server.GetContextAsync(), new JsonObject { ["note"] = $"No plan for {Secret} in {home}\\models. The end." }.ToJsonString()));
        yield return PlanRound();
        string report = ProblemReport.Write();
        SaveText("problem-report.txt", report);
        Check(report.Contains("(200) {\"note\":\"No plan for (key) in ") && report.Contains("models. The end.") && report.Contains("A test: ") && report.Contains("CAN HAPPEN NOW") && NothingPrivate(report), $"an answer that can't be read is in the problem report word for word, without the key and the user name: {report.Length} characters");
        UseAi("claude", "sonnet");
        yield return QuietPlan();
        report = ProblemReport.Write();
        Check(Master.Problem == null && report.Contains("(200) {\"note\"") && report.Contains("\"reason\": \"test\"") && report.Split("CAN HAPPEN NOW").Length == 3 && NothingPrivate(report), $"the next try doesn't push the failed one out: {report.Length} characters");
        var (early, late) = (ProblemReport.Sent("A plan", Set.Service, null, "x", "low", "THE PLAN"), ProblemReport.Sent("An event", Set.Service, null, "x", "low", "THE EVENT"));
        early.Reply = late.Reply = Task.FromResult(new AiReply(null, "No."));
        early.Problem = "Too late.";
        Set.keys["mistral"] = "Zq8abcdefghijklmnop0pLm";
        Log.Warning("[Unwritten] " + new string('x', 481) + Set.keys["mistral"] + new string('x', 1000));
        report = ProblemReport.Write();
        Set.keys.Remove("mistral");
        Check(report.Contains("THE PLAN") && report.Contains("THE EVENT") && report.Contains("Problem: Too late."), "a request that fails after a later one was sent is in the report too");
        Check(!report.Contains("Zq8") && report.Contains("characters left out"), "a key is taken out of a long line before that is cut");
        ProblemReport.Sent("A long one", Set.Service, null, "x", "low", "THE START" + new string('x', 200_000) + "THE END").Reply = Task.FromResult(new AiReply(null, "No."));
        report = ProblemReport.Write();
        Check(report.Length is > 55_000 and <= 60_100 && report.Contains("THE START") && report.Contains("THE END") && report.Contains("characters left out"), $"a long report is cut in the middle, so it fits into an issue on GitHub: {report.Length} characters");
        // Skipped if there is something else than text on it, which could not be put back.
        if (UnityEngine.GUIUtility.systemCopyBuffer is { Length: > 0 } before)
        {
            UnityEngine.GUIUtility.systemCopyBuffer = report;
            bool same = UnityEngine.GUIUtility.systemCopyBuffer.ReplaceLineEndings() == report.ReplaceLineEndings();
            UnityEngine.GUIUtility.systemCopyBuffer = before;
            Check(same, "a report of full length fits on the clipboard");
        }
    }

    private static string ourServer;
    private static void OurServer(ref string __result) => __result = ourServer;

    private static int tried, stoodIn;
    private static void Break() => throw new InvalidOperationException($"broken report {++tried}");
    private static bool StandInstead() { stoodIn++; return false; }

    private static IEnumerable BrokenReports()
    {
        var harmony = new Harmony("Sy101.Unwritten.Broken");
        harmony.Patch(AccessTools.Method(typeof(StandIn), nameof(StandIn.Run)), new(StandInstead));
        foreach (var part in (MethodBase[])[AccessTools.Constructor(typeof(Scan)), AccessTools.Method(typeof(Scan), nameof(Scan.Tick)), AccessTools.Method(typeof(Briefing), nameof(Briefing.Write))])
        {
            SetField("failures", Master, 0);
            SetField("problem", Master, null);
            SetField("coveredUntil", Master, 0);
            tried = 0;
            int asked = Asked;
            harmony.Patch(part, new(Break));
            Master.PlanNow();
            for (int i = 0; i < 6000 && tried == 0; i++) Find.TickManager.DoSingleTick();
            int next = Master.NextPlanTick - NowTick;
            stoodIn = 0;
            yield return Ticks(Storyteller.CheckInterval + 10);
            harmony.Unpatch(part, HarmonyPatchType.Prefix, harmony.Id);
            Check(tried == 1 && Asked == asked && next >= GenDate.TicksPerHour && ProblemSays("broken report 1"), $"when {part.DeclaringType.Name}{part.Name} breaks, the player is told and it is not tried again at once: {tried} times, next in {next} ticks. {Master.Problem}");
            Check(!Master.Thinking && !Master.AiInCharge && stoodIn > 0 && new Alert_StandIn().GetReport().active, $"and the stand-in runs, with an alert: {stoodIn}");
        }
        harmony.UnpatchAll(harmony.Id);
        yield return QuietPlan();
        Check(Master.Problem == null && Master.AiInCharge, "once the report works again, the AI is back: " + Master.Problem);
    }

    private static int Steel(Map map) => Stocked(map, ThingDefOf.Steel) + map.listerThings.ThingsInGroup(ThingRequestGroup.ActiveTransporter).OfType<IThingHolder>().Sum(pod => ThingOwnerUtility.GetAllThingsRecursively(pod).Where(thing => thing.def == ThingDefOf.Steel).Sum(thing => thing.stackCount));

    private static void SetTie(Faction faction, FactionRelationKind kind) => faction.RelationWith(Faction.OfPlayer).kind = Faction.OfPlayer.RelationWith(faction).kind = kind;

    internal static Map SecondColony() => GetOrGenerateMapUtility.GetOrGenerateMap(SettleUtility.AddNewHome(HomeTile(), Faction.OfPlayer).Tile, new IntVec3(100, 1, 100), null);

    private static void RemovePlace(Map map)
    {
        var place = map.Parent;
        Current.Game.DeinitAndRemoveMap(map, false);
        if (!place.Destroyed) place.Destroy();
    }

    private static PlanetTile HomeTile()
    {
        TileFinder.TryFindNewSiteTile(out var tile, Map.Tile, 7, 20, selectLandmarkChance: 0, validator: free => TileFinder.IsValidTileForNewSettlement(free));
        return tile;
    }

    private static IEnumerable TwoColonies()
    {
        PlanList.Clear();
        var runDue = AccessTools.Method(typeof(GameMaster), "RunDue");
        void Due(string title)
        {
            foreach (var item in PlanList.Where(item => item.title.English == title)) item.tick = NowTick;
            runDue.Invoke(Master, null);
        }
        var home = Map;
        var away = SecondColony();
        yield return 0;
        int homeId = home.uniqueID, awayId = away.uniqueID;

        var picky = IncidentDef.Named("UnwrittenTest_Picky");
        IncidentWorker_Picky.Needs = 0;
        IncidentWorker_Picky.Fired.Clear();
        picky.requireColonistsPresent = true;
        string visit = $"[{EventStep("UnwrittenTest_Picky", ""","target":"home","title":"Odd strangers","text":"They wave.","if_not":"They found nobody." """)}]";
        int Logged() => Master.Log.Count(line => line.text.StartsWith("[UnwrittenTest_Picky, "));
        int logged = Logged();
        void Come(int wait)
        {
            var scene = SceneUntil("Far guests", wait, away);
            scene.Item.mapId = awayId;
            Steps.RunList(Json.Array(visit), scene);
        }
        Come(60_000);
        Check(PlanList is [{ title.English: "Far guests" } waiting] && waiting.mapId == awayId && IncidentWorker_Picky.Fired.Count == 0 && Letter("Odd strangers") == null && Letter("Far guests") == null && Logged() == logged, "an event that needs people waits while nobody is there, and nothing is told");
        PlanList.Clear();
        Come(0);
        Check(PlanList.Count == 0 && IncidentWorker_Picky.Fired.Count == 0 && Letter("Odd strangers") == null && Letter("Far guests") is ChoiceLetter { Text: var sorry } && sorry.Resolve() == "They found nobody." && Logged() == logged, "in the end the player hears why it never came");
        bool saysYes = picky.Worker.TryExecute(StorytellerUtility.DefaultParmsNow(picky.category, away));
        Check(saysYes && IncidentWorker_Picky.Fired.Count == 0 && Logged() == logged, "one that the game or a mod starts there is not written down either");
        var scan = new Scan();
        while (!scan.Tick()) yield return 0;
        Check(scan.Events.Contains(("home", picky)) && !scan.Events.Contains(("map" + awayId, picky)), "and the AI is not told that it can happen there");
        Pawn Settler() => SpawnNear(PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer), away.Center, 10, away);
        var only = Settler();
        IncidentWorker_Picky.Then = () => only.Destroy();
        picky.Worker.TryExecute(StorytellerUtility.DefaultParmsNow(picky.category, away));
        IncidentWorker_Picky.Then = null;
        Check(only.Destroyed && IncidentWorker_Picky.Fired.Count == 1 && Logged() == logged + 1, "one that takes the last person away did happen");
        picky.requireColonistsPresent = false;

        string sky = Rolls.PossibleWeather(home)[0].defName;
        SayPlan([
            PlanEvent("Deal", 20, DealStep("A deal", TakeStep("Steel", 10), DelayStep(20), GiveStep("Steel", 7))),
            PlanEvent("Gift", 20, DelayStep(20), GiveStep("Steel", 3)),
        ], ""","weather":[{"name":"SKY","hours":5},{"name":"SKY","hours":5}]""".Replace("SKY", sky));
        StartTalk();
        int settlers = home.mapPawns.FreeColonistsSpawnedCount + 1;
        for (int i = 0; i < settlers; i++) Settler();
        while (Master.Thinking) yield return 0;
        Check(Colony.Home == away && Master.Problem == null && PlanList.Count == 2 && PlanList.All(item => item.mapId == homeId) && Master.Sky.Any(entry => entry.mapId == homeId) && Master.Sky.All(entry => entry.mapId != awayId), "a plan and its weather belong to the colony the report was about: " + Master.Problem);
        foreach (var thing in Colony.Stock(away, ThingDefOf.Steel).ToList()) thing.Destroy();
        PlaceNear(ThingDefOf.Steel, 60, home.mapPawns.FreeColonistsSpawned.First().Position, home);
        int had = Steel(home);
        Due("Deal");
        Due("Gift");

        string felt = FeelBeforeSaving(home);
        GameDataSaveLoader.SaveGame("unwritten-two");
        yield return Load("unwritten-two");
        (home, away) = (Find.Maps.Find(map => map.uniqueID == homeId), Find.Maps.Find(map => map.uniqueID == awayId));
        Check(felt.Contains("Hid the food -15 for 180000") && FeelingsIn(home) == felt, $"what people think of each other is saved: {felt} / {FeelingsIn(home)}");

        var deal = (ChoiceLetter_Story)Letter("A deal");
        Check(Colony.Home == away && deal.mapId == homeId && Steel(home) == had && Steel(away) == 0 && !deal.Choices.First().disabled, $"after loading, the letter still asks the first colony, which can pay: {deal.mapId}, steel {Steel(home)} and {Steel(away)}");
        deal.Choices.First().action();
        Check(Steel(home) == had - 10 && PlanList.Any(item => item.title.English == "A deal" && item.mapId == homeId && item.promised), $"it pays, and what it paid for is meant for it: steel {had} to {Steel(home)}");
        Due("A deal");
        Due("A deal");
        Due("Gift");
        Check(PlanList.Count == 0 && Steel(home) == had && Steel(away) == 0, $"and the delayed gifts land there: steel {Steel(home)} and {Steel(away)}, still planned {PlanList.Count}");

        string PickyAt(string target) => EventStep("UnwrittenTest_Picky", $",\"target\":\"{target}\"");
        IIncidentTarget Where(string target, Map map)
        {
            IncidentWorker_Picky.At = null;
            RunSteps("Where", PickyAt(target), map: map);
            return IncidentWorker_Picky.At;
        }
        Check(Where("home", home) == home && Where("home", away) == away && Where("map" + awayId, home) == away && Where("map" + homeId, away) == home, "events go to the colony the plan meant, whichever is the main one now");
        var errors = Mistakes(Json.Array($"[{PickyAt("map" + awayId)},{PickyAt("home")}]"), new Check(scan, home) { InChoice = true });
        Check(errors.Count == 0, "and are checked with the names from the report: " + string.Join("; ", errors));

        RunSteps("Last deal", DealStep("Last deal", TakeStep("Steel", 10), GiveStep("Steel", 4)), map: away);
        var last = (ChoiceLetter_Story)Letter("Last deal");
        Check(last.mapId == awayId && last.Choices.First().disabled, "a colony can't pay with what another one has");
        foreach (var pawn in away.mapPawns.FreeColonistsSpawned.ToList()) pawn.Destroy();
        bool empty = Colony.HomeOf(awayId) == away;
        away.Parent.SetFaction(Find.FactionManager.RandomEnemyFaction());
        bool left = Colony.HomeOf(awayId) == home;
        RemovePlace(away);
        Check(empty && left && Colony.HomeOf(awayId) == home && Colony.HomeOf(-1) == home, $"when a colony is gone, the main one takes its place, but not while it is only empty: {empty}, {left}");
        last.Choices.First().action();
        Due("Last deal");
        Check(Steel(home) == had - 6 && PlanList.Count == 0, $"and pays and gets what was meant for it: steel {had} to {Steel(home)}");
        Check(Map == home, "the test goes on at home");
    }

    private sealed class QuestNode_OnlyNormal : QuestNode
    {
        public QuestNode inner;
        public float points;
        protected override void RunInt() => inner.Run();
        protected override bool TestRunInt(Slate slate) => Math.Abs(slate.Get<float>("points") - points) < 1 && inner.TestRun(slate);
    }

    private static IEnumerable EveryBlock()
    {
        foreach (var condition in Map.gameConditionManager.ActiveConditions.ToList()) condition.End();
        // The game allows no quests or raids in the first days.
        Find.TickManager.DebugSetTicksGame(NowTick + 20 * GenDate.TicksPerDay);
        Pawn New(PawnKindDef kind, Faction faction) => SpawnNear(PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, forceGenerateNewPawn: true, fixedBiologicalAge: 30, canGeneratePawnRelations: false, mustBeCapableOfViolence: true)), OurPeople.First().Position, 8);
        Pawn NewColonist() => New(PawnKindDefOf.Colonist, Faction.OfPlayer);
        void Call(Pawn pawn, string name, string family = "Smith") => pawn.Name = new NameTriple(name, name, family);
        Pawn[] fresh = [NewColonist(), NewColonist(), NewColonist()];
        var slave = New(PawnKindDefOf.Pirate, Find.FactionManager.RandomEnemyFaction());
        slave.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Slave);
        // Other tests put things on these two spots, over whatever stands there.
        CellFinder.TryFindRandomCellNear(fresh[0].Position, Map, 40, cell => !cell.InHorDistOf(Map.Center, 12) && !cell.InHorDistOf(new IntVec3(10, 0, 10), 12) && CellRect.CenteredOn(cell, 3).Cells.All(near => near.InBounds(Map) && near.Standable(Map) && !near.Fogged(Map) && near.GetFirstPawn(Map) == null), out var middle);
        foreach (var cell in CellRect.CenteredOn(middle, 2).EdgeCells)
        {
            var part = ThingMaker.MakeThing(cell == middle + new IntVec3(0, 0, 2) ? ThingDefOf.Door : ThingDefOf.Wall, ThingDefOf.Steel);
            part.SetFaction(Faction.OfPlayer);
            GenSpawn.Spawn(part, cell, Map);
        }
        var prisoner = PawnGenerator.GeneratePawn(PawnKindDefOf.Pirate, Find.FactionManager.RandomEnemyFaction());
        GenSpawn.Spawn(prisoner, middle, Map);
        prisoner.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
        foreach (var building in Map.listerBuildings.allBuildingsColonist) building.GetComp<CompBreakdownable>()?.Notify_Repaired();
        var scan = new Scan();
        while (!scan.Tick()) yield return 0;
        string Id(int i) => "#" + fresh[i].thingIDNumber;
        var friend = Find.FactionManager.AllFactionsVisible.First(faction => !faction.IsPlayer && faction.HasName && faction.CanEverGiveGoodwillRewards && !faction.HostileTo(Faction.OfPlayer));
        int goodwill = friend.PlayerGoodwill, quests = Find.QuestManager.QuestsListForReading.Count;
        var sky = Rolls.PossibleWeather(Map).First(def => def != Map.weatherManager.curWeather);
        bool Has(int i, string illness) => fresh[i].health.hediffSet.hediffs.Any(hediff => hediff.def.defName == illness);
        Sadden(fresh[2]);
        string gloom = Steps.BreaksFor(fresh[2]).OrderByDescending(name => name.StartsWith("Wander")).First();

        var (peopleBefore, daysBefore) = (Set.peopleListed, Set.recentDays);
        var everyone = Colony.People();
        string PeoplePart(int most)
        {
            Set.peopleListed = most;
            return ReportOf(scan).Split("\n--- PEOPLE")[1].Split("\n--- ")[0];
        }
        int Listed(string part) => everyone.Count(pawn => part.Contains($"#{pawn.thingIDNumber}:"));
        string some = PeoplePart(2), full100 = PeoplePart(100);
        Check(Listed(some) == 2 && some.Contains($"(and {everyone.Count - 2} more") && Listed(full100) == everyone.Count && !full100.Contains("(and "), $"the report lists as many people as the player wants, and counts the rest: {Listed(some)} and {Listed(full100)} of {everyone.Count}");
        (Set.peopleListed, Set.recentDays, Set.settlementsListed) = (9999, 12, 9999);
        Set.Write();
        var saved = SavedSettings();
        Check((saved.peopleListed, saved.recentDays, saved.settlementsListed) == (100, 12, 40), $"these settings are saved, and a number that is too high is lowered: {saved.peopleListed}, {saved.recentDays}, {saved.settlementsListed}");
        Set.settlementsListed = 10;
        Set.recentDays = 3;
        var log = (List<LogLine>)Master.Log;
        int covered = Master.CondensedUntil;
        var news = Enumerable.Range(1, 60).Select(i => new LogLine { tick = covered + i, text = $"Old news {i}. {new string('x', 80)}", told = true }).ToList();
        var secret = new LogLine { tick = covered + 1, text = "A secret of the AI" };
        log.InsertRange(0, news);
        log.Insert(0, secret);
        string crowded = Briefing.Write(Master, scan, Map, out int until);
        log.RemoveRange(0, news.Count + 1);
        Check(!crowded.Contains(secret.text), "what the player didn't see is not condensed for the history they read");
        Check(until > covered + 1 && until <= covered + 60 && news.All(line => crowded.Contains(line.text) == line.tick < until), $"old lines that don't fit wait for the next plan: {until - covered - 1} of {news.Count} shown");
        var many = Enumerable.Range(1, 60).Select(i => new HediffDef { defName = "UnwrittenTest_Illness" + i }).ToList();
        foreach (var illness in many) Catalog.Illnesses.Add(illness, []);
        string sick = ReportOf(scan).Split("\n--- ILLNESSES")[1];
        foreach (var illness in many) Catalog.Illnesses.Remove(illness);
        Check(sick.Contains("Flu") && sick.Contains("UnwrittenTest_Illness60"), "the illnesses of many mods fit in the report");
        (Set.peopleListed, Set.recentDays) = (peopleBefore, daysBefore);
        Set.Write();

        string Problems(string steps, params int[] others)
        {
            var check = new Check(scan, Map) { Rares = [.. others.Select(hours => (Rare.BigThreat, NowTick + Steps.Hours(hours)))] };
            return string.Join("; ", Mistakes(JsonNode.Parse($"[{steps}]").AsArray(), check));
        }
        const string Raid = """{"do":"event","name":"RaidEnemy"}""";
        Check(Problems($"{Raid},{DelayStep(5)},{Raid}").Contains("too close"), "a second big threat after a short delay is refused");
        Check(Problems($"{Raid},{DelayStep(100)},{Raid}") == "", "after a long one it is fine: " + Problems($"{Raid},{DelayStep(100)},{Raid}"));
        Check(Problems(ChanceStep(50, Raid, $"{DelayStep(2)},{Raid}")) == "", "either one or the other is one threat");
        Check(Problems($$"""{"do":"chance","percent":50,"steps":[{{Raid}}]},{{DelayStep(2)}},{{Raid}}""").Contains("too close"), "but the steps after them count it");
        string Maybe(string steps, string otherwise = "") => ChanceStep(50, steps, otherwise);
        const string Wait = """{"do":"delay","hours":100}""", NoOtherwise = """{"do":"chance","percent":50,"steps":[{"do":"delay","hours":100}]}""";
        Check(new[] { Maybe(Wait), Maybe(Wait, Maybe(Wait)), NoOtherwise }.All(chance => Problems($"{Raid},{chance},{Raid}").Contains("too close")), "a delay that may not happen doesn't keep big threats apart");
        Check(Problems($"{Raid},{Maybe(Wait, Wait)},{Raid}") == "" && Problems($"{Maybe(Wait)},{Raid},{Wait},{Raid}") == "", "one that happens either way does");
        Check(Problems($"{Maybe(Wait + "," + Raid)},{Maybe(Wait)},{Raid}").Contains("too close"), "two chances in a row can bring two big threats together");
        Check(Problems($"{NoOtherwise},{Raid}", 5).Contains("too close") && Problems($"{NoOtherwise},{Raid}", 105).Contains("too close") && Problems($"{NoOtherwise},{Raid}", 200) == "", "after a chance, other big threats count for the earliest and the latest time");
        int from = 0, to = 0;
        Check(Steps.RareTicks(Json.Array($"[{NoOtherwise},{Raid}]"), ref from, ref to).SequenceEqual([.. Enumerable.Range(0, 5).Select(day => (Rare.BigThreat, day * GenDate.TicksPerDay)), (Rare.BigThreat, Steps.Hours(100))]), "and a planned one is kept in mind for every day in between");
        int tooEarly = GameMaster.FirstBigThreatTick - GenDate.TicksPerHour;
        var young = Mistakes(Json.Array($"[{NoOtherwise},{Raid}]"), new Check(scan, Map) { Tick = tooEarly, Latest = tooEarly });
        Check(string.Join("; ", young).Contains("the first one may come"), "a delay that may not happen doesn't get past the first days");
        string Deal(string first, string last) => Problems(AskStep("Deal", "Pay?", Choice("Yes", first), Choice("No", last)));
        string pay = TakeStep("steel", 5);
        Check(Deal(pay, "") == "" && Deal("", pay).Contains("last choice must be free"), "the last choice must be free");
        Check(Deal($$"""{"do":"chance","percent":50,"steps":[{{pay}}]}""", "").Contains("see the price"), "no hidden price inside chance");
        int most = (int)(Steps.GiftLimit(Map) * 0.8f / ThingDefOf.Silver.BaseMarketValue);
        string gift = GiveStep("silver", most);
        Check(Deal(gift, gift) == "" && Deal(gift + "," + gift, "").Contains("gifts in this event"), "gifts in different choices don't add up, in the same one they do");
        string later = Catalog.Events.First(def => def.TargetAllowed(Map) && !scan.Has(def) && !Catalog.IsBigThreat(def)).defName;
        string Later(string before) => Problems(before + EventStep(later));
        Check(Later("").Contains("can happen now") && Later(DelayStep(30) + ",") == "" && Deal(EventStep(later), "") == "", $"{later} is not possible now, but may be planned for later or in a choice: {Later("")} / {Later(DelayStep(30) + ",")}");
        var mixedUp = Json.Array("""[{"do":"quest","name":"WandererJoin"}]""");
        Check(Mistakes(mixedUp, new Check(null, Map) { InChoice = true }).Count == 0 && mixedUp[0].AsObject().Str("do") == "event", "an event given as a quest is still that event: " + mixedUp.ToJsonString());
        var inspirations = Regex.Matches(Protocol.Rules, @"\b(?:Inspired|Frenzy)_\w+").Select(name => name.Value).ToList();
        Check(DefDatabase<InspirationDef>.AllDefs.Where(Catalog.FromTheGame).Select(def => def.defName).ToHashSet().SetEquals(inspirations), "the rules name every inspiration of the game: " + Commas(inspirations));
        Check(Later(NoOtherwise + ",").Contains("can happen now"), "if it may come at once, it has to be possible now");
        string service = Set.service;
        Set.service = "local";
        Check(Deal("", "").Contains("give the colony nothing") && Deal(pay, "").Contains("give the colony nothing") && Deal(pay + "," + gift, "") == "", "a local model has to give the player a real choice");
        Set.service = service;
        string medicine = GiveStep("MedicineHerbal", 5);
        int enough = 8 * Colony.People().Count - Colony.Medicine(Map);
        string poor = Problems(medicine);
        var pile = PlaceNear(ThingDefOf.MedicineHerbal, Math.Max(1, enough), Map.Center, Map);
        Check(poor == "" && Problems(medicine).Contains("needs no more") && Deal(pay + "," + medicine, "") == "" && Deal(Raid + "," + medicine, "") == "" && Deal(medicine, "").Contains("needs no more") && Problems($"{DelayStep(30)},{medicine}") == "", $"no free medicine when there is plenty: {poor} / {Problems(medicine)}");
        string reminder = Briefing.Reminder(Master, Map);
        Check(reminder.Contains(Colony.Tag(Ours[0])) && reminder.Contains("medicine (more than enough)") && !LastReport.Contains("THE FACTS AGAIN"), "a local model gets the most important facts again at the end, the others don't: " + reminder);
        pile.Destroy();
        const string Pirates = """{"do":"event","name":"RaidEnemy","faction":"Pirates"}""", Tribe = """{"do":"event","name":"RaidEnemy","faction":"Tribe"}""";
        int Again(string steps, string before = Raid) => Steps.Repeats(Json.Array(steps), 0, [(JsonNode.Parse(before).AsObject(), Steps.Hours(10))]).Count;
        Check((Again($"[{Raid},{gift}]"), Again($"[{Wait},{Raid}]"), Again($"[{gift}]"), Again($"[{Pirates}]"), Again($"[{Pirates}]", Tribe), Again($"[{Raid.Replace("event", "quest")}]")) == (1, 0, 0, 1, 0, 1), "an event that is already planned for that day is noticed, but not one of another faction");
        bool Tells(string steps) => Steps.OnlyTells(Json.List(new JsonObject { ["steps"] = Json.Array(steps) }, "steps"));
        Check(Tells($"[{LetterStep("A", "B")},{Wait}]") && !Tells($"[{gift}]") && !Tells($"[{AskStep("A", "B", Choice("C"))}]"), "a letter that only announces a repeated event goes with it, a gift or a question stays");
        var due = new Planned { id = -7, title = "Raid", tick = NowTick + Steps.Hours(10), steps = $"[{Raid}]" };
        PlanList.Add(due);
        var aiBefore = (Set.service, Set.model, Set.address);
        List<string> sent = [];
        using (UseLocal(sent, () => JsonNode.Parse($$"""{"events":[{{PlanEvent("Twice", 5, Raid, gift)}}]}""").AsObject()))
        {
            var stubborn = new Conversation(Master, scan, Map);
            while (!stubborn.Poll()) yield return 0;
            var kept = stubborn.Result?.Events.SingleOrDefault();
            Check(sent.Count == 2 && sent[1].Contains("already planned for that time") && kept?.Steps.Count == 1 && Json.Str(kept.Steps[0].AsObject(), "do") == "items", $"a repeated event is sent back, and if it comes again only the rest of the plan happens: {kept?.Title}, {kept?.Steps.ToJsonString()} {stubborn.Problem}");
        }
        Set.keys.Remove("local");
        (Set.service, Set.model, Set.address) = aiBefore;
        PlanList.Remove(due);

        var weak = JsonNode.Parse("""{"strength":0.5}""").AsObject();
        Check((Steps.Points(500, weak, 400), Steps.Points(500, weak), Steps.Points(300, weak, 400)) == (400, 250, 300), "a weak event still gets the least it needs, but never more than normal");

        var picky = IncidentDef.Named("UnwrittenTest_Picky");
        float scale = Find.Storyteller.difficulty.threatScale;
        Find.Storyteller.difficulty.threatScale = 5;
        float usual = StorytellerUtility.DefaultThreatPointsNow(Map);
        var (low, full) = (Steps.Points(usual, weak), Steps.Points(usual, new JsonObject()));
        void RunPicky(string steps) => Steps.RunList(Json.Array(steps), SceneUntil("Picky", 60_000));
        string Picky()
        {
            string steps = PlanTitled("Picky")?.steps ?? "[]";
            Unplan("Picky");
            return steps;
        }
        const string Weakly = """[{"do":"event","name":"UnwrittenTest_Picky","target":"home","strength":0.5}]""";
        IncidentWorker_Picky.Needs = (low + full) / 2;
        IncidentWorker_Picky.Dice.Clear();
        RunPicky(Weakly);
        Check(low < full && IncidentWorker_Picky.Fired.SequenceEqual([full]), $"an event that is only too weak happens at normal strength: {low:0} to {full:0}, fired with {Commas(IncidentWorker_Picky.Fired)}");
        Check(IncidentWorker_Picky.Dice.Count == 2 && IncidentWorker_Picky.Dice.Distinct().Count() == 1, "weak and normal are compared with the same dice: " + Commas(IncidentWorker_Picky.Dice));
        picky.minRefireDays = 1;
        RunPicky(Weakly);
        string waiting = Picky();
        (picky.minRefireDays, IncidentWorker_Picky.Needs) = (0, 0);
        RunPicky(waiting);
        Check(IncidentWorker_Picky.Fired.SequenceEqual([full, low]), $"a weak event that has to wait for another reason stays weak: {waiting}, fired with {Commas(IncidentWorker_Picky.Fired)}");
        Find.Storyteller.difficulty.threatScale = scale;

        var category = picky.category;
        picky.category = IncidentCategoryDefOf.ThreatBig;
        IncidentWorker_Picky.Fired.Clear();
        var reactor = Reactor(Map);
        reactor.TryGetComp<CompHibernatable>().Startup();
        RunPicky("""[{"do":"event","name":"UnwrittenTest_Picky","target":"home"}]""");
        int during = IncidentWorker_Picky.Fired.Count;
        string held = Picky();
        int wait = Master.AllowedTick(Map, Rare.BigThreat) - NowTick;
        var taken = Master.RareTicks(Map, []).Where(rare => rare.what == Rare.BigThreat).Select(rare => rare.tick - NowTick).ToList();
        bool gapless = Enumerable.Range(0, 14 * 24).All(hour => taken.Any(tick => Math.Abs(tick - Steps.Hours(hour)) < GameMaster.Gap(Rare.BigThreat)));
        reactor.Destroy();
        RunPicky(held);
        Check(during == 0 && gapless && wait >= 14 * GenDate.TicksPerDay + GameMaster.Gap(Rare.BigThreat) && IncidentWorker_Picky.Fired.Count == 1, $"no big threat is added while the ship starts up: {during}, the next one is {wait} ticks away. Afterwards it comes: {IncidentWorker_Picky.Fired.Count}");
        picky.category = category;

        string Offer(string price, string more = "") => AskStep("Offer", "Pay?", $$"""{"label":"Yes","steps":[{{price}}{{EventStep("UnwrittenTest_Picky")}}]{{more}}}""", Choice("No"));
        JsonArray Checked(string step)
        {
            var offer = JsonNode.Parse(step).AsObject();
            Mistakes([offer], new Check(scan, Map));
            return (JsonArray)offer.List("choices").First()["steps"];
        }
        string Excuse(JsonArray steps) => Json.Str((JsonObject)steps[^1], "if_not");
        var promised = Checked(Offer(pay + ",", ""","if_not":"The <b>bridge</b> was out, Rose says." """));
        Check(Excuse(promised) == "The bridge was out, Rose says." && Excuse(Checked(Offer(pay + ","))) != "" && Excuse(Checked(Offer(""))) == "", "what the player pays for always has a reason ready, in case it can't come");
        var inner = Checked(AskStep("Offer", "Pay?", $$"""{"label":"Yes","if_not":"Lost.","steps":[{{pay}},{{Offer("")}}]}""", Choice("No")));
        Check(!inner.ToJsonString().Contains("\"if_not\":\"Lost.\""), "a question inside a choice does not borrow the reason of the outer one");
        IncidentWorker_Picky.Needs = float.MaxValue;
        RunSteps("Caravan", promised[^1].ToJsonString());
        Check(Letter("Caravan") is ChoiceLetter { Text: var reason } && reason.Resolve() == "The bridge was out, Rose says." && !InPlans("Caravan"), "and the player reads it when the right moment never came");
        RunSteps("Patient", promised[^1].ToJsonString(), 60_000);
        Check(Letter("Patient") == null && Unplan("Patient") == 1, "but not while it can still come");
        const string Breaks = """{"do":"event","name":"UnwrittenTest_Throws","target":"home","if_not":"They turned back."}""", Comes = """{"do":"event","name":"UnwrittenTest_Picky","target":"home","if_not":"They turned back."}""";
        RunSteps("Broken deal", Breaks);
        Check(Letter("Broken deal") != null, "nor is it silent when the event breaks");
        int Told(string title) => LetterList.Count(letter => letter.Label.Resolve() == title);
        IncidentWorker_Picky.Needs = 0;
        RunSteps("Half a deal", $"{Comes},{ChanceStep(99, Breaks, Breaks)}");
        RunSteps("No deal", $"{Breaks},{Breaks}");
        Check((Told("Half a deal"), Told("No deal")) == (0, 1), $"no excuse once something came of the choice, and never the same one twice: {Told("Half a deal")}, {Told("No deal")}");
        IncidentWorker_Picky.Needs = float.MaxValue;
        string bye = LetterStep("Goodbye", "They wave.");
        int steelBefore = Steel(Map);
        RunSteps("Late but fine", $"{Comes},{GiveStep("Steel", 5)}");
        Check(Steel(Map) == steelBefore + 5 && Told("Late but fine") == 1, $"a step that waited in vain doesn't cancel the gift after it, and the player hears what is missing: steel {steelBefore} to {Steel(Map)}, told {Told("Late but fine")}");
        RunSteps("Only words", Comes + $$""",{{bye}},{"do":"goodwill","name":"{{friend.Name}}","amount":1}""");
        Check(Letter("Goodbye") != null && Told("Only words") == 1, $"nor a letter after it, and some goodwill doesn't replace what was promised: told {Told("Only words")}");
        RunSteps("Bad luck", $"{Comes},{ChanceStep(0, Breaks, bye)}");
        RunSteps("Lucky", $"{Comes},{ChanceStep(99, Breaks, Breaks)}");
        Check((Told("Bad luck"), Told("Lucky")) == (1, 1), $"the excuse is told once, also after a chance: {Told("Bad luck")}, {Told("Lucky")}");
        RunSteps("Two waits", $"{Comes},{Comes}");
        var patient = PlanTitled("Two waits");
        Check(patient != null && Json.Array(patient.steps).Count == 1 && patient.giveUpTick > NowTick + GenDate.TicksPerHour && Told("Two waits") == 0, "the step after it gets its own time to wait: " + patient?.steps);
        Unplan("Two waits");
        (IncidentWorker_Picky.Needs, IncidentWorker_Picky.Then) = (0, () => IncidentWorker_Picky.Needs = float.MaxValue);
        RunSteps("One wait", $"{Comes},{Comes}");
        IncidentWorker_Picky.Then = null;
        Check(Unplan("One wait") == 1, "also when the step before it worked at the last moment");
        string Goodwill(int amount) => $$"""{"do":"goodwill","name":"{{friend.Name}}","amount":{{amount}},"if_not":"They shrugged."}""";
        RunSteps("Kind words", $"{Goodwill(1)},{Breaks}");
        RunSteps("Kind words after", $"{Comes},{Goodwill(-1)}");
        friend.RelationWith(Faction.OfPlayer).baseGoodwill = 100;
        RunSteps("Best friends", $"{Goodwill(5)},{Goodwill(5)}");
        Check((Told("Kind words"), Told("Kind words after"), Told("Best friends")) == (1, 1, 1), $"goodwill that works doesn't silence what was promised with it, and goodwill that can't change is told once: {Told("Kind words")}, {Told("Kind words after")}, {Told("Best friends")}");
        IncidentWorker_Picky.Needs = 0;
        Check(Deal(Goodwill(5), "").Contains("can't change by 5") && Problems(Goodwill(5)).Contains("can't change by 5") && Deal(Goodwill(-5), "") == "" && Deal(Goodwill(-20) + "," + Goodwill(5), "") == "" && Problems($"{DelayStep(30)},{Goodwill(5)}") == "",
            "the player can't pay for goodwill that is at its highest: " + Deal(Goodwill(5), "") + " / " + Deal(Goodwill(-20) + "," + Goodwill(5), ""));
        friend.RelationWith(Faction.OfPlayer).baseGoodwill = goodwill;
        friend.defeated = true;
        Check(Problems($"{DelayStep(30)},{Goodwill(5)}").Contains("can't change"), "nor for that of a defeated faction, however late");
        friend.defeated = false;
        Check(Excuse(Checked(DealStep("Offer", pay, Goodwill(5)))) != "", "paid goodwill has a reason ready too");

        var (north, south, pirates) = TestFactions();
        north.TryAffectGoodwillWith(south, -north.GoodwillWith(south), canSendMessage: false, canSendHostilityLetter: false);
        Settlement Build(string name)
        {
            var built = SettleUtility.AddNewHome(HomeTile(), north);
            built.Name = name;
            return built;
        }
        var (east, old) = (Build("Eastwatch"), Build("Oldbridge"));
        var last = Find.WorldObjects.Settlements.First(place => place.Faction == south);
        last.Name = "Lonely Hill";
        string World(string fields) => $$"""{{{fields}},"title":"Far away","text":"News from the road."}""";
        string Change(string action, string name, string owner = "") => World($"\"do\":\"settlement\",\"action\":\"{action}\",\"name\":\"{name}\",\"faction\":\"{owner}\"");
        string Relate(string one, string other, string to = "hostile") => World($"\"do\":\"relations\",\"name\":\"{one}\",\"faction\":\"{other}\",\"to\":\"{to}\"");
        string Camp(string owner, string kind) => World($"\"do\":\"camp\",\"faction\":\"{owner}\",\"kind\":\"{kind}\",\"hours\":100");
        void Refused(string step, string because, string what)
        {
            string problems = Problems(step);
            Check(problems.Contains(because), $"{what}: {problems}");
        }
        Refused(Change("destroy", "Lonely Hill"), "last one", "the last settlement of a faction is safe");
        Refused(Change("destroy", "East Wach Hill"), "Did you mean: Eastwatch", "an unknown settlement gives suggestions");
        var longer = Build("Eastwatch Hill");
        Check(Colony.Settlement("eastwatch", Map, out var unclear) == east, "a settlement is found although another name contains its name: " + unclear);
        longer.Destroy();
        north.Name = "Greater Southern League";
        Check(Colony.Faction("southern league") == south, "and so is a faction");
        north.Name = "Northern Pact";
        Refused(Change("take", "Eastwatch", "Northern Pact"), "already belongs", "a settlement can't be taken by its owner");
        Refused(Relate("Red Knives", "Northern Pact", "ally"), "nothing can change", "a permanent enemy stays one");
        Refused(Relate("Northern Pact", Faction.OfPlayer.Name), "goodwill", "relations are not about the player");
        Refused(Relate("Northern Pact", "Northern Pact"), "two different", "a faction has no relation with itself");
        Refused(Relate("Northern Pact", "Southern League", "neutral"), "already are neutral", "nothing to change is a mistake");
        Refused(Relate("Nothern Crowd", "Southern League"), "Northern Pact", "an unknown faction gives suggestions");
        Refused("""{"do":"relations","name":"Northern Pact","faction":"Southern League","to":7},{"do":"settlement","action":["x"]},{"do":"camp","name":"Red Knives","kind":"castle"}""", "kind must be", "wrong kinds of values are mistakes, not crashes");
        if (Find.FactionManager.AllFactionsVisible.FirstOrDefault(faction => faction.def.layerWhitelist?.Count > 0) is { } orbital)
            Refused(Change("found", "", orbital.Name), "on the ground", "who lives in orbit builds nothing on the ground");
        var request = east.GetComponent<TradeRequestComp>();
        request.expiration = NowTick + 1000;
        Refused(Change("destroy", "Eastwatch"), "waiting for goods", "a settlement that waits for goods stays");
        request.Disable();
        var travellers = CaravanMaker.MakeCaravan([PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer)], Faction.OfPlayer, Find.WorldGrid.Surface.GetClosestTile_NewTemp(Map.Tile), true);
        if (travellers.pather.StartPath(east.Tile, null)) Refused(Change("destroy", "Eastwatch"), "caravan is on its way", "one the player's caravan walks to stays too");
        var traveller = travellers.PawnsListForReading[0];
        travellers.Destroy();
        Find.WorldPawns.RemoveAndDiscardPawnViaGC(traveller); // The game sometimes fails on a pawn left alive without a caravan.
        var wanted = Quest.MakeRaw();
        wanted.AddPart(new QuestPart_SpawnWorldObject { worldObject = east });
        Find.QuestManager.Add(wanted);
        Refused(Change("take", "Eastwatch", "Southern League"), "a quest needs it", "so does one that a quest needs");
        Find.QuestManager.Remove(wanted);
        TravellingTransporters Fly(PlanetTile to)
        {
            var flight = (TravellingTransporters)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.TravellingTransporters);
            (flight.Tile, flight.destinationTile) = (Map.Tile, to);
            flight.SetFaction(Faction.OfPlayer);
            Find.WorldObjects.Add(flight);
            return flight;
        }
        var pods = Fly(east.Tile);
        Refused(Change("destroy", "Eastwatch"), "transport pods", "and one that pods are flying to");
        pods.Destroy();
        var crowd = Enumerable.Range(1, 12).Select(i => Build("Crowd " + i)).ToList();
        Refused(Change("found", "", "Southern League"), "enough settlements", "a crowded neighbourhood gets no more settlements");
        foreach (var place in crowd) place.Destroy();
        string Two(int hours) => MaybeTwo(DelayStep(hours));
        Check(Two(5).Contains("too close to another settlement change") && Two(73) == "", $"settlement changes keep their distance: {Two(5)} / {Two(73)}");
        string MaybeTwo(string chance) => Problems($"{Change("destroy", "Eastwatch")},{chance},{Change("take", "Oldbridge", "Southern League")}");
        Check(MaybeTwo(Maybe(Wait)).Contains("too close to another settlement change") && MaybeTwo(Maybe(Wait, Wait)) == "", "a delay that may not happen doesn't keep them apart either");
        string Then(string title, string step) => AskStep(title, "Well?", Choice("Yes", step), Choice("No"));
        string chosen = $"{DelayStep(1)},{Change("destroy", "Eastwatch")},{Then("Help?", Change("take", "Oldbridge", "Southern League"))}";
        int start = 0, end = 0;
        var planned = Steps.RareTicks(Json.Array($"[{chosen}]"), ref start, ref end).Distinct().ToList();
        Check(Problems(chosen) == "" && planned.SequenceEqual([(Rare.Settlement, GenDate.TicksPerHour)]), $"what the player chooses is exempt, and only what comes anyway counts as planned: {Commas(planned)} {Problems(chosen)}");
        Check(Problems($"{Relate("Northern Pact", "Southern League")},{DelayStep(60)},{Relate("Northern Pact", "Southern League", "neutral")}") == "", "a war and a later peace fit in one event");
        Check(Problems($"{Relate("Northern Pact", "Southern League")},{Then("Peace?", Relate("Northern Pact", "Southern League", "neutral"))}") == ""
            && Problems($"{Change("take", "Eastwatch", "Southern League")},{Then("Help?", Change("take", "Eastwatch", "Northern Pact"))}") == "", "the player may end a war or win a settlement back in the same event");
        Refused(Change("found", "Eastwatch", "Southern League"), "already is a settlement called", "a new settlement needs a name of its own");
        Refused(Camp("Red Knives", "work site"), "only: ", "a camp a faction can't have tells what it can have");
        foreach (var (name, faction) in new[] { ("The old mill", "Red Knives"), ("Red Knives", "") })
        {
            var step = new JsonObject { ["do"] = "camp", ["name"] = name, ["faction"] = faction, ["kind"] = "outpost", ["title"] = "t", ["text"] = "t" };
            var errors = Mistakes([step], new Check(scan, Map));
            Check(errors.Count == 0 && (string)step["name"] == "Red Knives" && step["faction"] == null, "the owner of a camp is found in either field: " + string.Join("; ", errors));
        }
        foreach (string fields in (string[])["\"faction\":\"southern league\"", "\"name\":\"southern league\",\"faction\":\"Northern Pact\""])
        {
            var kindness = JsonNode.Parse($$"""{"do":"goodwill",{{fields}},"amount":-5}""").AsObject();
            var errors = Mistakes([kindness], new Check(scan, Map));
            Check(errors.Count == 0 && (string)kindness["name"] == "Southern League" && kindness["faction"] == null, $"whose goodwill changes is found in either field, first in the one the rules ask for: {kindness.ToJsonString()} {string.Join("; ", errors)}");
        }
        Refused("""{"do":"goodwill","faction":"Nothern Crowd","amount":5}""", "no faction is called \"Nothern Crowd\"", "a wrong name in the other field is named in the mistake");
        Check(Excuse(Checked(DealStep("Tip", pay, Camp("Red Knives", "bandit camp")))) != "", "a paid tip about a camp has a reason ready too");
        RunSteps("World", Change("destroy", "Lonely Hill"));
        Check(!last.Destroyed && Letter("Far away") == null && LastDecision.Contains("last one") && Master.lastSettlementTick < NowTick, "the same is asked again when it happens, and then there is no letter: " + LastDecision);
        var similar = Build("Stonefield 2");
        RunSteps("World", Change("destroy", "Stonefield"));
        Check(!similar.Destroyed && Letter("Far away") == null && LastDecision.Contains("no longer there"), "and one that is gone by then is not replaced by one with a similar name: " + LastDecision);
        similar.Destroy();
        bool Links(string title, WorldObject place) => place != null && Letter(title) is { } letter && letter.lookTargets.PrimaryTarget.WorldObject == place;
        float Tiles(WorldObject place) => Find.WorldGrid.ApproxDistanceInTiles(Map.Tile, place.Tile);
        string Titled(string step, string title) => step.Replace("Far away", title);
        Site CampOf(Faction owner) => Find.WorldObjects.Sites.FirstOrDefault(site => site.Faction == owner);
        bool Stays(Site site) => site != null && site.GetComponent<TimeoutComp>().TicksLeft is > 0 and <= 100 * GenDate.TicksPerHour && Tiles(site) is >= 7 and <= 28;
        var known = Find.WorldObjects.Settlements.ToHashSet();
        Settlement Founded() => Find.WorldObjects.Settlements.FirstOrDefault(place => !known.Contains(place) && place.Tile != old.Tile);

        // The raid comes last: while there is fighting, other things may have to wait.
        (string step, Func<bool> worked)[] blocks =
        [
            (LetterStep("Block letter", "Hello."), () => Letter("Block letter") != null),
            (GiveStep("silver", 50), () => true),
            ($$"""{"do":"goodwill","name":"{{friend.Name}}","amount":7}""", () => friend.PlayerGoodwill > goodwill),
            ($$"""{"do":"mood","who":"{{Id(0)}}","amount":5,"hours":10,"text":"block"}""", () => StoryMoods(fresh[0]).Any()),
            (Of("illness", fresh[0], "Flu"), () => Has(0, "Flu")),
            ($$"""{"do":"weather","name":"{{sky.defName}}","hours":5}""", () => Map.weatherManager.curWeather == sky),
            (Of("mental_break", fresh[2], gloom), () => fresh[2].InMentalState),
            (PawnStep("inspiration", "random", "Frenzy_Work"), () => OurPeople.Any(pawn => pawn.InspirationDef?.defName == "Frenzy_Work")),
            ("""{"do":"party"}""", null), // Depends on the hour and the people, so it may wait.
            (Fight(0, 1), () => fresh[0].MentalStateDef == MentalStateDefOf.SocialFighting),
            ("""{"do":"breakdown"}""", () => Map.listerBuildings.allBuildingsColonist.Any(building => building.GetComp<CompBreakdownable>() is { BrokenDown: true })),
            ($$"""{"do":"prison_break","who":"#{{prisoner.thingIDNumber}}"}""", () => PrisonBreakUtility.IsPrisonBreaking(prisoner)),
            ("""{"do":"slave_rebellion","who":"random"}""", () => Map.mapPawns.AllPawnsSpawned.Any(pawn => pawn.IsSlave && SlaveRebellionUtility.IsRebelling(pawn))),
            ($$"""{"do":"quest","name":"{{scan.Quests.First(quest => Catalog.FromTheGame(quest)).defName}}"}""", () => Find.QuestManager.QuestsListForReading.Count > quests),
            ("""{"do":"event","name":"FarmAnimalsWanderIn","title":"Block animals","text":"They look lost."}""", () => Letter("Block animals") is ChoiceLetter letter
                && letter.Text.Resolve() is var words && words.StartsWith("They look lost.") && words.Length > 20 && !words.Contains("BASETEXT")),
            ("""{"do":"event","name":"ShipChunkDrop","title":"Block chunk","text":"Something burns up."}""", () => Letter("Block chunk") is ChoiceLetter { Text: var words } && words.Resolve() == "Something burns up."),
            (Titled(Relate("northern pact", "Southern League"), "Block war"), () => north.RelationKindWith(south) == FactionRelationKind.Hostile && south.RelationKindWith(north) == FactionRelationKind.Hostile && Letter("Block war")?.relatedFaction == north),
            (Titled(Relate("Southern League", "Northern Pact", "ally"), "Block alliance"), () => north.RelationKindWith(south) == FactionRelationKind.Ally && south.RelationKindWith(north) == FactionRelationKind.Ally && Letter("Block alliance") != null),
            (Titled(Change("destroy", "Eastwatch"), "Block ruins"), () => east.Destroyed && Find.WorldObjects.DestroyedSettlementAt(east.Tile) is { } ruins && ruins.Faction == north && Links("Block ruins", ruins)),
            (Titled(Change("take", "Oldbridge", "Southern League"), "Block taken"), () => Find.WorldObjects.SettlementAt(old.Tile) is { Name: "Oldbridge" } taken && taken != old && taken.Faction == south && !Find.WorldObjects.AnyDestroyedSettlementAt(old.Tile) && Links("Block taken", taken)),
            (Titled(Change("found", "New Haven", "Southern League"), "Block founded"), () => Founded() is { Name: "New Haven" } built && built.Faction == south && Tiles(built) is >= 7 and <= 28 && Links("Block founded", built)),
            (Titled(Camp("Red Knives", "bandit camp"), "Block bandits"), () => Stays(CampOf(pirates)) && CampOf(pirates).ActualThreatPoints > 0 && Links("Block bandits", CampOf(pirates))),
            (Titled(Camp("Northern Pact", "work site"), "Block work site"), () => Stays(CampOf(north)) && Links("Block work site", CampOf(north))),
            ("""{"do":"event","name":"RaidEnemy","strength":0.3,"title":"Block raid","text":"They come."}""", () => Letter("Block raid") != null && Map.attackTargetsCache.TargetsHostileToColony.Any()),
        ];
        string Sick(string name) => Of("illness", fresh[1], name);
        void Immune(string illness, string what) => Refused(Sick(illness), "not someone in the colony who can get that illness", what);
        void Infect(string name)
        {
            Rolls.Releasing = true;
            RunSteps("Protected", Sick(name));
            Rolls.Releasing = false;
        }
        Check(Problems(Sick("Malaria")) == "", "an illness for someone healthy is fine: " + Problems(Sick("Malaria")));
        var pill = fresh[1].health.AddHediff(HediffDef.Named("PenoxycylineHigh"));
        Immune("Malaria", "medicine protects from an illness");
        Infect("Malaria");
        Check(!Has(1, "Malaria"), "also when it was planned before the medicine");
        fresh[1].health.RemoveHediff(pill);
        if (ModsConfig.BiotechActive)
        {
            var gene = fresh[1].genes.AddGene(DefDatabase<GeneDef>.GetNamed("DiseaseFree"), true);
            Immune("HeartAttack", "genes protect too");
            Infect("HeartAttack");
            Check(!Has(1, "HeartAttack"), "and genes protect from a heart attack");
            fresh[1].genes.RemoveGene(gene);
        }

        var flu = Catalog.DiseasesWith(HediffDef.Named("Flu")).First();
        var stages = flu.diseaseDevelopmentStage;
        flu.diseaseDevelopmentStage = DevelopmentalStage.Baby;
        Immune("Flu", "an illness keeps to the ages of the game's own disease event");
        flu.diseaseDevelopmentStage = stages;
        var spot = fresh[1].Position;
        var casket = (Building_CryptosleepCasket)GenSpawn.Spawn(ThingMaker.MakeThing(ThingDef.Named("CryptosleepCasket")), new IntVec3(10, 0, 10), Map, WipeMode.Vanish);
        fresh[1].DeSpawn();
        casket.TryAcceptThing(fresh[1]);
        Immune("Flu", "nobody falls ill in cryptosleep");
        Infect("Flu");
        Check(casket.ContainedThing == fresh[1] && !Has(1, "Flu"), "also when it was planned before");
        casket.GetDirectlyHeldThings().Remove(fresh[1]);
        casket.Destroy();
        GenSpawn.Spawn(fresh[1], spot, Map);

        string Fight(int who, int with) => $$"""{"do":"social_fight","who":"{{Id(who)}}","with":"{{Id(with)}}"}""";
        string Inspire(string name) => Of("inspiration", fresh[1], name);
        string Of(string kind, Pawn pawn, string name = "") => PawnStep(kind, "#" + pawn.thingIDNumber, name);
        WakeAll();
        if (ModsConfig.BiotechActive)
        {
            var gene = fresh[1].genes.AddGene(DefDatabase<GeneDef>.GetNamed("ViolenceDisabled"), true);
            Refused(Fight(1, 0), "can't start a fight", "who refuses violence starts no fight");
            Check(Problems($"{DelayStep(30)},{Fight(1, 0)}") == "", "but who knows what is later");
            Refused(Inspire("Frenzy_Shoot"), "not a colonist who can get that inspiration", "nor do they get an inspiration for shooting");
            fresh[1].genes.RemoveGene(gene);
        }
        fresh[1].mindState.inspirationHandler.TryStartInspiration(DefDatabase<InspirationDef>.GetNamed("Frenzy_Work"));
        Refused(Inspire("Frenzy_Work"), "not a colonist who can get that inspiration", "one inspiration at a time");
        fresh[1].mindState.inspirationHandler.EndInspiration(fresh[1].Inspiration);

        var inside = prisoner.Position;
        Sadden(prisoner);
        Refused(Of("mental_break", prisoner, gloom), "able to have a break", "a prisoner breaks only at their worst mood");
        Mood(prisoner, 1);
        Check(Steps.PossibleBreaks(prisoner) == "No break is possible for them", "a mistake about a break never ends in an empty list: " + Steps.PossibleBreaks(prisoner));
        Check(Problems(Of("prison_break", prisoner)) == "", "a prisoner in a cell can break out: " + Problems(Of("prison_break", prisoner)));
        prisoner.Position = CellFinder.RandomClosewalkCellNear(fresh[0].Position, Map, 8, near => near.GetRoom(Map)?.TouchesMapEdge == true);
        Refused(Of("prison_break", prisoner), "not a prisoner who can break out", "one who stands outside can't");
        prisoner.Position = inside;
        Pawn[] drugged = [fresh[0], fresh[1], prisoner, slave];
        foreach (var pawn in drugged) pawn.health.AddHediff(HediffDefOf.Anesthetic);
        string lying = $"{Fight(0, 1)},{Inspire("Frenzy_Work")},{Of("prison_break", prisoner)},{Of("slave_rebellion", slave)}";
        Check(drugged.All(pawn => pawn.Downed && !pawn.Awake()) && Problems(lying) == "", "being asleep or downed right now is no mistake: " + Problems(lying));
        RunSteps("Sleepy", Of("slave_rebellion", slave), 60_000);
        Check(Unplan("Sleepy") == 1, "a rebellion waits until the slave is awake");
        foreach (var pawn in drugged) pawn.health.RemoveHediff(pawn.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.Anesthetic));

        string asking = Maybe(Wait, Maybe(Offer("")));
        Check(Problems($"{asking},{bye}").Contains("must be the last step") && Problems($"{bye},{asking}") == "", "after a chance that can end in a question, nothing more may come: " + Problems($"{bye},{asking}"));
        string Give(ThingDef def, int amount) => Problems(GiveStep(def.defName, amount));
        var bulky = DefDatabase<ThingDef>.AllDefs.First(def => Steps.IsItem(def) && def.stackLimit == 1);
        Check(Give(bulky, 51).Contains("at most 50") && !Give(bulky, 50).Contains("at most"), $"no more is announced than can arrive: {Give(bulky, 51)}");
        Check(!Catalog.Events.Any(def => def.category == IncidentCategoryDefOf.DeepDrillInfestation), "infestations from drilling stay with the game");
        if (ModsConfig.BiotechActive)
        {
            Check(!((string[])["Xenogerm", "HumanOvum", "HumanEmbryo"]).Any(name => Steps.IsItem(ThingDef.Named(name))), "items that would be empty are not offered");
            float worth = Enumerable.Range(0, 400).Average(_ => ThingMaker.MakeThing(ThingDefOf.Genepack).MarketValue), counted = Steps.Worth(ThingDefOf.Genepack);
            Check(worth / counted is > 0.7f and < 1.3f, $"a genepack counts as much as it is worth: {counted:0}, really {worth:0}");
        }
        var (best, worst) = (Sword(QualityCategory.Legendary, fresh[0].Position), Sword(QualityCategory.Awful, fresh[0].Position));
        RunSteps("Price", TakeStep("MeleeWeapon_LongSword", 1));
        Check(!best.Destroyed && worst.Destroyed, "a price takes the least valuable first");
        best.Destroy();

        var run = AccessTools.Method(typeof(GameMaster), "Run");
        foreach (var (step, worked) in blocks)
        {
            WakeAll();
            NoThreats();
            var steps = new JsonArray(JsonNode.Parse(step));
            var errors = Mistakes(steps, new Check(scan, Map) { InChoice = true });
            string kind = (string)steps[0]["do"], title = "Block test " + kind;
            if (kind == "quest")
            {
                // The game remembers this answer for the rest of the tick.
                SetField("lastCheckCanRunTick", IncidentDefOf.GiveQuest_Random.Worker, NowTick);
                SetField("lastCanRunResult", IncidentDefOf.GiveQuest_Random.Worker, false);
            }
            run.Invoke(Master, [new Planned { title = title, steps = steps.ToJsonString(), giveUpTick = NowTick + 60_000 }]);
            bool waits = InPlans(title);
            string trouble = string.Join("; ", errors.Concat(Master.Decisions.Where(line => line.text.Contains(title)).Select(line => line.text)));
            Check(errors.Count == 0 && (worked == null ? !trouble.Contains("broke and") : trouble == "" && !waits && worked()), $"building block {kind}{(waits ? " (waits for a better moment)" : "")} {trouble}");
            yield return 0;
        }
        var choosy = scan.Quests.First(Catalog.FromTheGame);
        var root = choosy.root;
        choosy.root = new QuestNode_OnlyNormal { inner = root, points = StorytellerUtility.DefaultThreatPointsNow(Find.World) };
        foreach (string strength in (string[])["0.5", "1.5"])
        {
            int offers = Find.QuestManager.QuestsListForReading.Count;
            RunSteps("Choosy quest", $$"""{"do":"quest","name":"{{choosy.defName}}","strength":{{strength}}}""", 60_000);
            Check(Unplan("Choosy quest") == 0 && Find.QuestManager.QuestsListForReading.Count > offers, $"{choosy.defName}, not possible at strength {strength}, comes at normal strength");
        }
        choosy.root = root;
        int midnight = NowTick + (24 - GenLocalDate.HourInteger(Map)) * GenDate.TicksPerHour;
        Check(Briefing.Day(midnight) != Briefing.Day(midnight - GenDate.TicksPerHour) && Briefing.Day(midnight) == Briefing.Day(midnight + 23 * GenDate.TicksPerHour), "a new day begins at midnight");
        RunSteps("World", Camp("Southern League", "outpost"));
        Refused(Camp("Red Knives", "outpost"), "3 camps", "a fourth camp is too many");
        string world = ReportOf(scan);
        string PartOf(string title) => world.Split("\n--- " + title)[1].Split("\n--- ")[0];
        Check(PartOf("SETTLEMENTS NEARBY").Contains("Oldbridge: ") && !world.Contains("Eastwatch: ") && PartOf("CAMPS AND").Contains("bandit camp: ") && PartOf("CAMPS AND").Contains("Red Knives, gone in 100 hours"), "the report shows settlements and camps nearby: " + PartOf("SETTLEMENTS NEARBY") + PartOf("CAMPS AND"));
        Check(PartOf("FACTIONS AMONG").Contains("Northern Pact and Southern League: allies") && PartOf("FACTIONS AMONG").Contains("Red Knives with everyone"), "and how factions stand with each other:" + PartOf("FACTIONS AMONG"));
        Check(world.Contains("The next settlement change may come 72 hours from now"), "and when the next settlement change is allowed: " + world.Split('\n')[^1]);
        string league = Briefing.Lookup(JsonNode.Parse("""{"kind":"faction","query":"southern league"}""").AsObject(), Master, scan);
        Master.Record("Rose thanked the traders from the coast");
        Check(Briefing.Lookup(JsonNode.Parse("""{"kind":"log","query":"traders rose"}""").AsObject(), Master, scan).Contains("Rose thanked"), "the history is searched for words, in any order");
        Check(league.Contains("Oldbridge: ") && league.Contains("Allies: Northern Pact") && league.Contains("Red Knives"), "a lookup tells the same about one faction: " + league);
        Set.settlementsListed = 1;
        world = ReportOf(scan);
        Set.settlementsListed = 10;
        Check(PartOf("SETTLEMENTS NEARBY").Contains(" more not listed)") && PartOf("SETTLEMENTS NEARBY").Trim().Split('\n').Length == 3, "and lists as many settlements as the player wants");
        DestroyPawns(Map, pawn => pawn.HostileTo(Faction.OfPlayer));
        foreach (var pawn in OurPeople) Recover(pawn);

        var home = Map;
        var away = SecondColony();
        yield return 0;
        var distant = (Building)GenSpawn.Spawn(ThingMaker.MakeThing(AnyMachine), away.Center, away);
        distant.SetFaction(Faction.OfPlayer);
        Steps.RunList([new JsonObject { ["do"] = "breakdown", ["name"] = distant.ThingID }], new Scene(Master, home, new Planned { title = "Far machine", rollKey = "breakdown:" + distant.ThingID }));
        Check(Colony.Home == home && distant.GetComp<CompBreakdownable>().BrokenDown, "a held breakdown happens in the colony it is about: " + LastDecision);
        Steps.RunList([new JsonObject { ["do"] = "party" }], new Scene(Master, home, new Planned { title = "Far party", rollKey = "party:map-1", giveUpTick = NowTick + 60_000 }));
        Check(LastDecision.Contains("the place for it is gone") && !InPlans("Far party"), "a held party is never moved to another colony: " + LastDecision);
        object threatAtHome = LastBig.GetValue(home.StoryState);
        LastBig.SetValue(home.StoryState, -1);
        LastBig.SetValue(away.StoryState, NowTick);
        Check(Master.AllowedTick(home, Rare.BigThreat) >= NowTick + GameMaster.Gap(Rare.BigThreat), "a raid on one colony keeps the next one away from the other too");
        LastBig.SetValue(away.StoryState, -1);
        Reactor(away).TryGetComp<CompHibernatable>().Startup();
        Check(Master.AllowedTick(home, Rare.BigThreat) >= NowTick + 14 * GenDate.TicksPerDay + GameMaster.Gap(Rare.BigThreat), "and so does a ship that starts up there");
        LastBig.SetValue(home.StoryState, threatAtHome);
        RemovePlace(away);
        Check(Map == home, "the test goes on at home");

        var sad = fresh[2];
        var feelings = sad.needs.mood.thoughts;
        void Feel(string reason, int amount) => RunSteps("Moods", $$"""{"do":"mood","who":"{{Id(2)}}","amount":{{amount}},"hours":10,"text":"{{reason}}"}""");
        string Rows()
        {
            var rows = new List<Thought>();
            feelings.GetDistinctMoodThoughtGroups(rows);
            return Commas(rows.OfType<Thought_Story>().Select(row => $"{row.LabelCap} x{feelings.memories.NumMemoriesInGroup(row)} {feelings.MoodOffsetOfGroup(row):0}"));
        }
        Feel("helped a stranger", 6);
        float moodBefore = feelings.TotalMoodOffset();
        Feel("bad omen", -10);
        Check(Rows() == "Helped a stranger x1 6, Bad omen x1 -10" && Math.Abs(feelings.TotalMoodOffset() - moodBefore + 10) < 0.01f, "two story moods are two rows with their full effect: " + Rows());
        for (int i = 0; i < 6; i++) Feel("bad omen", -10);
        for (int i = 1; i <= 5; i++) Feel("reason " + i, i);
        Check(Rows().StartsWith("Helped a stranger x1 6, Bad omen x5 ") && Rows().EndsWith(", Reason 1 x1 1, Reason 2 x1 2, Reason 3 x1 3, Reason 4 x1 4, Reason 5 x1 5"), "no reason pushes out another: " + Rows());
        feelings.memories.RemoveMemoriesOfDef(DefDatabase<ThoughtDef>.GetNamed("Unwritten_StoryMood"));

        var moods = Colony.People().Where(pawn => pawn.needs?.mood != null).ToDictionary(pawn => pawn, pawn => pawn.needs.mood.CurLevel);
        foreach (var pawn in moods.Keys) Mood(pawn, 1);
        Sadden(sad);
        void RandomBreak() => RunSteps("Random break", PawnStep("mental_break", "random", gloom), 60_000);
        int hits = 0;
        for (int i = 0; i < 10; i++)
        {
            Recover(sad);
            WakeAll();
            RandomBreak();
            if (sad.InMentalState) hits++;
        }
        Check(hits == 10 && moods.Count > 3, $"a random breakdown hits the one unhappy person of {moods.Count}: {hits} of 10 times");
        RandomBreak();
        Check(Unplan("Random break") == 1, "and waits while that person already has one");
        Recover(sad);
        Mood(sad, 1);
        RandomBreak();
        Check(!sad.InMentalState && Master.Decisions.Any(line => line.text == "\"Random break\": nobody could have a breakdown"), "with nobody unhappy the player can read that it did not happen");
        foreach (var (pawn, level) in moods) Mood(pawn, level);

        Call(fresh[1], "Rose");
        string rose = Id(1);
        string shown = Colony.ForPlayer($"Rose {rose}'s bed, Rose Smith {rose}, Rose ({rose}). Ask {rose}! {rose} in room #5, #99999999");
        Check(shown == "Rose's bed, Rose Smith, Rose. Ask Rose! Rose in room #5, #99999999", "people's numbers are not shown, other numbers stay: " + shown);
        Check(Colony.ForPlayer($"They chose a primrose {rose}") == "They chose a primrose Rose", "a word that only ends like a name is not the name");
        shown = Colony.ForPlayer($"昨晚Rose {rose}在Rose{rose}的床上，Rose（{rose}）问{rose}是否。Roses {rose} Bett, Rose {rose}s Bett");
        Check(shown == "昨晚Rose在Rose的床上，Rose问Rose是否。Roses Bett, Roses Bett", "nor in languages without spaces or with other endings: " + shown);
        var body = New(PawnKindDefOf.Pirate, Find.FactionManager.RandomEnemyFaction());
        body.Kill(null);
        Check(body.Corpse?.Spawned == true && Colony.ForPlayer($"{Colony.Tag(body)} was buried") == $"{Text.Clean(body.LabelShort, 30)} was buried", "nor are those of the dead who are not in the history");
        body.Corpse?.Destroy();
        var buried = new LogLine { text = "Greta #987654321 died", lasting = true };
        HistoryList.Add(buried);
        Check(Colony.ForPlayer("For Greta #987654321, room #987654321") == "For Greta, room #987654321", "nor of those in a grave");
        HistoryList.Remove(buried);
        var stranger = Find.WorldPawns.AllPawnsAlive.First(pawn => pawn.RaceProps.Humanlike && pawn.Name != null);
        Check(Colony.ForPlayer($"{Colony.Tag(stranger)} left room #{stranger.thingIDNumber}") == $"{Text.Clean(stranger.LabelShort, 30)} left room #{stranger.thingIDNumber}", "nor are those of people who left, but only after their name");
        RunSteps("Numbers", AskStep($"Old Smith {rose} asks", $"Smith {rose} waits.", Choice($"Hug Rose {rose}"), Choice("Leave")));
        RunSteps("Numbers", $$"""{"do":"mood","who":"{{rose}}","amount":1,"hours":5,"text":"misses Rose {{rose}}"},{"do":"event","name":"FarmAnimalsWanderIn","target":"home","title":"Herd for Rose {{rose}}","text":"Rose {{rose}} smiles."},""" + LetterStep($"Plain for Rose {rose}", $"Rose {rose} nods."));
        var asksRose = LetterList.OfType<ChoiceLetter_Story>().FirstOrDefault(letter => letter.about.Contains("Smith"));
        var seen = new[] { Letter("Herd for"), Letter("Plain for"), asksRose }.OfType<ChoiceLetter>().SelectMany(letter => new[] { letter.Label.Resolve(), letter.title ?? "", letter.Text.Resolve() }.Concat(letter.Choices.Select(option => OptionText(option))))
            .Concat(StoryMoods(fresh[1]).Select(thought => thought.LabelCap)).ToList();
        Check(seen.Count > 12 && seen.Contains("Hug Rose") && seen.Contains("Misses Rose") && seen.All(text => !text.Contains(rose)), "nor in letters, choices and moods: " + string.Join(" / ", seen));
        if (asksRose != null) asksRose.choices = $"[{Choice("Yes")},{Choice("No")}]";

        SayPlan([
            $$"""{"title":"Drawing","in_hours":0,"why":"Rose needs a hobby.","steps":[{{AskStep("A drawing", "Rose drew something.", Choice("Look"), Choice("No"))}}]}""",
            PlanEvent("Only Rose", 30, DelayStep(1), Inspire("Frenzy_Work")),
            PlanEvent("Paid gift", 30, LetterStep("For Rose", "Enjoy."), LetterStep("Morning", "The sun rose."), GiveStep("steel", 5)),
        ]);
        yield return PlanRound();
        yield return Ticks(120);
        Check(Letter("A drawing") != null && Master.Decisions.Any(line => line.text == "Drawing: Rose needs a hobby."), $"the reason is shown once it happened: {Master.Problem}");
        string about = Inspire("Frenzy_Work"), price = TakeStep("Steel", 5), five = GiveStep("Steel", 5);
        string Ask(string title, params string[] options) => AskStep(title, "What now?", options);
        string few = Ask("Too few", Choice("Train Rose"), Choice("No"));
        foreach (string letter in (string[])[few, Ask("Not free", Choice("Buy", price, five), Choice("Sell", price, five), Choice("Ask Rose")),
            Ask("Four ways", Choice("Train Rose", five), Choice("Pay a teacher", price, DelayStep(1), $$"""{"do":"chance","percent":50,"steps":[{{about}}]}"""), Choice("Pay for a feast", price, about, five), Choice("Watch as the sun rose"))])
            RunSteps("Choices", letter);
        int far = NowTick + GenDate.TicksPerDay;
        foreach (var (title, steps) in ((string, string)[])[("Only a question", few), ("Gift and question", five + "," + few), ("Question in a question", Ask("Outer", Choice("Pay", price, few), Choice("Wait", five), Choice("No")))])
            AddPlan(-8, title, far, steps);
        AddPlan(-8, "昨晚", far, LetterStep("昨晚", $"她{rose}在哭。"));
        fresh[1].Kill(null);
        Check(!InPlans("昨晚"), "a story that names the dead by number is withdrawn in a language without spaces too");
        Check(asksRose != null && !LetterList.Contains(asksRose), "a letter that only names the dead by number is withdrawn");
        Check(Colony.ForPlayer($"Rose {rose} is gone. Remember {rose}.") == $"Rose is gone. Remember {rose}.", "the numbers of the dead are not shown either");
        string rest = PlanTitled("Paid gift")?.steps ?? "";
        Check(Letter("A drawing") == null && !InPlans("Only Rose"), "stories about the dead are withdrawn");
        var trade = Json.Array("""[{"do":"event","name":"TraderCaravanArrival","if_not":"Rose scared them off."}]""");
        Check(Steps.Strip(trade, fresh[1]) && trade.Count == 1 && !trade.ToJsonString().Contains("Rose"), "a reason that names the dead is replaced, and the event still comes");
        Check(rest.Contains("Steel") && rest.Contains("sun rose") && !rest.Contains("Rose"), "but the gift still comes: " + rest);

        string Left(IEnumerable<JsonObject> choices) => string.Join("; ", choices.Select(choice => $"{choice.Str("label")}: {Commas(choice.List("steps").Select(step => step.Str("do")))}"));
        var ways = Letter("Four ways") as ChoiceLetter_Story;
        string open = Left(Json.Array(ways?.choices).OfType<JsonObject>());
        Check(open == "Pay for a feast: take_items, items; Watch as the sun rose: ", "a choice that names the dead or did nothing else goes, one with another effect stays: " + open);
        Check(Letter("Too few") == null && Letter("Not free") == null && Master.Decisions.Count(line => line.text.Contains("Too few\" was withdrawn") || line.text.Contains("Not free\" was withdrawn")) == 2, "a letter without two choices or a free last one is withdrawn");
        JsonArray Coming(string title) => Json.Array(PlanTitled(title)?.steps);
        string outer = Left(Coming("Question in a question").OfType<JsonObject>().SelectMany(step => step.List("choices")));
        Check(!InPlans("Only a question") && Coming("Gift and question") is [JsonObject only] && only.Str("do") == "items" && outer == "Wait: items; No: ", "the same goes for planned letters, and for letters inside choices: " + outer);
        PlanList.RemoveAll(item => item.id == -8);
        if (ways != null) Find.LetterStack.RemoveLetter(ways);

        Call(fresh[0], "Lily");
        SayPlan([
            PlanEvent("Too late", 30, LetterStep("Lily", "Lily looks at the graves.")),
            PlanEvent("Still fine", 30, LetterStep("Quiet", "Nothing moves.")),
            PlanEvent("Farewell", 0, AskStep("A grave for Rose", "Rose is dead.", Choice("Bury Rose"), Choice("Say nothing"))),
        ]);
        StartTalk();
        fresh[0].Kill(null);
        while (Master.Thinking) yield return 0;
        Check(Master.Problem == null && !InPlans("Too late") && InPlans("Still fine"), "a plan made before a death says nothing about the dead: " + Master.Problem);
        Check(Master.NextPlanTick <= NowTick + GenDate.TicksPerDay / 4, "and the next plan comes soon");
        yield return Ticks(120);
        var grave = Letter("A grave for Rose") as ChoiceLetter_Story;
        Check(grave != null && Left(Json.Array(grave.choices).OfType<JsonObject>()) == "Bury Rose: ; Say nothing: ", "a letter about a death, planned after it, comes with its choices");
        if (grave != null) Find.LetterStack.RemoveLetter(grave);

        var trader = new TradeShip(DefDatabase<TraderKindDef>.AllDefs.First(kind => kind.orbital), null);
        var pod = new ActiveTransporterInfo();
        const string Lent = "lent to a faction";
        var loan = new QuestPart_LendColonistsToFaction();
        var favour = Quest.MakeRaw();
        favour.AddPart(loan);
        favour.SetInitiallyAccepted();
        Find.QuestManager.Add(favour);
        foreach (var (way, leaves, kind, action) in ((string, bool, GuestStatus?, Action<Pawn>)[])[
            ("given away", true, GuestStatus.Prisoner, pawn => { (TradeSession.trader, TradeSession.giftMode) = (trader, true); pawn.PreTraded(TradeAction.PlayerSells, fresh[2], trader); TradeSession.Close(); }),
            ("sold", true, GuestStatus.Prisoner, pawn => pawn.PreTraded(TradeAction.PlayerSells, fresh[2], trader)),
            ("released", true, GuestStatus.Prisoner, GenGuest.PrisonerRelease),
            ("a released slave", true, GuestStatus.Slave, GenGuest.SlaveRelease),
            ("banished", true, null, pawn => PawnBanishUtility.Banish(pawn)),
            ("banished from a caravan, to die there", true, null, pawn =>
            {
                pawn.DeSpawn();
                pawn.inventory.DestroyAll();
                var caravan = CaravanMaker.MakeCaravan([pawn], Faction.OfPlayer, Map.Tile, true);
                pawn.health.AddHediff(HediffDefOf.Anesthetic); // Those who can't walk mostly die at once.
                PawnBanishUtility.Banish(pawn);
                if (!caravan.Destroyed) caravan.Destroy();
            }),
            ("sent away in a pod", true, GuestStatus.Prisoner, pawn => { pawn.DeSpawn(); pod.innerContainer.TryAdd(pawn); FactionGiftUtility.GiveGift([pod], Colony.Settlements[0]); }),
            ("ran wild", true, null, pawn => DefDatabase<MentalBreakDef>.GetNamed("RunWild").Worker.TryStart(pawn, "test", true)),
            ("gave up and left", true, null, pawn => pawn.ExitMap(true, Rot4.North)),
            ("a lodger whose quest is over", true, null, pawn => LeaveQuestPartUtility.MakePawnsLeave([pawn], false, Quest.MakeRaw())),
            ("a lodger taken home by a shuttle", true, null, pawn => { pawn.DeSpawn(); new ActiveTransporterInfo().innerContainer.TryAdd(pawn); pawn.ExitMap(false, Rot4.Invalid); }),
            ("a guest who leaves", true, GuestStatus.Guest, pawn => pawn.ExitMap(true, Rot4.North)),
            ("an escaped prisoner", true, GuestStatus.Prisoner, pawn => pawn.ExitMap(true, Rot4.North)),
            ("an escaped slave", true, GuestStatus.Slave, pawn =>
            {
                RCellFinder.TryFindBestExitSpot(pawn, out var spot);
                var flight = JobMaker.MakeJob(JobDefOf.Goto, spot);
                flight.exitMapOnArrival = true;
                pawn.jobs.StartJob(flight);
                pawn.ExitMap(true, Rot4.North);
            }),
            ("left with a caravan", false, null, pawn => CaravanExitMapUtility.ExitMapAndCreateCaravan([pawn], Faction.OfPlayer, Map.Tile, Map.Tile, PlanetTile.Invalid, false)),
            ("travels by pod", false, null, pawn =>
            {
                pawn.DeSpawn();
                var flight = Fly(Map.Tile);
                var seat = new ActiveTransporterInfo();
                seat.innerContainer.TryAdd(pawn);
                flight.AddTransporter(seat, true);
            }),
            (Lent, false, null, pawn => { loan.LentColonistsListForReading.Add(pawn); pawn.ExitMap(false, Rot4.Invalid); }),
            ("teleported", false, null, pawn => { pawn.teleporting = true; pawn.ExitMap(false, Rot4.Invalid); pawn.teleporting = false; GenSpawn.Spawn(pawn, Map.Center, Map); }),
            ("recruited", false, GuestStatus.Prisoner, pawn => RecruitUtility.Recruit(pawn, Faction.OfPlayer)),
            ("enslaved", false, GuestStatus.Prisoner, pawn => pawn.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Slave)),
            ("a colonist let out of prison", false, null, pawn => { pawn.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner); GenGuest.PrisonerRelease(pawn); })])
        {
            var person = New(kind == null ? PawnKindDefOf.Colonist : PawnKindDefOf.Pirate, kind == null ? Faction.OfPlayer : kind == GuestStatus.Guest ? Find.FactionManager.RandomNonHostileFaction() : Find.FactionManager.RandomEnemyFaction());
            Call(person, "Violet");
            if (kind is { } status) person.guest.SetGuestStatus(Faction.OfPlayer, status);
            AddPlan(-9, "About Violet", far, LetterStep("Violet", "Violet sings."));
            action(person);
            int kept = PlanList.RemoveAll(item => item.id == -9);
            var lines = Master.Log.Where(line => line.text.StartsWith(Colony.Tag(person) + " ")).Select(line => line.text).ToList();
            bool told = lines.Count > 0;
            Check(kept == (leaves ? 0 : 1) && told == leaves && Colony.People().Contains(person) == (!leaves && way != Lent), $"{way}: what was planned about them {(leaves ? "is withdrawn, and the AI is told" : "stays")}");
            if (way is "given away" or "sold") Check(lines is [var single] && single.EndsWith(way == "sold" ? " was sold" : " was given away"), $"{way}: the history says so, once: {string.Join(" / ", lines)}");
            person.GetCaravan()?.Destroy();
            foreach (var flight in Find.WorldObjects.TravellingTransporters.ToList()) flight.Destroy();
            if (!person.Destroyed) person.Destroy();
        }
        Find.QuestManager.Remove(favour);

        foreach (string loss in (string[])["Arrested", "Destroyed"])
        foreach (var (response, way) in ((string, string)[])[("Leave", "left"), ("AssaultColony", "turned on the colony")])
        {
            var family = FactionGenerator.NewGeneratedFactionWithRelations(FactionDefOf.OutlanderRefugee, Find.FactionManager.AllFactionsListForReading.Where(other => !other.def.PermanentlyHostileTo(FactionDefOf.OutlanderRefugee))
                .Select(other => new FactionRelation { other = other, kind = FactionRelationKind.Neutral }).ToList(), true);
            family.temporary = true;
            Find.FactionManager.Add(family);
            var stay = Quest.MakeRaw();
            var refugees = new QuestPart_RefugeeInteractions { faction = family, mapParent = Map.Parent, inSignalEnable = stay.InitiateSignal };
            foreach (var signal in typeof(QuestPart_RefugeeInteractions).GetFields().Where(field => field.Name.StartsWith("outSignal") && field.FieldType == typeof(string))) signal.SetValue(refugees, $"Quest{stay.id}.{signal.Name}");
            (refugees.inSignalArrested, refugees.inSignalDestroyed) = ($"Quest{stay.id}.Arrested", $"Quest{stay.id}.Destroyed");
            foreach (string name in (string[])["Violet", "Primrose", "Juniper"])
            {
                var refugee = New(PawnKindDefOf.Refugee, Faction.OfPlayer);
                Call(refugee, name);
                refugees.pawns.Add(refugee);
                AddPlan(-9, "About " + name, far, LetterStep(name, $"{name} sings."));
            }
            var all = refugees.pawns.ToList();
            stay.AddPart(refugees);
            stay.SetInitiallyAccepted();
            Find.QuestManager.Add(stay);
            stay.Initiate();

            if (loss == "Destroyed")
            {
                all[0].Kill(null);
                all[0].SetFaction(family); // The quest would do it, but that uses up random numbers before the one below.
            }
            // The game rolls how the others take it.
            var responses = AccessTools.Inner(typeof(QuestPart_RefugeeInteractions), "InteractionResponseType");
            int seed = Enumerable.Range(1, 100).First(number =>
            {
                Rand.PushState(number);
                int roll = Rand.Range(0, Enum.GetValues(responses).Length);
                Rand.PopState();
                return Enum.GetName(responses, roll) == response;
            });
            Rand.PushState(seed);
            Find.SignalManager.SendSignal(new Signal($"Quest{stay.id}.{loss}", all[0].Named("SUBJECT")));
            Rand.PopState();
            if (loss == "Arrested")
            {
                all[0].SetFaction(family);
                all[0].guest.CapturedBy(Faction.OfPlayer);
            }

            List<string> ToldAbout(Pawn pawn) => Master.Log.Where(line => line.text.StartsWith(Colony.Tag(pawn) + " ")).Select(line => line.text.Substring(Colony.Tag(pawn).Length + 1)).ToList();
            var left = PlanList.Where(item => item.id == -9).Select(item => item.title.English).ToList();
            PlanList.RemoveAll(item => item.id == -9);
            Check(all.Skip(1).All(pawn => pawn.Faction == family && ToldAbout(pawn).SequenceEqual([way]) && !left.Contains("About " + pawn.LabelShort)),
                $"refugees, after one was {loss.ToLower()}, {way}: what was planned about them is withdrawn, and the AI is told once ({Commas(all.Skip(1).SelectMany(ToldAbout))})");
            Check(loss == "Arrested" ? left.Contains("About Violet") && ToldAbout(all[0]).Count == 0 && Colony.People().Contains(all[0]) : !left.Contains("About Violet") && ToldAbout(all[0]).SequenceEqual(["died"]),
                $"the refugee who was {loss.ToLower()} before the others {way} is {(loss == "Arrested" ? "still here" : "told about once")} ({Commas(ToldAbout(all[0]))})");
            Find.QuestManager.Remove(stay);
            foreach (var pawn in all) { pawn.Corpse?.Destroy(); if (!pawn.Destroyed) pawn.Destroy(); }
        }

        foreach (string name in (string[])["Will", "Red", "Hunter"])
        {
            Pawn gone = NewColonist(), namesake = NewColonist();
            Call(gone, name);
            Call(namesake, name, "Jones");
            string word = Ask($"{name} sky", Choice($"{name} you stay?", five), Choice($"Help {name} #{gone.thingIDNumber}", five), Choice("No"));
            var words = Json.Array($"[{word}]");
            Steps.Strip(words, gone);
            Check(words is [JsonObject still] && Left(still.List("choices")) == $"{name} you stay?: items; No: ", $"\"{name}\" is only a person with a number: {words.ToJsonString()}");
            Check(!Steps.Names($"{name} #{namesake.thingIDNumber} sings. {name} is happy.", gone) && Steps.Names($"{name} #{namesake.thingIDNumber} misses {name} #{gone.thingIDNumber}.", gone) && Steps.Names($"{name} is ill", gone, evenIfWord: true), $"and the number tells two people called {name} apart");
            gone.Destroy();
            Call(namesake, "Rose", "Jones");
            Check(!Steps.Names($"For Rose\nRose #{namesake.thingIDNumber} sings.", fresh[1]) && Steps.Names("For Rose", fresh[1]), "a rarer word is a name without one, unless the number is of somebody else");
            namesake.Destroy();
        }

        int Births() => Master.Chronicle.Count(line => line.text.EndsWith(" had a child"));
        int births = Births();
        var dog = New(PawnKindDef.Named("Husky"), Faction.OfPlayer);
        var guest = New(PawnKindDefOf.Colonist, Find.FactionManager.RandomNonHostileFaction());
        Hediff_Pregnant.DoBirthSpawn(dog, null);
        TaleRecorder.RecordTale(TaleDefOf.GaveBirth, guest, fresh[2]);
        Check(Births() == births, "animals and guests who give birth are no milestone");
        TaleRecorder.RecordTale(TaleDefOf.GaveBirth, fresh[2], guest);
        Check(Births() == births + 1 && Master.Chronicle[^1].text.StartsWith(Colony.Tag(fresh[2])), "a colonist who gives birth is");
        if (ModsConfig.BiotechActive)
        {
            var vat = GenSpawn.Spawn(ThingDefOf.GrowthVat, CellFinder.RandomClosewalkCellNear(fresh[2].Position, Map, 10), Map);
            vat.SetFaction(Faction.OfPlayer);
            var baby = (Pawn)PregnancyUtility.ApplyBirthOutcome(RitualOutcomeEffectDefOf.ChildBirth.BestOutcome, 1, null, null, null, vat);
            Check(Births() == births + 1 && Master.Chronicle[^1].text == Colony.Tag(baby) + " was born in a growth vat", "so is a birth from a growth vat: " + Master.Chronicle[^1].text);
            baby.Destroy();
            vat.Destroy();
        }
        DestroyPawns(Map, pawn => pawn == guest || pawn.def == dog.def);

        var captive = NewColonist();
        captive.DeSpawn();
        Find.WorldPawns.PassToWorld(captive);
        string tag = Colony.Tag(captive);
        TaleRecorder.RecordTale(TaleDefOf.GaveBirth, captive, guest);
        captive.Kill(null);
        Check(captive.Dead && !Master.Chronicle.Concat(Master.Log).Any(line => line.text.Contains(tag)), "a birth or death far away that the game keeps quiet about is not written down");

        var help = Find.Storyteller.storytellerComps.Find(comp => comp is StorytellerComp_AlliedHelp);
        var arrivals = Map.StoryState.lastFireTicks;
        int Help()
        {
            SetField("lastUpdateTick", Map.dangerWatcher, -10000);
            SetField("lastCheckCanRunTick", ((StorytellerCompProperties_FactionInteraction)help.props).incident.Worker, -1);
            return Enumerable.Range(0, 2000).Sum(_ => Find.Storyteller.MakeIncidentsForInterval(help, [Map]).Count(incident => incident.def.defName == "RaidFriendly"));
        }
        var kinds = Find.FactionManager.AllFactionsVisible.Where(faction => !faction.IsPlayer).ToDictionary(faction => faction, faction => faction.PlayerRelationKind);
        foreach (var faction in kinds.Keys.Where(faction => kinds[faction] == FactionRelationKind.Ally)) SetTie(faction, FactionRelationKind.Neutral);
        var enemy = PermanentEnemy();
        List<Pawn> Gunners(int count) => Enumerable.Range(0, count).Select(_ => New(PawnKindDef.Named("Mercenary_Gunner"), enemy)).ToList();
        var fighters = Gunners(6);
        LordMaker.MakeNewLord(enemy, new LordJob_AssaultColony(enemy), Map, fighters);
        arrivals.Remove(IncidentDefOf.RaidFriendly);
        int friendless = Help();
        var ally = kinds.Keys.First(faction => faction.def.CanEverBeNonHostile && faction.def.humanlikeFaction && !faction.temporary && faction.HostileTo(enemy));
        SetTie(ally, FactionRelationKind.Ally);
        int helped = Help();
        arrivals[IncidentDefOf.RaidFriendly] = NowTick - GenDate.TicksPerDay;
        int again = Help();
        arrivals.Remove(IncidentDefOf.RaidFriendly);
        foreach (var fighter in fighters) fighter.Destroy();
        SetField("lastColonistHarmedTick", Map.dangerWatcher, -10000);
        var idle = Gunners(2);
        int small = Help();
        bool possible = IncidentDefOf.RaidFriendly.Worker.CanFireNow(StorytellerUtility.DefaultParmsNow(IncidentDefOf.RaidFriendly.category, Map));
        foreach (var fighter in idle) fighter.Destroy();
        Check(helped is > 60 and < 230 && (friendless, again, small) == (0, 0, 0) && possible, $"allies come in {helped} of 2000 moments of a fight. Without allies {friendless}, a day after the last time {again}, without high danger {small}, though the game would allow it: {possible}");
        foreach (var (faction, kind) in kinds) SetTie(faction, kind);

        string badPart = PlanEvent("Bad part", 30, """{"do":"nonsense"}""");
        SayPlan([PlanEvent("Good part", 30, LetterStep("Quiet", "Розы увяли.")), badPart]);
        Say(null, "crash");
        int before = Asked;
        yield return PlanRound();
        Check(Asked == before + 2 && Master.Problem == null && InPlans("Good part") && !InPlans("Bad part"), "without a correction the good part of a plan is used: " + Master.Problem);
        Check(LastReport.Contains("Розы увяли."), "a plan is sent back for correction in readable letters");

        int day = NowTick + GenDate.TicksPerDay;
        AddPlan(-7, "Own idea", day, LetterStep("Idea", "x"));
        AddPlan(-8, "Other idea", day, LetterStep("Idea", "x"));
        RunSteps("Paid deal", DealStep("Paid deal", DelayStep(30), five));
        ((ChoiceLetter_Story)Letter("Paid deal")).Choices.First().action();
        yield return Ticks(120);
        var deal = PlanTitled("Paid deal");
        Say(Answer("[]", $",\"cancel\":[\"-7\",-8.0,{deal.id}]"));
        yield return PlanRound();
        Check(!PlanList.Any(item => item.id is -7 or -8) && deal.tick > NowTick && PlanList.Remove(deal) && LastReport.Contains("Paid deal (the player chose this"), "the AI can cancel its own ideas, but not what the player picked: " + Master.Problem);

        int gap = GameMaster.Gap(Rare.BigThreat);
        object realLastBig = LastBig.GetValue(Map.StoryState);
        NoThreats();
        void HalfADay() => Find.TickManager.DebugSetTicksGame(NowTick + 12 * GenDate.TicksPerHour);

        SayPlan([PlanEvent("Far enough", 30, Raid)]);
        before = Asked;
        SetField("failures", Master, 1);
        PlanList.Clear();
        StartTalk();
        LastBig.SetValue(Map.StoryState, NowTick + 36 * GenDate.TicksPerHour - gap);
        Master.PlanSoon();
        HalfADay();
        while (Master.Thinking) yield return 0;
        Check(Asked == before + 1 && PlanList.Any(item => item.title.English == "Far enough" && item.tick == NowTick + 30 * GenDate.TicksPerHour), "a big threat that is far enough away once the answer is here is fine: " + Master.Problem);
        Check(Master.NextPlanTick <= NowTick + GenDate.TicksPerDay / 4, "a big moment while Claude thinks is remembered, also when the try before failed");

        SayPlan([PlanEvent("Second raid", 30, Raid), badPart]);
        Say(null, "crash");
        before = Asked;
        LastBig.SetValue(Map.StoryState, -1);
        PlanList.Clear();
        StartTalk();
        int other = NowTick + 36 * GenDate.TicksPerHour + gap;
        AddPlan(-8, "Other raid", other, Raid);
        while (Talk(Master) is { } running && !(bool)FieldOf("corrected", running)) yield return 0;
        HalfADay();
        while (Master.Thinking) yield return 0;
        Check(Asked == before + 2 && Master.Problem == null && LastReport.Contains("unknown step") && !LastReport.Contains("too close to another") && !InPlans("Second raid"), "without a correction, the first answer is checked again for the time it is used: " + Master.Problem);
        PlanList.Clear();
        LastBig.SetValue(Map.StoryState, realLastBig);

        PlaceNear(ThingDefOf.Gold, 60, OurPeople.First().Position, Map);
        int Gold() => Stocked(Map, ThingDefOf.Gold);
        int had = Gold();
        foreach (string title in (string[])["First deal", "Second deal"])
            RunSteps(title, DealStep(title, TakeStep("Gold", had - 20), DelayStep(1), TakeStep("Gold", 10), LetterStep("Thanks", "Done.")));
        var (first, second) = ((ChoiceLetter_Story)Letter("First deal"), (ChoiceLetter_Story)Letter("Second deal"));
        var early = second.Choices.ToList(); // Taken before the first deal is paid, as if the window had been open all along.
        Check(!early[0].disabled && !first.Choices.First().disabled, "each of two letters can be paid on its own");
        first.Choices.First().action();
        string after = PlanList.LastOrDefault(item => item.title.English == "First deal")?.steps ?? "";
        Check(Gold() == 10 && after.Contains("Thanks") && !after.Contains("take_items"), $"the whole price is taken at once and only once: gold {had} to {Gold()}, still to come {after}");
        Check(second.Choices.First().disabled, "what paid for the first letter can't pay for the second");
        early[0].action();
        Check(Gold() == 10 && Letter("Second deal") != null && !InPlans("Second deal") && Find.WindowStack.IsOpen<Dialog_NodeTreeWithFactionInfo>(), "an option that can't be paid any more gives nothing, and the letter opens again");
        CloseWindow<Dialog_NodeTreeWithFactionInfo>();
        second.Choices.ElementAt(1).action();
        Check(Letter("Second deal") == null && Gold() == 10 && Master.Log.Any(line => line.text.Contains("\"Second deal\" with: No")), "the free choice still works");
        foreach (var thing in Colony.Stock(Map, ThingDefOf.Gold).ToList()) thing.Destroy();
    }

    private static void RollEverything(Pawn one, Pawn two, Pawn three)
    {
        RollBreak(three);
        Mood(two, 1);
        var inspire = AccessTools.Method(typeof(InspirationHandler), "CheckStartRandomInspiration");
        for (int i = 0; i < 200_000 && CountHeld("inspiration") == 0; i++) inspire.Invoke(two.mindState.inspirationHandler, null);
        Check(!two.Inspired, "the inspiration waits");
        Map.lordsStarter.TryStartRandomGathering();
        DebugSettings.alwaysSocialFight = true;
        bool fought = one.interactions.CheckSocialFightStart(InteractionDefOf.Insult, two);
        DebugSettings.alwaysSocialFight = false;
        Check(!fought && !one.InMentalState && !two.InMentalState, "the social fight waits, and the log does not claim one");
        var giver = Catalog.IllnessGivers.First(pair => pair.Key.defName == "HeartAttack");
        if (ModsConfig.BiotechActive)
        {
            var gene = one.genes.AddGene(DefDatabase<GeneDef>.GetNamed("DiseaseFree"), true);
            Check(!giver.Value.TryApply(one) && CountHeld("illness") == 0, "a heart attack that genes prevent is not held");
            one.genes.RemoveGene(gene);
        }
        var bionic = one.health.AddHediff(HediffDef.Named("BionicHeart"), one.RaceProps.body.AllParts.First(part => part.def.defName == "Heart"));
        Check(!giver.Value.TryApply(one) && CountHeld("illness") == 0, "nor one that a bionic heart prevents");
        one.health.RemoveHediff(bionic);
        Check(!giver.Value.TryApply(one) && !one.health.hediffSet.HasHediff(giver.Key), "the heart attack waits");
        var building = (Building)SpawnNear(ThingMaker.MakeThing(ThingDef.Named("Battery") is var battery && battery.HasComp(typeof(CompBreakdownable)) ? battery : AnyMachine), one.Position, 8);
        building.SetFaction(Faction.OfPlayer);
        var comp = building.GetComp<CompBreakdownable>();
        SetField("powerComp", comp, null); // So that it counts as running without power.
        for (int i = 0; i < 2_000_000 && CountHeld("breakdown") == 0; i++) comp.CheckForBreakdown();
        Check(!comp.BrokenDown, "the breakdown waits");
        var prisoner = SpawnNear(PawnGenerator.GeneratePawn(PawnKindDefOf.Pirate, Find.FactionManager.RandomEnemyFaction()), one.Position, 8);
        prisoner.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
        PrisonBreakUtility.StartPrisonBreak(prisoner);
        Check(!PrisonBreakUtility.IsPrisonBreaking(prisoner), "the prison break waits");
    }

    private static IEnumerable LiveScript()
    {
        Set.callLimit = int.Parse(Environment.GetEnvironmentVariable("UNWRITTEN_LIVE_CALLS") ?? "6");
        Set.service = Environment.GetEnvironmentVariable("UNWRITTEN_LIVE_SERVICE") ?? "claude";
        Set.model = Environment.GetEnvironmentVariable("UNWRITTEN_LIVE_MODEL") ?? "sonnet";
        Set.effort = Environment.GetEnvironmentVariable("UNWRITTEN_LIVE_EFFORT") ?? "low";
        Set.timeoutSeconds = Settings.Seconds(Set.effort);
        int plans = int.Parse(Environment.GetEnvironmentVariable("UNWRITTEN_LIVE_PLANS") ?? "3");
        var folder = Path.Combine(GenFilePaths.SaveDataFolderPath, "live");
        Directory.CreateDirectory(folder);
        int before = 0;
        for (int i = 1; i <= plans; i++)
        {
            if (i == 2)
            {
                var sad = OurPeople.First();
                WakeAll();
                Mood(sad, 0.01f);
                RollBreak(sad);
            }
            var clock = Stopwatch.StartNew();
            yield return PlanRound();
            Check(Master.AiInCharge && Master.Problem == null, $"plan {i}: {Set.CallsUsed - before} calls, {clock.Elapsed.TotalSeconds:0} s. {Master.Problem} {Master.Decisions.LastOrDefault()?.text}");
            before = Set.CallsUsed;
            File.WriteAllText(Path.Combine(folder, $"plan-{i}.txt"), string.Join("\n", PlanList.Select(item => $"{item.tick - NowTick} {item.title} {item.steps}")) + "\nSKY " + Commas(Master.Sky.Select(entry => entry.weather + entry.ticks)) + "\nNOTES " + Master.Notes + "\nREMARKS " + Commas(Master.Remarks.Waiting));
            for (int part = 0; part < 6; part++)
            {
                yield return Ticks(4 * GenDate.TicksPerHour);
                foreach (var question in LetterList.OfType<ChoiceLetter_Story>().ToList())
                {
                    question.OpenLetter();
                    yield return ShotThenClose<Dialog_NodeTreeWithFactionInfo>($"live-choice-{i}");
                    question.Choices.First(option => !option.disabled).action();
                }
            }
        }
        File.WriteAllLines(Path.Combine(folder, "log.txt"), Master.Log.Select(line => $"{line.tick} {line.text}"));
        File.WriteAllLines(Path.Combine(folder, "decisions.txt"), Master.Decisions.Select(line => $"{line.tick} {line.text}"));
        ShowStory();
        yield return Shot("live-story");
    }
}

[StaticConstructorOnStartup]
public static class TestEvents
{
    static TestEvents()
    {
        if (!GenCommandLine.CommandLineArgPassed("unwrittentest")) return;
        foreach (var (name, worker) in ((string, Type)[])[("Throws", typeof(IncidentWorker_Broken)), ("BadCheck", typeof(IncidentWorker_Broken)), ("Picky", typeof(IncidentWorker_Picky)),
            ("Odd", typeof(IncidentWorker_Odd)), ("OddRaid", typeof(IncidentWorker_OddRaid)), ("AnyQuest", typeof(IncidentWorker_GiveQuest))])
            DefDatabase<IncidentDef>.Add(new IncidentDef
            {
                defName = "UnwrittenTest_" + name, label = "UnwrittenTest_" + name, category = name == "OddRaid" ? IncidentCategoryDefOf.ThreatSmall : IncidentCategoryDefOf.Misc, baseChance = 0.0001f,
                targetTags = [IncidentTargetTagDefOf.Map_PlayerHome],
                workerClass = worker,
            });
    }
}

public class IncidentWorker_Broken : IncidentWorker
{
    public static bool CheckBreaks = true;
    protected override bool CanFireNowSub(IncidentParms parms) => def.defName != "UnwrittenTest_BadCheck" || !CheckBreaks ? true : throw new InvalidOperationException("broken check");
    protected override bool TryExecuteWorker(IncidentParms parms) => throw new InvalidOperationException("broken event");
}

public class QuestNode_Broken : RimWorld.QuestGen.QuestNode
{
    public static bool Throws;
    protected override bool TestRunInt(RimWorld.QuestGen.Slate slate) => true;
    protected override void RunInt()
    {
        RimWorld.QuestGen.QuestGen.quest.AddPart(new QuestPart_PawnsArrive { pawns = [null] });
        if (Throws) throw new InvalidOperationException("broken quest");
    }
}

public class IncidentWorker_Picky : IncidentWorker
{
    public static float Needs;
    public static readonly List<float> Dice = [], Fired = [];
    public static IIncidentTarget At;
    public static Action Then;

    protected override bool CanFireNowSub(IncidentParms parms)
    {
        Dice.Add(Rand.Value);
        return parms.points >= Needs;
    }

    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        Fired.Add(parms.points);
        At = parms.target;
        Find.UniqueIDsManager.GetNextSignalTagID(); // Without a new id, the mod would think that nothing came of the event.
        Then?.Invoke();
        return true;
    }
}

public class IncidentWorker_Odd : IncidentWorker
{
    public static float Chance = 1;
    public static Action<IncidentParms> Does;
    public override float BaseChanceThisGame => Chance;
    protected override bool CanFireNowSub(IncidentParms parms) => true;
    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        Does?.Invoke(parms);
        return true;
    }
}

public class IncidentWorker_OddRaid : IncidentWorker_RaidEnemy
{
    public static float Came;
    protected override bool CanFireNowSub(IncidentParms parms) => true;
    protected override void ResolveRaidPoints(IncidentParms parms) => parms.points = StorytellerUtility.DefaultThreatPointsNow(parms.target) * 3;
    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        ResolveRaidPoints(parms);
        Came = parms.points;
        Find.UniqueIDsManager.GetNextSignalTagID();
        return true;
    }
}
#endif
