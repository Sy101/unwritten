#if DEBUG
using System.Collections;
using System.Diagnostics;
using HarmonyLib;
using Verse.AI.Group;
using static Unwritten.SelfTest;

namespace Unwritten;

public static class CustomTest
{
    private static readonly string Idea = Environment.GetEnvironmentVariable("UNWRITTEN_LIVE_IDEA") ?? "";
    private static Workshop Workshop => Workshop.Current;
    private static Map Map => Find.CurrentMap;
    private static CustomEventsSettings Own => CustomEventsSettings.Current;

    private const string Asks = "public class Event : StoryEvent { public override void Start() => Ask(\"Still there?\", \"y\", \"Yes\"); }";

    private static string Code(string start, string more = "") => "public class Event : StoryEvent { public override void Start() { " + start + " } " + more + " }";

    private static RunningEvent Begin(string code, string title)
    {
        EventBuilder.Approve(code);
        return Workshop.Start(EventBuilder.Fingerprint(code), title, Map);
    }

    private static void Write(string code, string lookups = "[]") => Say(new JsonObject { ["look_up"] = JsonNode.Parse(lookups), ["code"] = code });
    private static void Propose(string title, string idea = "x", int days = 9) => Workshop.Add(new Draft { id = Master.NextId(), title = title, idea = idea, due = NowTick + days * GenDate.TicksPerDay });
    private static void GiveUpDrafts() => Workshop.Cancel([.. Workshop.Drafts.Select(draft => draft.id)]);
    private static void Later() => Find.TickManager.DebugSetTicksGame(NowTick + 6 * GenDate.TicksPerHour);

    public static void Prepare()
    {
        string[] arguments = Environment.GetCommandLineArgs();
        if (arguments.Any(each => each.StartsWith("-unwritten"))) Own.welcomed = true;
        if (arguments.Contains("-unwrittenlive") && Idea != "") Other = LiveIdea;
        else if (arguments.Contains("-unwrittencustom")) Other = Saved != null ? WithAddOn : CustomEvents;
        if (!Rehearsal.On || Environment.GetEnvironmentVariable("UNWRITTEN_NOISE") is not { } noise) return;
        Noise = noise.Split(' ');
        LoseTime();
        new Harmony("Unwritten.CustomTest").Patch(AccessTools.Method(typeof(TickManager), nameof(TickManager.DoSingleTick)), postfix: new(MakeNoise));
    }

    private static string[] Noise;

    private static void LoseTime()
    {
        var clock = AccessTools.Field(typeof(Rehearsal), "Clock").GetValue(null);
        var start = AccessTools.Field(typeof(Stopwatch), "_startTimeStamp");
        start.SetValue(clock, (long)start.GetValue(clock) - 20 * 60 * Stopwatch.Frequency);
    }

    // Plays the colony, other mods and a slow computer in the hidden copy.
    private static void MakeNoise()
    {
        int passed = NowTick - int.Parse(Noise[1]);
        if (Noise[0] == "slow")
        {
            if (passed == 3000) LoseTime();
            return;
        }
        var map = Find.Maps.Find(each => each.uniqueID == int.Parse(Noise[2]));
        if (Noise[0] == "queue")
        {
            if (DefDatabase<IncidentDef>.GetNamedSilentFail("UnwrittenTest_Queue") == null) DefDatabase<IncidentDef>.Add(new IncidentDef { defName = "UnwrittenTest_Queue", label = "queue", category = IncidentCategoryDefOf.Misc, workerClass = typeof(IncidentWorker_Picky), targetTags = [IncidentTargetTagDefOf.Map_PlayerHome] });
            IncidentWorker_Picky.Then = () =>
            {
                var late = Leaders().ElementAt(2);
                LongEventHandler.QueueLongEvent(() => GenSpawn.Spawn(late, map.Center, map), null, doAsynchronously: false, null);
            };
            return;
        }
        if (passed == 600) foreach (var pawn in map.mapPawns.AllPawnsSpawned.Where(pawn => pawn.HostileTo(Faction.OfPlayer)).ToList()) pawn.Kill(null);
        if (passed == 5000) Log.ErrorOnce("[Some Other Mod] Could not find a stall for a cow.", 0x51A2);
        if (passed == 7400) // In the air during the event's next call, and with somebody from the world.
        {
            var foes = Leaders().First().Faction;
            var raid = Enumerable.Range(0, 12).Select(_ => PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Pirate, foes))).Append(foes.leader).ToList();
            var spot = CellFinder.RandomEdgeCell(map);
            DropPodUtility.DropThingsNear(spot, map, raid);
            LordMaker.MakeNewLord(foes, new LordJob_DefendPoint(spot), map, raid); // Without one they leave at once.
        }
        if (passed == 7000) GenSpawn.Spawn(Leaders().ElementAt(1), CellFinder.RandomEdgeCell(map), map);
        if (passed == 8000) PlaceNear(ThingDefOf.Gold, 300, map.Center, map);
    }

    private static IEnumerable<Pawn> Leaders() => Find.FactionManager.AllFactionsVisible.Where(faction => faction.HostileTo(Faction.OfPlayer) && faction.def.humanlikeFaction && faction.leader is { Spawned: false }).Select(faction => faction.leader);

    private static IEnumerable CustomEvents()
    {
        Set.program = FakeProgram;
        (Set.callLimit, Set.timeoutSeconds, Own.customModel, Own.repairModel, Own.repairEffort) = (1000, 5, "claude-haiku-5-5", "claude-sonnet-5-6", "high");
        (Set.service, Own.service) = ("claude-key", "claude-key");
        Login("api_key");
        Set.Key = "sk-not-for-the-copy";

        (Set.welcomed, Own.welcomed) = (false, false);
        yield return Frames(40);
        bool waits = Find.WindowStack.IsOpen<Dialog_Welcome>() && !Find.WindowStack.IsOpen<Dialog_CustomEvents>();
        CloseWindow<Dialog_Welcome>();
        yield return Frames(40);
        var notice = Find.WindowStack.WindowOfType<Dialog_CustomEvents>();
        Check(waits && notice != null && notice.height > 100 && notice.height <= notice.Room, $"the add-on's window comes after the welcome, and its text fits: {notice?.height:0} of {notice?.Room:0}");
        yield return Shot("custom-welcome", 0);
        notice?.Close(false);
        yield return Frames(5);
        Check(!Find.WindowStack.IsOpen<Dialog_CustomEvents>() && LoadedModManager.ReadModSettings<CustomEventsSettings>(CustomEventsMod.Instance.Content.FolderName, nameof(CustomEventsMod)).welcomed, "once closed, it never comes again");

        yield return QuietPlan();
        Check(!File.ReadAllText(Path.Combine(Fake, "args-001.txt")).Contains("in_days") && !LastReport.Contains("CUSTOM EVENTS"), "switched off, custom events are not offered");
        Own.customEvents = true;
        Own.Write();
        Set.Write();
        string[] strange = ["Mod_Unknown_Settings.xml", "Unknown/keys.xml"];
        foreach (string name in strange)
        {
            string path = Path.Combine(GenFilePaths.ConfigFolderPath, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, $"<a>{Set.Key}</a>");
        }

        Say(Answer("[]", ""","custom":{"missing":"","title":"A raid","in_days":3,"why":"x","idea":"Raiders come."}"""));
        yield return PlanRound();
        Check(Workshop.Drafts.Count == 0, "an idea without a reason why nothing else can do it is not taken");

        Master.ToKnow = "No insect attacks.";
        Say(Answer("[]", ""","custom":{"missing":"No step can bring in a hurt stranger.","title":"The hunted stranger","in_days":1,"why":"Mercy has a price.","idea":"A hurt stranger asks for shelter.\nThose who hunt them get in touch soon after."}"""));
        Write("", """["PawnGenerator","ThingDef: steel","Settings"]""");
        Write(Code("System.IO.File.Delete(\"x\"); Def<ThingDef>(\"Steeel\");"));
        Write(Code("Def<ThingDef>(\"Steeel\"); End();"));
        Write(Code("", "public override void EveryHour() { if (HoursPassed > 30) Letter(Kept<Pawn>(\"nobody\").LabelShort, \"x\"); }"));
        Write("```csharp\nusing System;\n" + EventProtocol.WriterExample + "\n```");
        yield return PlanRound();
        Check(Workshop.Drafts.Count == 1 && Workshop.Drafts[0].due - NowTick > 2.9f * GenDate.TicksPerDay, "the idea is taken, and never for sooner than three days");
        Set.callLimit = Set.CallsUsed + 1;
        yield return Frames(5);
        Check(Workshop.Status.StartsWith("waiting: half") && Asked == 3, "half of the requests are left for planning: " + Workshop.Status);
        for (int i = 0; i < 3; i++)
        {
            Workshop.Stop();
            yield return Frames(2);
        }
        Check(Workshop.Drafts.Count == 1 && Workshop.Drafts[0].tries == 0, "waiting does not count as a try, however often the game is loaded");
        Set.callLimit = 1000;
        Set.askFirst = true;
        Workshop.Stop();
        yield return Frames(5);
        Check(Workshop.AwaitsClick && Master.AwaitsClick && Workshop.Drafts[0].tries == 0 && Asked == 3, "a custom event waits for the player's click too: " + Workshop.Status);
        Own.customEvents = false;
        bool silent = Workshop.Progress == "" && !Workshop.Upcoming.Any();
        Own.customEvents = true;
        Check(silent && Workshop.Progress != "" && Workshop.Upcoming.Any() && Workshop.Drafts.Count == 1, "switched off, the Story tab doesn't promise one, but it is kept");
        string now = Set.service;
        Set.service = "mistral";
        yield return Frames(5);
        Check(Workshop.Drafts.Count == 1 && !Master.AwaitsClick, "while the player sets up another service, it is kept and can't be sent");
        Set.service = now;
        yield return Frames(5);
        Check(Workshop.AwaitsClick, "and then it waits again");
        Login("none"); // A refused request uses up none of the answers below.
        Master.Click();
        yield return Frames(5);
        Check(!Workshop.AwaitsClick, "and goes on after it: " + Workshop.Status);
        while (!Workshop.Status.StartsWith("waiting:")) yield return 0;
        for (int i = 0; i < 2; i++)
        {
            Workshop.Stop();
            yield return Frames(5);
            Workshop.Click();
            yield return Frames(5);
            while (Workshop.Drafts.Count > 0 && !Workshop.Status.StartsWith("waiting:")) yield return 0;
        }
        Check(Workshop.Drafts.Count == 1 && Workshop.Drafts[0].tries == 0, $"signed out, it is not given up either, however often the game is loaded: {Workshop.Status}. {LastDecision}");
        var clock = Stopwatch.StartNew();
        var (got, model) = (new List<string>(), Set.model);
        using (UseLocal(got, () => new JsonObject { ["look_up"] = new JsonArray("ThingDef: gold"), ["code"] = "" }))
        {
            Later();
            yield return Frames(5);
            Check(Workshop.AwaitsClick && Workshop.Drafts[0].tries == 0 && got.Count == 0, "with another service, one that waits to try again goes on with that one, and asks first: " + Workshop.Status);
            Workshop.Click();
            while (Workshop.AwaitsClick) yield return 0;
            Check(Workshop.Drafts[0].tries == 1, "a request counts as a try before its answer is there, so one that is interrupted does too");
            yield return Frames(5);
            while (!Workshop.AwaitsClick && clock.Elapsed.TotalSeconds < 30) yield return 0;
            Check(got.FirstOrDefault() is { } sent && sent.Contains("No insect attacks.") && sent.Split(Protocol.ToKnowTitle).Length == 3, "who writes it gets what the player wants the storyteller to know, and the rules for it");
            Check(got.Count == 1 && got[0].StartsWith("Bearer local-key") && got[0].Contains("=== IDEA ===") && Workshop.Drafts[0].tries == 1 && Asked == 3, $"it gets the whole talk with its own key, and the old one is not asked again: {got.Count} requests, {Workshop.Status}");
            (Set.Key, Set.service, Set.model, Set.address) = ("", now, model, Service.LocalAddress);
        }
        string program = Set.program;
        Set.program = "nowhere.exe";
        Set.askFirst = false;
        yield return Frames(5);
        string lost = Workshop.Status;
        Set.program = program;
        clock.Restart();
        for (int i = 0; i < 2; i++)
        {
            Later();
            yield return Frames(5);
            while (Workshop.Drafts.Count > 0 && !Workshop.Status.StartsWith("waiting:") && clock.Elapsed.TotalSeconds < 30) yield return 0;
        }
        Check(lost.Contains("was not found") && Workshop.Status.Contains("not signed in"), $"a program that is corrected meanwhile is used: {lost}, then {Workshop.Status}");
        Check(Workshop.Drafts.Count == 1 && Workshop.Status.Contains("not signed in"), "signed out, an idea waits and is not given up: " + Workshop.Status);
        Login("api_key");
        Later();
        yield return Frames(5);
        Check(Workshop.Drafts.Count == 1 && Workshop.Drafts[0].tries == 1, "a request that is sent does");
        clock.Restart();
        bool shown = false;
        while (Workshop.Drafts.Count > 0 && clock.Elapsed.TotalMinutes < 12 && !Workshop.Status.StartsWith("waiting:"))
        {
            if (!shown && Workshop.Status == "in rehearsal" && !LongEventHandler.AnyEventNowOrWaiting)
            {
                shown = true;
                ShowStory();
                (MainTabWindow_Story.page, MainTabWindow_Story.spoilers) = (MainTabWindow_Story.Page.Plans, true);
                yield return Shot("custom-rehearsal");
                CloseStory();
                string own = GenFilePaths.ConfigFolderPath, copy = Path.Combine(Path.GetTempPath(), "Unwritten-rehearsal-" + Environment.ProcessId, "Config");
                int With(string folder) => Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Count(file => File.ReadAllText(file).Contains(Set.Key));
                Check(With(own) == 1 + strange.Length && With(copy) == 0, $"API keys are not copied for the rehearsal: {With(own)} files with one, {With(copy)} copied");
                Check(Directory.GetFiles(copy, "Mod_*_CustomEventsMod.xml").Any(file => File.ReadAllText(file).Contains("<customEvents>True<")), "but the settings of a mod that can't go online are: " + Commas(Directory.GetFiles(copy).Select(Path.GetFileName)));
                foreach (string name in strange) File.Delete(Path.Combine(own, name));
            }
            yield return 0;
        }
        var prompts = FakeFiles("prompt").Skip(1).Select(File.ReadAllText).ToList();
        string Prompt(int index) => prompts.ElementAtOrDefault(index) ?? "";
        Check(prompts.Count > 6 && Set.UsageDetails.Contains($": {(prompts.Count + 1) * 12_000:N0} tokens sent"), $"every request for a custom event is in the cost: {prompts.Count + 1} requests. {Set.Usage} {Set.UsageDetails}");
        Check(Prompt(2).Split("=== IDEA ===").Length == 2 && Prompt(2).Contains("Gold (gold)"), "back with the first service, the talk goes on where the other one left it");
        Check(Prompt(3).Contains("static Pawn GeneratePawn(") && Prompt(3).Contains("Steel (steel)") && Prompt(3).Contains("not an allowed type"), "lookups show what the game offers, and nothing else");
        Check(Prompt(4).Contains("System.IO.File.Delete is not allowed"), "forbidden code is sent back");
        Check(UsedModels().Skip(3).Take(3).SequenceEqual(["claude-haiku-5-5 medium", "claude-haiku-5-5 medium", "claude-sonnet-5-6 high"]), "writing and fixing each use their own model and reasoning level: " + Commas(UsedModels()));
        Check(Prompt(5).Contains("no ThingDef called") && Prompt(5).Contains("Did you mean: Steel"), "a name the game doesn't have is sent back");
        Check(Prompt(6).Contains("PROBLEMS IN THE REHEARSAL") && Prompt(6).Contains("NullReferenceException"), "a mistake that only shows after hours is found in the rehearsal: " + Prompt(6).Split("PROBLEMS IN THE REHEARSAL").Last().Split('\n').ElementAtOrDefault(1));
        var item = Master.Plans.FirstOrDefault(Workshop.IsCustom);
        Check(item != null, $"the good one passes and is planned, after {clock.Elapsed.TotalSeconds:0} s: {item?.steps} {Workshop.Status} {string.Join(" / ", Master.Decisions.TakeLast(2).Select(line => line.text))}");
        if (item == null) yield break;
        Check(!Workshop.WantsIdea, "the next idea is a while off");
        GameDataSaveLoader.SaveGame("unwritten-custom");
        yield return Load("unwritten-custom");
        item = Master.Plans.FirstOrDefault(Workshop.IsCustom);
        Check(item != null && item.mapId == Map.uniqueID, "it is still planned after saving and loading, for the colony it was thought of for");
        if (item == null) yield break;

        item.tick = NowTick;
        (item.steps, item.promised) = (item.steps.Replace("\"threat\":false", "\"threat\":true"), true); // Whether the rehearsal saw enough enemies is chance.
        yield return Ticks(120);
        while (LongEventHandler.AnyEventNowOrWaiting) yield return 0;
        yield return Frames(5);
        Check(Workshop.Running.Count == 1 && Letter("Someone at the edge") != null, "it begins");
        Check(Master.RareTicks(Map, []).Any(rare => rare.what == Rare.BigThreat && Math.Abs(rare.tick - NowTick) < 1000), "its enemies count as a big threat, so the next one keeps its distance");
        Check(File.Exists(GenFilePaths.FilePathForSavedGame("Before a custom event")), "the game was saved just before");
        string before = File.ReadAllText(GenFilePaths.FilePathForSavedGame("Before a custom event"));
        Check(!before.Contains("<what>custom event") && !before.Contains("Mercy has a price") && Master.Threats.Any(threat => threat.what.StartsWith("custom event")) && Master.Decisions.Any(line => line.text.Contains("Mercy has a price")), "that save knows nothing of its threat or its reason, but this game does");
        GameDataSaveLoader.SaveGame("unwritten-custom");
        Check(!File.ReadAllText(GenFilePaths.FilePathForSavedGame("unwritten-custom")).Contains("override void"), "the save holds no code");
        yield return Load("unwritten-custom");
        var run = Workshop.Running.FirstOrDefault();
        Check(run?.memory.Count == 1, "it goes on after loading");
        if (run == null) yield break;
        run.startTick -= GenDate.TicksPerHour;
        yield return Ticks(GenDate.TicksPerHour + 100);
        var question = Workshop.Questions.FirstOrDefault();
        Check(question?.Choices.Count() == 3, "its question comes: " + question?.Label.Resolve());
        // test.ps1 loads this save without the add-on, so it needs one of everything.
        var draft = new Draft { id = Master.NextId(), title = "Only a draft", idea = "x", due = NowTick + 9 * GenDate.TicksPerDay };
        var planned = Master.Schedule("Planned for later", [new JsonObject { ["do"] = "custom", ["name"] = run.code, ["text"] = "x", ["threat"] = false }], NowTick + 5 * GenDate.TicksPerDay);
        Workshop.Add(draft);
        GameDataSaveLoader.SaveGame("unwritten-with");
        Workshop.Cancel([draft.id]);
        PlanList.Remove(planned);
        question?.OpenLetter();
        yield return ShotThenClose<Dialog_NodeTreeWithFactionInfo>("custom-choice");
        question?.Choices.ElementAt(1).action();
        Check(Letter("They came") != null && Map.mapPawns.AllPawnsSpawned.Any(pawn => pawn.HostileTo(Faction.OfPlayer)), "the answer has its consequence: enemies are here");
        yield return Shot("custom-attack");

        string plain = Code("var who = Colonists[0]; string name = who.LabelShort + \" #\" + who.thingIDNumber; Letter(\"Told \" + name, name); Ask(\"Asked \" + name, name, \"\ud83d\udcb0 Thank \" + name, \"No\");", "public override void Answered(string option) { Memory[\"said\"] = option; }");
        var talked = Begin(plain, "Numbers");
        var thanks = Letter("Asked ") as ChoiceLetter_Custom;
        string words = string.Join(" / ", new[] { Letter("Told "), thanks }.OfType<ChoiceLetter>().Select(letter => $"{letter.Label.Resolve()} / {letter.title} / {letter.Text.Resolve()}")) + " / " + OptionText(thanks?.Choices.First());
        thanks?.Choices.First().action();
        Check(words.Contains("Told ") && words.Contains("Thank ") && !words.Contains('#') && talked.memory["said"].StartsWith("\ud83d\udcb0 Thank ") && talked.memory["said"].Contains('#'), "people's numbers are not shown, but the event still gets the option as it wrote it, emoji included: " + words);
        Check(RunningEvent.Savable("\ud83d\udcb0a\ud83d\0b\udcb0") == "\ud83d\udcb0ab", "half an emoji can't be saved and is dropped, a whole one stays");

        var enemy = Find.FactionManager.AllFactionsVisible.First(faction => !faction.defeated && faction.def.humanlikeFaction && faction.HostileTo(Faction.OfPlayer));
        bool MayAttack() => Begin(Code("Memory[\"foes\"] = string.Join(\"|\", Enemies.Select(foe => foe.Name)); End();"), "Foes").memory["foes"].Split('|').Contains(enemy.Name);
        bool free = MayAttack();
        Master.StartTruce(enemy, NowTick + 3 * GenDate.TicksPerDay);
        Check(free && !MayAttack(), "an event is not offered an enemy that has a truce");
        Master.Truces.Clear();

        var blank = (ChoiceLetter_Custom)LetterMaker.MakeLetter("Nothing to choose", "x", DefDatabase<LetterDef>.GetNamed("Unwritten_CustomChoice"));
        CloseEmpty(blank, () =>
        {
            blank.options = [" "];
            Check(blank.Choices.Count(option => !option.disabled) == 2, "a question with only a blank choice has a way out that can be seen");
            blank.options = [];
        });

        RunSteps("Not from here", $$"""{"do":"custom","name":"{{new string('A', 64)}}"}""");
        Check(Workshop.Running.All(one => one.title != "Not from here") && LastDecision.Contains("has not tested it"), "code this computer never tested is not started");
        foreach (string bad in (string[])["while (true) { }", "Again();", "Letter(Kept<Pawn>(\"x\").LabelShort, \"\");", "Ask(\"x\", \"y\", \" \", null);"])
        {
            clock.Restart();
            Begin(Code(bad, "void Again() { Again(); }"), "Broken");
            Check(Workshop.Running.All(one => one.title != "Broken") && clock.Elapsed.TotalSeconds < 8 && LastDecision.Contains("was stopped"), $"stopped without harm in {clock.Elapsed.TotalSeconds:0.0} s: {bad}");
        }
        var (best, worst) = (Sword(QualityCategory.Legendary, OurPeople[0].Position), Sword(QualityCategory.Awful, OurPeople[0].Position));
        Begin(Code("Take(Def<ThingDef>(\"MeleeWeapon_LongSword\"), 1); End();"), "Price");
        Check(!best.Destroyed && worst.Destroyed, "an event's price takes the least valuable first");
        best.Destroy();

        var endless = Begin(Asks, "Endless");
        yield return Ticks(120);
        bool asked = Letter("Still there?") != null;
        endless.startTick -= RunningEvent.MaxDays * GenDate.TicksPerDay;
        yield return Ticks(120);
        Check(asked && !Workshop.Running.Contains(endless) && Letter("Still there?") == null && Master.Decisions.Any(line => line.text.Contains("\"Still there?\" was withdrawn")), "an event that ends at its time limit takes its question with it");
        MainTabWindow_Story.page = MainTabWindow_Story.Page.Decisions;
        yield return StoryShot("custom-decisions");
        ShowSettings();
        OurMod.page = UnwrittenMod.Page.Advanced;
        Check(CustomEventsMod.Instance.SettingsCategory() == "", "the add-on has no settings page of its own");
        foreach (bool on in (bool[])[true, false])
        {
            (Own.customEvents, OurMod.typing) = (on, on ? "Fix custom events" : null);
            yield return Frames(40);
            ScreenshotTaker.TakeNonSteamShot(on ? "custom-settings" : "custom-settings-off");
            Check(OurMod.height > 100 && OurMod.height <= (on ? 700 : 600), $"the Advanced settings have room for the add-on, switched {(on ? "on" : "off")}: {OurMod.height:0}");
            yield return Frames(20);
        }
        Set.service = "codex";
        Check(Own.Writing.model == Set.Model && Own.Repairing.model == Set.Model, "a model of another service is not used");
        (Own.service, Own.customModel, Own.customEffort, Own.repairModel, Own.repairEffort) = ("codex", "", "xhigh", "gpt-6.3-astra", "high");
        Own.Write();
        var loaded = LoadedModManager.ReadModSettings<CustomEventsSettings>(CustomEventsMod.Instance.Content.FolderName, nameof(CustomEventsMod));
        Check(loaded.Writing == (Set.Model, "xhigh", TimeSpan.FromSeconds(840)) && loaded.Repairing == ("gpt-6.3-astra", "high", TimeSpan.FromSeconds(480)), $"the settings are still there after a restart: {loaded.Writing}, {loaded.Repairing}");
        Set.service = "claude";
        Check(Own.Writing.model == "opus" && Own.Repairing.model == "opus", "and not used for another service");
        (Set.service, Own.service, Own.address, Own.customModel) = ("local", "local", Set.address, "coder:30b");
        bool kept = Own.Writing.model == "coder:30b";
        Own.address = "http://localhost:1/v1";
        Check(kept && Own.Writing.model == Set.Model, "nor for another program on this computer");
        (Set.service, Own.service, Own.address, Own.customModel) = ("claude", "codex", null, "");
        Own.customEvents = true;
        CloseSettings();
        Workshop.Start(EventBuilder.Fingerprint(plain), "Numbers", Map);
        Own.customEvents = false;
        yield return Ticks(120);
        Check(Workshop.Running.Count == 0, "switching it off ends what is going on");
        yield return OtherServices();

        var harmony = new Harmony("Unwritten.CustomTest");
        harmony.Patch(AccessTools.Method(typeof(EventWriter), "Report"), new(Break));
        Own.customEvents = true;
        Workshop.Add(new Draft { id = -4, title = "Never begun", idea = "x", due = NowTick + 3 * GenDate.TicksPerDay });
        Workshop.Update();
        Own.customEvents = false;
        harmony.UnpatchAll(harmony.Id);
        Check(Workshop.Drafts.Count == 0 && LastDecision.Contains("Never begun"), "a custom event that breaks before it is written is given up: " + LastDecision);
        yield return OlderSave();
        yield return Rehearsals();
    }

    private static IEnumerable OlderSave()
    {
        var harmony = new Harmony("Unwritten.CustomTest");
        void Patch() => harmony.Patch(AccessTools.Method(typeof(RehearsalRun), nameof(RehearsalRun.Poll)), new(PassAtOnce));
        Patch();
        string own = Set.service;
        Set.service = "claude-key";
        Set.Key = "sk-older-save";
        SetField("nextPlanTick", Master, int.MaxValue);
        Own.customEvents = true;
        const string Title = "An old friend", Idea = "They come back.\nThey want \"silver\".";
        string code = Code("Letter(\"Hello\", \"x\"); End();"), bad = Code("Letter(Kept<Pawn>(\"x\").LabelShort, \"\");");
        string Ready() => Master.Plans.FirstOrDefault(item => item.title.English == Title && Workshop.IsCustom(item))?.steps;
        IEnumerable Finish()
        {
            Write(code);
            Set.askFirst = false;
            var clock = Stopwatch.StartNew();
            while (Workshop.Drafts.Count > 0 && clock.Elapsed.TotalSeconds < 60) yield return 0;
            foreach (string unused in Directory.GetFiles(Fake, "answer-*.json")) File.Delete(unused);
        }

        GiveUpDrafts();
        PlanList.Clear();
        Propose(Title, Idea);
        GameDataSaveLoader.SaveGame("unwritten-older");
        Workshop.Drafts[0].tries = 2;
        GameDataSaveLoader.SaveGame("unwritten-interrupted");
        Workshop.Drafts[0].tries = 0;
        int asked = Asked;
        yield return Finish();
        string steps = Ready();
        Check(steps?.Contains("\"threat\":true") == true && Asked == asked + 1, $"an event is written and planned with one request: {steps}, {Asked - asked} requests");
        foreach (string save in (string[])["unwritten-older", "unwritten-interrupted"])
        {
            asked = Asked;
            Set.askFirst = true;
            yield return Load(save);
            yield return Finish();
            Check(steps != null && Ready() == steps && Asked == asked, $"after loading {save}, the finished event is used and not paid for again: {Ready()}, {Asked - asked} requests. {LastDecision}");
        }

        string file = Path.Combine(GenFilePaths.ConfigFolderPath, "Unwritten", "Events", EventBuilder.Fingerprint(code) + ".cs");
        var (world, id, due) = (Find.World.info.persistentRandomValue, Master.NextId(), NowTick + 9 * GenDate.TicksPerDay);
        foreach (var (what, change) in new (string, Action<Draft>)[]
        {
            ("no change", null),
            ("another idea", draft => draft.idea = "They stay away."),
            ("another colony", _ => Find.World.info.persistentRandomValue++),
            ("other wishes of the player", _ => Master.ToKnow = "No old friends."),
            ("another version of the game", _ => harmony.Patch(AccessTools.PropertyGetter(typeof(VersionControl), nameof(VersionControl.CurrentVersionStringWithRev)), postfix: new(OtherVersion))),
            ("code that is not allowed", draft => EventBuilder.Finish(EventBuilder.KeyOf(draft), Code("System.IO.File.Delete(\"x\");"), false)),
            ("a name the game does not have", draft => EventBuilder.Finish(EventBuilder.KeyOf(draft), Code("Def<ThingDef>(\"Steeel\"); End();"), false)),
            ("a changed code file", _ => File.AppendAllText(file, " ")),
            ("a damaged note about it", draft => File.WriteAllText(Path.ChangeExtension(file.Replace(EventBuilder.Fingerprint(code), EventBuilder.KeyOf(draft)), "txt"), "True")),
            ("a run that went wrong", draft => { EventBuilder.Finish(EventBuilder.KeyOf(draft), bad, false); Begin(bad, "Broken"); }),
        })
        {
            PlanList.Clear();
            Workshop.Add(new Draft { id = id, title = Title, idea = Idea, due = due });
            EventBuilder.Finish(EventBuilder.KeyOf(Workshop.Drafts[0]), code, true);
            change?.Invoke(Workshop.Drafts[0]);
            asked = Asked;
            yield return Finish();
            Check(Ready() != null && Asked - asked == (change == null ? 0 : 1), $"{what}: a finished event is {(change == null ? "used" : "written anew")}: {Asked - asked} requests. {LastDecision}");
            (Find.World.info.persistentRandomValue, Master.ToKnow) = (world, "");
            harmony.UnpatchAll(harmony.Id);
            Patch();
        }
        harmony.UnpatchAll(harmony.Id);
        PlanList.Clear();
        (Set.Key, Set.service, Own.customEvents) = ("", own, false);
        Set.Write(); // An answer above saved them with this service, and test.ps1 starts the game again.
    }

    private static bool PassAtOnce(RehearsalRun __instance, ref bool __result)
    {
        AccessTools.Property(typeof(RehearsalRun), nameof(RehearsalRun.Threat)).SetValue(__instance, true);
        __result = true;
        return false;
    }

    private static void OtherVersion(ref string __result) => __result += " other";

    private static IEnumerable Rehearsals()
    {
        Check(RehearsalRun.Refusal(@"D:\a=b\Temp\") != null && RehearsalRun.Refusal(@"D:\a b\Temp\") == null, "no rehearsal starts where the game would ignore the hidden copy's own folder");
        Check(Rehearsal.InOwnFolder(@"D:\Temp\Unwritten-rehearsal-12", "12") && !Rehearsal.InOwnFolder(GenFilePaths.SaveDataFolderPath, "12") && !Rehearsal.InOwnFolder(@"D:\Temp\Unwritten-rehearsal-", null), "a hidden copy knows whether it is in its own folder");

        var away = SecondColony();
        yield return 0;
        SpawnNear(PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer), away.Center, 10, away);
        Own.customEvents = true;
        Begin(Asks, "Another event");

        RehearsalRun run = null;
        IEnumerable Rehearse(string code, string noise, Action saved = null)
        {
            Environment.SetEnvironmentVariable("UNWRITTEN_NOISE", noise == null ? null : $"{noise} {NowTick + 6 * GenDate.TicksPerHour} {away.uniqueID}");
            run = new RehearsalRun(code, "Rehearsed", away.uniqueID);
            var clock = Stopwatch.StartNew();
            while (!run.Poll() && clock.Elapsed.TotalMinutes < 5)
            {
                if (FieldOf("starting", run) != null) { saved?.Invoke(); saved = null; }
                yield return 0;
            }
            run.Dispose();
            Environment.SetEnvironmentVariable("UNWRITTEN_NOISE", null);
        }
        string Found() => $"broken \"{run.Broken}\", threat {run.Threat}, problems: {string.Join(" | ", run.Problems)}";

        var enemy = Find.FactionManager.AllFactionsVisible.First(faction => !faction.defeated && faction.def.humanlikeFaction && faction.HostileTo(Faction.OfPlayer));
        Master.StartTruce(enemy, NowTick + 3 * GenDate.TicksPerDay);
        yield return Rehearse(Code($$"""
            Faction foes = Enemies.First(faction => faction.Name == "{{enemy.Name}}");
            Pawn foe = PawnGenerator.GeneratePawn(new PawnGenerationRequest(Def<PawnKindDef>("Drifter"), foes));
            Thing gold = ThingMaker.MakeThing(ThingDefOf.Gold);
            gold.stackCount = 300;
            foe.inventory.innerContainer.TryAdd(gold);
            GenSpawn.Spawn(foe, CellFinder.RandomClosewalkCellNear(Map.Center, Map, 20), Map);
            LordMaker.MakeNewLord(foes, new LordJob_AssaultColony(foes), Map, new List<Pawn> { foe });
            """, """
            public override void EveryHour()
            {
                if (HoursPassed < 5) return;
                Letter("They came to map " + Map.uniqueID, "x");
                End();
            }
            """), "others");
        Check(run.Broken == null && run.Problems.Count == 0, "a good event is not blamed for what its enemies drop, what the colony makes, enemies and errors that come without it, or another event's question: " + Found());
        Check(run.Threat, "a raid that is beaten within its first hour is still a threat, also by an enemy whose truce may be over by then");
        Master.Truces.Clear();
        Check(Log.Messages.LastOrDefault(line => line.text.Contains("Rehearsal of \"Rehearsed\""))?.text.Contains("They came to map " + away.uniqueID) == true, "it is rehearsed in the colony it was thought of for");

        yield return Rehearse(Code("""
            Thing gold = ThingMaker.MakeThing(ThingDefOf.Gold);
            gold.stackCount = 300;
            DropPodUtility.DropThingsNear(Map.Center, Map, new List<Thing> { gold });
            for (int i = 0; i < 10; i++) GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Hive), CellFinder.RandomClosewalkCellNear(Map.Center, Map, 30), Map);
            Pawn guest = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.SpaceRefugee));
            GenSpawn.Spawn(guest, Map.Center, Map);
            GenSpawn.Spawn(guest, Map.Center, Map);
            """), null);
        Check(run.Problems.Any(problem => problem.Contains("too generous")) && run.Problems.Any(problem => problem.Contains("too strong") && problem.Contains("Megaspider")) && run.Problems.Any(problem => problem.Contains("reported an error")), "gifts in drop pods, enemies out of its hives and its own errors are found: " + Found());

        var names = Leaders().Take(3).Select(leader => leader.Faction.Name).ToList();
        yield return Rehearse(Code("""
            List<Pawn> leaders = Find.FactionManager.AllFactionsVisible.Where(faction => faction.HostileTo(Faction.OfPlayer) && faction.def.humanlikeFaction && faction.leader != null).Select(faction => faction.leader).ToList();
            IncidentDef queue = Def<IncidentDef>("UnwrittenTest_Queue");
            queue.Worker.TryExecute(StorytellerUtility.DefaultParmsNow(queue.category, Map));
            GenSpawn.Spawn(leaders[0], CellFinder.RandomClosewalkCellNear(Map.Center, Map, 20), Map);
            LordMaker.MakeNewLord(leaders[0].Faction, new LordJob_AssaultColony(leaders[0].Faction), Map, new List<Pawn> { leaders[0] });
            DropPodUtility.DropThingsNear(Map.Center, Map, new List<Thing> { leaders[1] });
            """), "queue");
        Check(names.Count == 3 && names.All(name => run.Problems.Any(problem => problem.Contains("too strong") && problem.Contains(name))), $"enemies the event brings in from the world count, on foot, in a pod or a moment later, those of {Commas(names)}: {Found()}");

        yield return Rehearse(Code("", """
            public override void EveryHour() { if (HoursPassed >= 4 && Memory.TryAdd("asked", "yes")) Ask("A voice", "y", "Yes", "No"); }
            public override void Answered(string option) => End();
            """), "slow");
        Check(run.Problems.Count == 0 && run.Broken?.Contains("in time") == true, "when the time runs out before the question, the event is not blamed: " + Found());

        string colony = Path.Combine(Path.GetTempPath(), RehearsalRun.NameFor(Environment.ProcessId.ToString()), "Saves", "autostart.rws");
        var wait = Stopwatch.StartNew();
        yield return Rehearse(Asks, null, () => File.WriteAllText(colony, File.ReadAllText(colony)[..100_000]));
        Check(run.Broken != null && run.Problems.Count == 0 && wait.Elapsed.TotalMinutes < 4, $"a hidden copy that can't load the colony ends at once, after {wait.Elapsed.TotalSeconds:0} s: {Found()}");
    }

    private static void Break() => throw new InvalidOperationException("broken report");

    private static IEnumerable OtherServices()
    {
        string quiet = Code("Letter(\"Quiet\", \"x\"); End();");
        var (own, model) = (Set.service, Set.model);
        var (got, clock) = (new List<string>(), Stopwatch.StartNew());
        IEnumerable Until(Func<bool> done, int seconds)
        {
            clock.Restart();
            while (!done() && clock.Elapsed.TotalSeconds < seconds) yield return 0;
        }
        void Paid() => (Set.service, Set.model) = ("claude-key", model);
        string Cost()
        {
            string now = Set.service;
            Set.service = "claude-key";
            string cost = Set.UsageDetails;
            Set.service = now;
            return cost;
        }
        bool Planned(string title) => Master.Plans.Any(item => item.title.English == title && Workshop.IsCustom(item));

        using var web = UseLocal(got, () => null);
        Own.customEvents = true;
        Propose("Handed on");
        yield return Until(() => got.Count == 1 && Workshop.Status.StartsWith("waiting:"), 30);
        Later();
        yield return Until(() => got.Count == 2 && Workshop.Status.StartsWith("waiting:"), 30);
        Paid();
        int asked = Asked;
        Say(null, "crash");
        Later();
        yield return Until(() => Asked == asked + 1 && Workshop.Status.StartsWith("waiting"), 30);
        Check(got.Count == 2 && Asked == asked + 1 && Workshop.Drafts.Count == 1, $"the failures of one service don't count against the next: {got.Count} and {Asked - asked} requests, {Workshop.Status}");
        Write(quiet);
        Later();
        yield return Until(() => Workshop.Status == "in rehearsal", 60);
        bool rehearsed = Workshop.Status == "in rehearsal";
        Set.service = "mistral";
        yield return Until(() => Workshop.Drafts.Count == 0, 240);
        Check(rehearsed && Set.Missing != null && Planned("Handed on") && Asked == asked + 2, $"a rehearsal goes on while the new service has no key yet: {Workshop.Status}, {Asked - asked} requests. {LastDecision}");
        GiveUpDrafts();

        Paid();
        (asked, string cost) = (Asked, Cost());
        Write(quiet);
        Propose("Asked before");
        yield return Until(() => FieldOf("writer", Workshop) is { } writer && FieldOf("asking", writer) != null, 30);
        Set.service = "local";
        yield return Until(() => Workshop.Status == "in rehearsal", 60);
        rehearsed = Workshop.Status == "in rehearsal";
        yield return Until(() => Workshop.Drafts.Count == 0, 240);
        Check(rehearsed && Set.Missing == null && Planned("Asked before") && Asked == asked + 1 && got.Count == 2, $"it goes on with a new service that is ready too, and nothing is written again: {Workshop.Status}, {Asked - asked} and {got.Count - 2} requests. {LastDecision}");
        Check(cost != null && Cost() != cost, $"an answer that comes after the change is in the cost of the service that was asked: {cost}, then {Cost()}");
        GiveUpDrafts();
        (Set.Key, Set.service, Set.model, Set.address, Own.customEvents) = ("", own, model, Service.LocalAddress, false);
        Set.Write(); // An answer above saved them with the wrong service, and test.ps1 starts the game again.
    }

    private static IEnumerable WithAddOn()
    {
        Set.program = FakeProgram;
        (Set.timeoutSeconds, Set.callLimit) = (5, 1000);
        yield return Load(Saved);
        Check(Workshop is { Drafts.Count: 0, Running.Count: 0 } && Map.mapPawns.FreeColonistsCount > 0, "a colony saved without the add-on loads with it");
        Own.customEvents = true;
        Say(Answer("[]", ""","custom":{"missing":"No step can do it.","title":"Back again","in_days":3,"why":"x","idea":"Something new."}"""));
        yield return PlanRound();
        Check(LastArguments.Contains("in_days") && LastReport.Contains("--- CUSTOM EVENTS ---") && Workshop.Drafts.Any(draft => draft.title == "Back again"), "and the AI can invent events again: " + Workshop.Status);
        GiveUpDrafts();
        yield return Ticks(120);
        Begin(Asks, "Still going on");
        yield return LeaveBehind();
        Check(Letter("Still there?") is ChoiceLetter_Custom && Workshop.Running.Count == 1, "the custom event and its open question too");
    }

    private static IEnumerable LiveIdea()
    {
        Set.callLimit = 2 * int.Parse(Environment.GetEnvironmentVariable("UNWRITTEN_LIVE_CALLS") ?? "12");
        Own.customModel = Environment.GetEnvironmentVariable("UNWRITTEN_LIVE_MODEL") ?? "opus";
        Own.customEvents = true;
        SetField("nextPlanTick", Master, int.MaxValue);
        Find.TickManager.DebugSetTicksGame(NowTick + 12 * GenDate.TicksPerDay);
        Propose("Live idea", Idea, 3);
        var folder = Path.Combine(GenFilePaths.SaveDataFolderPath, "live");
        Directory.CreateDirectory(folder);
        var clock = Stopwatch.StartNew();
        object writer = null;
        while (Workshop.Drafts.Count > 0 && clock.Elapsed.TotalMinutes < 40)
        {
            writer = FieldOf("writer", Workshop) ?? writer;
            yield return 0;
        }
        File.WriteAllText(Path.Combine(folder, "custom.txt"), string.Concat((List<string>)FieldOf("talk", writer)));
        File.WriteAllText(Path.Combine(folder, "custom.cs"), ((EventWriter)writer).Source);
        Check(Master.Plans.Any(Workshop.IsCustom), $"{Own.customModel}: {Set.CallsUsed} requests, {clock.Elapsed.TotalMinutes:0.0} minutes. {LastDecision}");
    }
}
#endif
