#if DEBUG
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;
using static Unwritten.SelfTest;

namespace Unwritten;

public static class CustomTest
{
    private static readonly string Idea = Environment.GetEnvironmentVariable("UNWRITTEN_LIVE_IDEA") ?? "";
    private static Workshop Workshop => Workshop.Current;
    private static Map Map => Find.CurrentMap;
    private static CustomEventsSettings Own => CustomEventsSettings.Current;

    public static void Prepare()
    {
        string[] arguments = Environment.GetCommandLineArgs();
        if (arguments.Any(each => each.StartsWith("-unwritten"))) Own.welcomed = true;
        if (arguments.Contains("-unwrittenlive") && Idea != "") SelfTest.Other = LiveIdea;
        else if (arguments.Contains("-unwrittencustom")) SelfTest.Other = Saved != null ? WithAddOn : CustomEvents;
        if (!Rehearsal.On || Environment.GetEnvironmentVariable("UNWRITTEN_NOISE") is not { } noise) return;
        Noise = noise.Split(' ');
        LoseTime();
        new Harmony("Unwritten.CustomTest").Patch(AccessTools.Method(typeof(TickManager), nameof(TickManager.DoSingleTick)), postfix: new HarmonyMethod(typeof(CustomTest), nameof(MakeNoise)));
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
        int passed = Find.TickManager.TicksGame - int.Parse(Noise[1]);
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
        if (passed == 8000) GenPlace.TryPlaceThing(Gold(300), map.Center, map, ThingPlaceMode.Near);
    }

    private static IEnumerable<Pawn> Leaders() => Find.FactionManager.AllFactionsVisible.Where(faction => faction.HostileTo(Faction.OfPlayer) && faction.def.humanlikeFaction && faction.leader is { Spawned: false }).Select(faction => faction.leader);

    private static Thing Gold(int count)
    {
        var gold = ThingMaker.MakeThing(ThingDefOf.Gold);
        gold.stackCount = count;
        return gold;
    }

    private static IEnumerable<int> CustomEvents()
    {
        Set.program = Environment.GetEnvironmentVariable("UNWRITTEN_PROGRAM");
        (Set.callLimit, Set.timeoutSeconds, Own.customModel, Own.repairModel, Own.repairEffort) = (1000, 5, "claude-haiku-5-5", "claude-sonnet-5-6", "high");
        (Set.service, Own.service) = ("claude-key", "claude-key");
        Environment.SetEnvironmentVariable("UNWRITTEN_LOGIN", "api_key");
        Set.Key = "sk-not-for-the-copy";
        void Write(string code, string more = "[]") => Say(new JsonObject { ["look_up"] = JsonNode.Parse(more), ["code"] = code });

        (Set.welcomed, Own.welcomed) = (false, false);
        foreach (int _ in Frames(40)) yield return 0;
        bool waits = Find.WindowStack.IsOpen<Dialog_Welcome>() && !Find.WindowStack.IsOpen<Dialog_CustomEvents>();
        Find.WindowStack.TryRemove(typeof(Dialog_Welcome), false);
        foreach (int _ in Frames(40)) yield return 0;
        var notice = Find.WindowStack.WindowOfType<Dialog_CustomEvents>();
        Check(waits && notice != null && notice.height > 100 && notice.height <= notice.Room, $"the add-on's window comes after the welcome, and its text fits: {notice?.height:0} of {notice?.Room:0}");
        ScreenshotTaker.TakeNonSteamShot("custom-welcome");
        foreach (int _ in Frames(20)) yield return 0;
        notice?.Close(false);
        foreach (int _ in Frames(5)) yield return 0;
        Check(!Find.WindowStack.IsOpen<Dialog_CustomEvents>() && LoadedModManager.ReadModSettings<CustomEventsSettings>(CustomEventsMod.Instance.Content.FolderName, nameof(CustomEventsMod)).welcomed, "once closed, it never comes again");

        Say(Answer());
        foreach (int _ in PlanRound()) yield return 0;
        Check(!File.ReadAllText(Path.Combine(Fake, "args-01.txt")).Contains("in_days") && !LastReport.Contains("CUSTOM EVENTS"), "switched off, custom events are not offered");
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
        foreach (int _ in PlanRound()) yield return 0;
        Check(Workshop.Drafts.Count == 0, "an idea without a reason why nothing else can do it is not taken");

        Say(Answer("[]", ""","custom":{"missing":"No step can bring in a hurt stranger.","title":"The hunted stranger","in_days":1,"why":"Mercy has a price.","idea":"A hurt stranger asks for shelter.\nThose who hunt them get in touch soon after."}"""));
        Write("", """["PawnGenerator","ThingDef: steel","Settings"]""");
        Write("public class Event : StoryEvent { public override void Start() { System.IO.File.Delete(\"x\"); Def<ThingDef>(\"Steeel\"); } }");
        Write("public class Event : StoryEvent { public override void Start() { Def<ThingDef>(\"Steeel\"); End(); } }");
        Write("public class Event : StoryEvent { public override void Start() { } public override void EveryHour() { if (HoursPassed > 30) Letter(Kept<Pawn>(\"nobody\").LabelShort, \"x\"); } }");
        Write("```csharp\nusing System;\n" + EventProtocol.WriterExample + "\n```");
        foreach (int _ in PlanRound()) yield return 0;
        Check(Workshop.Drafts.Count == 1 && Workshop.Drafts[0].due - Find.TickManager.TicksGame > 2.9f * GenDate.TicksPerDay, "the idea is taken, and never for sooner than three days");
        Set.callLimit = Set.CallsUsed + 1;
        foreach (int _ in Frames(5)) yield return 0;
        Check(Workshop.Status.StartsWith("waiting: half") && Directory.GetFiles(Fake, "prompt-*.txt").Length == 3, "half of the requests are left for planning: " + Workshop.Status);
        for (int i = 0; i < 3; i++)
        {
            Workshop.Stop();
            foreach (int _ in Frames(2)) yield return 0;
        }
        Check(Workshop.Drafts.Count == 1 && Workshop.Drafts[0].tries == 0, "waiting does not count as a try, however often the game is loaded");
        Set.callLimit = 1000;
        Set.askFirst = true;
        Workshop.Stop();
        foreach (int _ in Frames(5)) yield return 0;
        Check(Workshop.AwaitsClick && Master.AwaitsClick && Workshop.Drafts[0].tries == 0 && Directory.GetFiles(Fake, "prompt-*.txt").Length == 3, "a custom event waits for the player's click too: " + Workshop.Status);
        Own.customEvents = false;
        bool silent = Workshop.Progress == "" && !Workshop.Upcoming.Any();
        Own.customEvents = true;
        Check(silent && Workshop.Progress != "" && Workshop.Upcoming.Any() && Workshop.Drafts.Count == 1, "switched off, the Story tab doesn't promise one, but it is kept");
        string now = Set.service;
        Set.service = "mistral";
        foreach (int _ in Frames(5)) yield return 0;
        Check(Workshop.Drafts.Count == 1 && !Master.AwaitsClick, "while the player sets up another service, it is kept and can't be sent");
        Set.service = now;
        foreach (int _ in Frames(5)) yield return 0;
        Check(Workshop.AwaitsClick, "and then it waits again");
        Environment.SetEnvironmentVariable("UNWRITTEN_LOGIN", "none"); // A refused request uses up none of the answers below.
        Master.Click();
        foreach (int _ in Frames(5)) yield return 0;
        Check(!Workshop.AwaitsClick, "and goes on after it: " + Workshop.Status);
        while (!Workshop.Status.StartsWith("waiting:")) yield return 0;
        var clock = Stopwatch.StartNew();
        var (got, model) = (new List<string>(), Set.model);
        using (UseLocal(got, () => new JsonObject { ["look_up"] = new JsonArray("ThingDef: gold"), ["code"] = "" }))
        {
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 6 * GenDate.TicksPerHour);
            foreach (int _ in Frames(5)) yield return 0;
            Check(Workshop.AwaitsClick && Workshop.Drafts[0].tries == 1 && got.Count == 0, "with another service, one that waits to try again goes on with that one, and asks first: " + Workshop.Status);
            Workshop.Click();
            foreach (int _ in Frames(5)) yield return 0;
            while (!Workshop.AwaitsClick && clock.Elapsed.TotalSeconds < 30) yield return 0;
            Check(got.Count == 1 && got[0].StartsWith("Bearer local-key") && got[0].Contains("=== IDEA ===") && Workshop.Drafts[0].tries == 1 && Directory.GetFiles(Fake, "prompt-*.txt").Length == 3, $"it gets the whole talk with its own key, and the old one is not asked again: {got.Count} requests, {Workshop.Status}");
            (Set.Key, Set.service, Set.model, Set.address) = ("", now, model, Service.LocalAddress);
        }
        string program = Set.program;
        Set.program = "nowhere.exe";
        Set.askFirst = false;
        foreach (int _ in Frames(5)) yield return 0;
        string lost = Workshop.Status;
        Set.program = program;
        clock.Restart();
        for (int i = 0; i < 2; i++)
        {
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 6 * GenDate.TicksPerHour);
            foreach (int _ in Frames(5)) yield return 0;
            while (Workshop.Drafts.Count > 0 && !Workshop.Status.StartsWith("waiting:") && clock.Elapsed.TotalSeconds < 30) yield return 0;
        }
        Check(lost.Contains("was not found") && Workshop.Status.Contains("not signed in"), $"a program that is corrected meanwhile is used: {lost}, then {Workshop.Status}");
        Check(Workshop.Drafts.Count == 1 && Workshop.Status.Contains("not signed in"), "signed out, an idea waits and is not given up: " + Workshop.Status);
        Environment.SetEnvironmentVariable("UNWRITTEN_LOGIN", "api_key");
        Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 6 * GenDate.TicksPerHour);
        foreach (int _ in Frames(5)) yield return 0;
        Check(Workshop.Drafts.Count == 1 && Workshop.Drafts[0].tries == 1, "a request that is sent does");
        clock.Restart();
        bool shown = false;
        while (Workshop.Drafts.Count > 0 && clock.Elapsed.TotalMinutes < 12 && !Workshop.Status.StartsWith("waiting:"))
        {
            if (!shown && Workshop.Status == "in rehearsal" && !LongEventHandler.AnyEventNowOrWaiting)
            {
                shown = true;
                Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("Unwritten_Story"));
                (MainTabWindow_Story.page, MainTabWindow_Story.spoilers) = (MainTabWindow_Story.Page.Plans, true);
                foreach (int _ in Frames(40)) yield return 0;
                ScreenshotTaker.TakeNonSteamShot("custom-rehearsal");
                foreach (int _ in Frames(20)) yield return 0;
                Find.MainTabsRoot.EscapeCurrentTab(false);
                string own = GenFilePaths.ConfigFolderPath, copy = Path.Combine(Path.GetTempPath(), "Unwritten-rehearsal-" + Environment.ProcessId, "Config");
                int With(string folder) => Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Count(file => File.ReadAllText(file).Contains(Set.Key));
                Check(With(own) == 1 + strange.Length && With(copy) == 0, $"API keys are not copied for the rehearsal: {With(own)} files with one, {With(copy)} copied");
                Check(Directory.GetFiles(copy, "Mod_*_CustomEventsMod.xml").Any(file => File.ReadAllText(file).Contains("<customEvents>True<")), "but the settings of a mod that can't go online are: " + string.Join(", ", Directory.GetFiles(copy).Select(Path.GetFileName)));
                foreach (string name in strange) File.Delete(Path.Combine(own, name));
            }
            yield return 0;
        }
        var prompts = Directory.GetFiles(Fake, "prompt-*.txt").Order().Skip(1).Select(File.ReadAllText).ToList();
        Check(prompts.Count > 6 && Set.UsageDetails.Contains($": {(prompts.Count + 1) * 12_000:N0} tokens sent"), $"every request for a custom event is in the cost: {prompts.Count + 1} requests. {Set.Usage} {Set.UsageDetails}");
        Check(prompts.Count > 2 && prompts[2].Split("=== IDEA ===").Length == 2 && prompts[2].Contains("Gold (gold)"), "back with the first service, the talk goes on where the other one left it");
        Check(prompts.Count > 3 && prompts[3].Contains("static Pawn GeneratePawn(") && prompts[3].Contains("Steel (steel)") && prompts[3].Contains("not an allowed type"), "lookups show what the game offers, and nothing else");
        Check(prompts.Count > 4 && prompts[4].Contains("System.IO.File.Delete is not allowed"), "forbidden code is sent back");
        Check(UsedModels().Skip(3).Take(3).SequenceEqual(["claude-haiku-5-5 medium", "claude-haiku-5-5 medium", "claude-sonnet-5-6 high"]), "writing and fixing each use their own model and reasoning level: " + string.Join(", ", UsedModels()));
        Check(prompts.Count > 5 && prompts[5].Contains("no ThingDef called") && prompts[5].Contains("Did you mean: Steel"), "a name the game doesn't have is sent back");
        Check(prompts.Count > 6 && prompts[6].Contains("PROBLEMS IN THE REHEARSAL") && prompts[6].Contains("NullReferenceException"), "a mistake that only shows after hours is found in the rehearsal: " + (prompts.Count > 6 ? prompts[6].Split("PROBLEMS IN THE REHEARSAL").Last().Split('\n').ElementAtOrDefault(1) : ""));
        var item = Master.Plans.FirstOrDefault(Workshop.IsCustom);
        Check(item != null, $"the good one passes and is planned, after {clock.Elapsed.TotalSeconds:0} s: {item?.steps} {Workshop.Status} {string.Join(" / ", Master.Decisions.TakeLast(2).Select(line => line.text))}");
        if (item == null) yield break;
        Check(!Workshop.WantsIdea, "the next idea is a while off");
        GameDataSaveLoader.SaveGame("unwritten-custom");
        foreach (int _ in Load("unwritten-custom")) yield return 0;
        item = Master.Plans.FirstOrDefault(Workshop.IsCustom);
        Check(item != null && item.mapId == Map.uniqueID, "it is still planned after saving and loading, for the colony it was thought of for");
        if (item == null) yield break;

        item.tick = Find.TickManager.TicksGame;
        (item.steps, item.promised) = (item.steps.Replace("\"threat\":false", "\"threat\":true"), true); // Whether the rehearsal saw enough enemies is chance.
        foreach (int _ in Ticks(120)) yield return 0;
        while (LongEventHandler.AnyEventNowOrWaiting) yield return 0;
        foreach (int _ in Frames(5)) yield return 0;
        Check(Workshop.Running.Count == 1 && Letter("Someone at the edge") != null, "it begins");
        Check(Master.RareTicks(Map, []).Any(rare => rare.what == Rare.BigThreat && Math.Abs(rare.tick - Find.TickManager.TicksGame) < 1000), "its enemies count as a big threat, so the next one keeps its distance");
        Check(File.Exists(GenFilePaths.FilePathForSavedGame("Before a custom event")), "the game was saved just before");
        string before = File.ReadAllText(GenFilePaths.FilePathForSavedGame("Before a custom event"));
        Check(!before.Contains("<what>custom event") && !before.Contains("Mercy has a price") && Master.Threats.Any(threat => threat.what.StartsWith("custom event")) && Master.Decisions.Any(line => line.text.Contains("Mercy has a price")), "that save knows nothing of its threat or its reason, but this game does");
        GameDataSaveLoader.SaveGame("unwritten-custom");
        Check(!File.ReadAllText(GenFilePaths.FilePathForSavedGame("unwritten-custom")).Contains("override void"), "the save holds no code");
        foreach (int _ in Load("unwritten-custom")) yield return 0;
        var run = Workshop.Running.FirstOrDefault();
        Check(run?.memory.Count == 1, "it goes on after loading");
        if (run == null) yield break;
        run.startTick -= GenDate.TicksPerHour;
        foreach (int _ in Ticks(GenDate.TicksPerHour + 100)) yield return 0;
        var question = Find.LetterStack.LettersListForReading.OfType<ChoiceLetter_Custom>().FirstOrDefault();
        Check(question?.Choices.Count() == 3, "its question comes: " + question?.Label.Resolve());
        // test.ps1 loads this save without the add-on, so it needs one of everything.
        var draft = new Draft { id = Master.NextId(), title = "Only a draft", idea = "x", due = Find.TickManager.TicksGame + 9 * GenDate.TicksPerDay };
        var planned = Master.Schedule("Planned for later", [new JsonObject { ["do"] = "custom", ["name"] = run.code, ["text"] = "x", ["threat"] = false }], Find.TickManager.TicksGame + 5 * GenDate.TicksPerDay);
        Workshop.Add(draft);
        GameDataSaveLoader.SaveGame("unwritten-with");
        Workshop.Cancel([draft.id]);
        ((List<Planned>)Master.Plans).Remove(planned);
        question?.OpenLetter();
        foreach (int _ in Frames(40)) yield return 0;
        ScreenshotTaker.TakeNonSteamShot("custom-choice");
        foreach (int _ in Frames(20)) yield return 0;
        Find.WindowStack.TryRemove(typeof(Dialog_NodeTreeWithFactionInfo), false);
        question?.Choices.ElementAt(1).action();
        Check(Letter("They came") != null && Map.mapPawns.AllPawnsSpawned.Any(pawn => pawn.HostileTo(Faction.OfPlayer)), "the answer has its consequence: enemies are here");
        foreach (int _ in Frames(40)) yield return 0;
        ScreenshotTaker.TakeNonSteamShot("custom-attack");
        foreach (int _ in Frames(20)) yield return 0;

        string plain = "public class Event : StoryEvent { public override void Start() { var who = Colonists[0]; string name = who.LabelShort + \" #\" + who.thingIDNumber; Letter(\"Told \" + name, name); Ask(\"Asked \" + name, name, \"Thank \" + name, \"No\"); } public override void Answered(string option) { Memory[\"said\"] = option; } }";
        EventBuilder.Approve(plain);
        var talked = Workshop.Start(EventBuilder.Fingerprint(plain), "Numbers", Map);
        var thanks = Letter("Asked ") as ChoiceLetter_Custom;
        string words = string.Join(" / ", new[] { Letter("Told "), thanks }.OfType<ChoiceLetter>().Select(letter => $"{letter.Label.Resolve()} / {letter.title} / {letter.Text.Resolve()}")) + " / " + AccessTools.Field(typeof(DiaOption), "text").GetValue(thanks?.Choices.First());
        thanks?.Choices.First().action();
        Check(words.Contains("Told ") && words.Contains("Thank ") && !words.Contains('#') && talked.memory["said"].Contains('#'), "people's numbers are not shown, but the event still gets the option as it wrote it: " + words);

        var blank = (ChoiceLetter_Custom)LetterMaker.MakeLetter("Nothing to choose", "x", DefDatabase<LetterDef>.GetNamed("Unwritten_CustomChoice"));
        CloseEmpty(blank, () =>
        {
            blank.options = [" "];
            Check(blank.Choices.Count(option => !option.disabled) == 2, "a question with only a blank choice has a way out that can be seen");
            blank.options = [];
        });

        Steps.RunList([new JsonObject { ["do"] = "custom", ["name"] = new string('A', 64) }], new Scene(Master, Map, new Planned { title = "Not from here" }));
        Check(Workshop.Running.All(one => one.title != "Not from here") && Master.Decisions.Last().text.Contains("has not tested it"), "code this computer never tested is not started");
        foreach (string bad in (string[])["while (true) { }", "Again();", "Letter(Kept<Pawn>(\"x\").LabelShort, \"\");", "Ask(\"x\", \"y\", \" \", null);"])
        {
            string source = "public class Event : StoryEvent { public override void Start() { " + bad + " } void Again() { Again(); } }";
            EventBuilder.Approve(source);
            clock.Restart();
            Workshop.Start(EventBuilder.Fingerprint(source), "Broken", Map);
            Check(Workshop.Running.All(one => one.title != "Broken") && clock.Elapsed.TotalSeconds < 8 && Master.Decisions.Last().text.Contains("was stopped"), $"stopped without harm in {clock.Elapsed.TotalSeconds:0.0} s: {bad}");
        }
        Thing Sword(QualityCategory quality)
        {
            var sword = ThingMaker.MakeThing(ThingDef.Named("MeleeWeapon_LongSword"), ThingDefOf.Steel);
            sword.TryGetComp<CompQuality>().SetQuality(quality, ArtGenerationContext.Outsider);
            GenPlace.TryPlaceThing(sword, Map.mapPawns.FreeColonistsSpawned[0].Position, Map, ThingPlaceMode.Near);
            return sword;
        }
        var (best, worst) = (Sword(QualityCategory.Legendary), Sword(QualityCategory.Awful));
        const string Price = "public class Event : StoryEvent { public override void Start() { Take(Def<ThingDef>(\"MeleeWeapon_LongSword\"), 1); End(); } }";
        EventBuilder.Approve(Price);
        Workshop.Start(EventBuilder.Fingerprint(Price), "Price", Map);
        Check(!best.Destroyed && worst.Destroyed, "an event's price takes the least valuable first");
        best.Destroy();

        const string Endless = "public class Event : StoryEvent { public override void Start() => Ask(\"Still there?\", \"y\", \"Yes\"); }";
        EventBuilder.Approve(Endless);
        var endless = Workshop.Start(EventBuilder.Fingerprint(Endless), "Endless", Map);
        foreach (int _ in Ticks(120)) yield return 0;
        bool asked = Letter("Still there?") != null;
        endless.startTick -= RunningEvent.MaxDays * GenDate.TicksPerDay;
        foreach (int _ in Ticks(120)) yield return 0;
        Check(asked && !Workshop.Running.Contains(endless) && Letter("Still there?") == null && Master.Decisions.Any(line => line.text.Contains("\"Still there?\" was withdrawn")), "an event that ends at its time limit takes its question with it");
        Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("Unwritten_Story"));
        MainTabWindow_Story.page = MainTabWindow_Story.Page.Decisions;
        foreach (int _ in Frames(40)) yield return 0;
        ScreenshotTaker.TakeNonSteamShot("custom-decisions");
        foreach (int _ in Frames(20)) yield return 0;
        Find.MainTabsRoot.EscapeCurrentTab(false);
        Find.WindowStack.Add(new Dialog_ModSettings(UnwrittenMod.Instance));
        UnwrittenMod.Instance.page = UnwrittenMod.Page.Advanced;
        Check(CustomEventsMod.Instance.SettingsCategory() == "", "the add-on has no settings page of its own");
        foreach (bool on in (bool[])[true, false])
        {
            (Own.customEvents, UnwrittenMod.Instance.typing) = (on, on ? "Fix custom events" : null);
            foreach (int _ in Frames(40)) yield return 0;
            ScreenshotTaker.TakeNonSteamShot(on ? "custom-settings" : "custom-settings-off");
            Check(UnwrittenMod.Instance.height > 100 && UnwrittenMod.Instance.height <= (on ? 640 : 528), $"the Advanced settings have room for the add-on, switched {(on ? "on" : "off")}: {UnwrittenMod.Instance.height:0}");
            foreach (int _ in Frames(20)) yield return 0;
        }
        Set.service = "codex";
        Check(Own.Writing.model == Set.Model && Own.Repairing.model == Set.Model, "a model of another service is not used");
        (Own.service, Own.customModel, Own.customEffort, Own.repairModel, Own.repairEffort) = ("codex", "", "xhigh", "gpt-6.3-astra", "high");
        Own.Write();
        var loaded = LoadedModManager.ReadModSettings<CustomEventsSettings>(CustomEventsMod.Instance.Content.FolderName, nameof(CustomEventsMod));
        Check(loaded.Writing == (Set.Model, "xhigh", TimeSpan.FromSeconds(840)) && loaded.Repairing == ("gpt-6.3-astra", "high", TimeSpan.FromSeconds(480)), $"the settings are still there after a restart: {loaded.Writing}, {loaded.Repairing}");
        Set.service = "claude";
        Check(Own.Writing.model == "opus" && Own.Repairing.model == "opus", "and not used for another service");
        Own.customEvents = true;
        Find.WindowStack.TryRemove(typeof(Dialog_ModSettings), false);
        Workshop.Start(EventBuilder.Fingerprint(plain), "Numbers", Map);
        Own.customEvents = false;
        foreach (int _ in Ticks(120)) yield return 0;
        Check(Workshop.Running.Count == 0, "switching it off ends what is going on");
        foreach (int _ in OtherServices()) yield return 0;

        var harmony = new Harmony("Unwritten.CustomTest");
        harmony.Patch(AccessTools.Method(typeof(EventWriter), "Report"), new HarmonyMethod(typeof(CustomTest), nameof(Break)));
        Own.customEvents = true;
        Workshop.Add(new Draft { id = -4, title = "Never begun", idea = "x", due = Find.TickManager.TicksGame + 3 * GenDate.TicksPerDay });
        Workshop.Update();
        Own.customEvents = false;
        harmony.UnpatchAll(harmony.Id);
        Check(Workshop.Drafts.Count == 0 && Master.Decisions[^1].text.Contains("Never begun"), "a custom event that breaks before it is written is given up: " + Master.Decisions[^1].text);
        foreach (int _ in Rehearsals()) yield return 0;
    }

    private static IEnumerable<int> Rehearsals()
    {
        Check(RehearsalRun.Refusal(@"D:\a=b\Temp\") != null && RehearsalRun.Refusal(@"D:\a b\Temp\") == null, "no rehearsal starts where the game would ignore the hidden copy's own folder");
        Check(Rehearsal.InOwnFolder(@"D:\Temp\Unwritten-rehearsal-12", "12") && !Rehearsal.InOwnFolder(GenFilePaths.SaveDataFolderPath, "12") && !Rehearsal.InOwnFolder(@"D:\Temp\Unwritten-rehearsal-", null), "a hidden copy knows whether it is in its own folder");

        var (_, away) = ((Settlement, Map))AccessTools.Method(typeof(SelfTest), "SecondColony").Invoke(null, null);
        yield return 0;
        GenSpawn.Spawn(PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer), CellFinder.RandomClosewalkCellNear(away.Center, away, 10), away);
        Own.customEvents = true;
        const string Asks = "public class Event : StoryEvent { public override void Start() => Ask(\"Still there?\", \"y\", \"Yes\"); }";
        EventBuilder.Approve(Asks);
        Workshop.Start(EventBuilder.Fingerprint(Asks), "Another event", Map);

        RehearsalRun run = null;
        IEnumerable<int> Rehearse(string code, string noise, Action saved = null)
        {
            Environment.SetEnvironmentVariable("UNWRITTEN_NOISE", noise == null ? null : $"{noise} {Find.TickManager.TicksGame + 6 * GenDate.TicksPerHour} {away.uniqueID}");
            run = new RehearsalRun(code, "Rehearsed", away.uniqueID);
            var clock = Stopwatch.StartNew();
            while (!run.Poll() && clock.Elapsed.TotalMinutes < 5)
            {
                if (AccessTools.Field(typeof(RehearsalRun), "starting").GetValue(run) != null) { saved?.Invoke(); saved = null; }
                yield return 0;
            }
            run.Dispose();
            Environment.SetEnvironmentVariable("UNWRITTEN_NOISE", null);
        }
        string Found() => $"broken \"{run.Broken}\", threat {run.Threat}, problems: {string.Join(" | ", run.Problems)}";

        foreach (int _ in Rehearse("""
            public class Event : StoryEvent
            {
                public override void Start()
                {
                    Faction foes = Find.FactionManager.AllFactionsVisible.First(faction => faction.HostileTo(Faction.OfPlayer) && faction.def.humanlikeFaction);
                    Pawn foe = PawnGenerator.GeneratePawn(new PawnGenerationRequest(Def<PawnKindDef>("Drifter"), foes));
                    Thing gold = ThingMaker.MakeThing(ThingDefOf.Gold);
                    gold.stackCount = 300;
                    foe.inventory.innerContainer.TryAdd(gold);
                    GenSpawn.Spawn(foe, CellFinder.RandomClosewalkCellNear(Map.Center, Map, 20), Map);
                    LordMaker.MakeNewLord(foes, new LordJob_AssaultColony(foes), Map, new List<Pawn> { foe });
                }
                public override void EveryHour()
                {
                    if (HoursPassed < 5) return;
                    Letter("They came to map " + Map.uniqueID, "x");
                    End();
                }
            }
            """, "others")) yield return 0;
        Check(run.Broken == null && run.Problems.Count == 0, "a good event is not blamed for what its enemies drop, what the colony makes, enemies and errors that come without it, or another event's question: " + Found());
        Check(run.Threat, "a raid that is beaten within its first hour is still a threat");
        Check(Log.Messages.LastOrDefault(line => line.text.Contains("Rehearsal of \"Rehearsed\""))?.text.Contains("They came to map " + away.uniqueID) == true, "it is rehearsed in the colony it was thought of for");

        foreach (int _ in Rehearse("""
            public class Event : StoryEvent
            {
                public override void Start()
                {
                    Thing gold = ThingMaker.MakeThing(ThingDefOf.Gold);
                    gold.stackCount = 300;
                    DropPodUtility.DropThingsNear(Map.Center, Map, new List<Thing> { gold });
                    for (int i = 0; i < 10; i++) GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Hive), CellFinder.RandomClosewalkCellNear(Map.Center, Map, 30), Map);
                    Pawn guest = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.SpaceRefugee));
                    GenSpawn.Spawn(guest, Map.Center, Map);
                    GenSpawn.Spawn(guest, Map.Center, Map);
                }
            }
            """, null)) yield return 0;
        Check(run.Problems.Any(problem => problem.Contains("too generous")) && run.Problems.Any(problem => problem.Contains("too strong") && problem.Contains("Megaspider")) && run.Problems.Any(problem => problem.Contains("reported an error")), "gifts in drop pods, enemies out of its hives and its own errors are found: " + Found());

        var names = Leaders().Take(3).Select(leader => leader.Faction.Name).ToList();
        foreach (int _ in Rehearse("""
            public class Event : StoryEvent
            {
                public override void Start()
                {
                    List<Pawn> leaders = Find.FactionManager.AllFactionsVisible.Where(faction => faction.HostileTo(Faction.OfPlayer) && faction.def.humanlikeFaction && faction.leader != null).Select(faction => faction.leader).ToList();
                    IncidentDef queue = Def<IncidentDef>("UnwrittenTest_Queue");
                    queue.Worker.TryExecute(StorytellerUtility.DefaultParmsNow(queue.category, Map));
                    GenSpawn.Spawn(leaders[0], CellFinder.RandomClosewalkCellNear(Map.Center, Map, 20), Map);
                    LordMaker.MakeNewLord(leaders[0].Faction, new LordJob_AssaultColony(leaders[0].Faction), Map, new List<Pawn> { leaders[0] });
                    DropPodUtility.DropThingsNear(Map.Center, Map, new List<Thing> { leaders[1] });
                }
            }
            """, "queue")) yield return 0;
        Check(names.Count == 3 && names.All(name => run.Problems.Any(problem => problem.Contains("too strong") && problem.Contains(name))), $"enemies the event brings in from the world count, on foot, in a pod or a moment later, those of {string.Join(", ", names)}: {Found()}");

        foreach (int _ in Rehearse("""
            public class Event : StoryEvent
            {
                public override void Start() { }
                public override void EveryHour() { if (HoursPassed >= 4 && Memory.TryAdd("asked", "yes")) Ask("A voice", "y", "Yes", "No"); }
                public override void Answered(string option) => End();
            }
            """, "slow")) yield return 0;
        Check(run.Problems.Count == 0 && run.Broken?.Contains("in time") == true, "when the time runs out before the question, the event is not blamed: " + Found());

        string colony = Path.Combine(Path.GetTempPath(), RehearsalRun.NameFor(Environment.ProcessId.ToString()), "Saves", "autostart.rws");
        var wait = Stopwatch.StartNew();
        foreach (int _ in Rehearse(Asks, null, () => File.WriteAllText(colony, File.ReadAllText(colony)[..100_000]))) yield return 0;
        Check(run.Broken != null && run.Problems.Count == 0 && wait.Elapsed.TotalMinutes < 4, $"a hidden copy that can't load the colony ends at once, after {wait.Elapsed.TotalSeconds:0} s: {Found()}");
    }

    private static void Break() => throw new InvalidOperationException("broken report");

    private static IEnumerable<int> OtherServices()
    {
        const string Quiet = "public class Event : StoryEvent { public override void Start() { Letter(\"Quiet\", \"x\"); End(); } }";
        var (own, model) = (Set.service, Set.model);
        var (got, clock) = (new List<string>(), Stopwatch.StartNew());
        IEnumerable<int> Until(Func<bool> done, int seconds)
        {
            clock.Restart();
            while (!done() && clock.Elapsed.TotalSeconds < seconds) yield return 0;
        }
        void Later() => Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 6 * GenDate.TicksPerHour);
        void Paid() => (Set.service, Set.model) = ("claude-key", model);
        string Cost()
        {
            string now = Set.service;
            Set.service = "claude-key";
            string cost = Set.UsageDetails;
            Set.service = now;
            return cost;
        }
        int Asked() => Directory.GetFiles(Fake, "prompt-*.txt").Length;
        void Idea(string title) => Workshop.Add(new Draft { id = Master.NextId(), title = title, idea = "x", due = Find.TickManager.TicksGame + 9 * GenDate.TicksPerDay });
        bool Planned(string title) => Master.Plans.Any(item => item.title.English == title && Workshop.IsCustom(item));

        using var web = UseLocal(got, () => null);
        Own.customEvents = true;
        Idea("Handed on");
        foreach (int _ in Until(() => got.Count == 1 && Workshop.Status.StartsWith("waiting:"), 30)) yield return 0;
        Later();
        foreach (int _ in Until(() => got.Count == 2 && Workshop.Status.StartsWith("waiting:"), 30)) yield return 0;
        Paid();
        int asked = Asked();
        Say(null, "crash");
        Later();
        foreach (int _ in Until(() => Asked() == asked + 1 && Workshop.Status.StartsWith("waiting"), 30)) yield return 0;
        Check(got.Count == 2 && Asked() == asked + 1 && Workshop.Drafts.Count == 1, $"the failures of one service don't count against the next: {got.Count} and {Asked() - asked} requests, {Workshop.Status}");
        Say(new JsonObject { ["look_up"] = new JsonArray(), ["code"] = Quiet });
        Later();
        foreach (int _ in Until(() => Workshop.Status == "in rehearsal", 60)) yield return 0;
        bool rehearsed = Workshop.Status == "in rehearsal";
        Set.service = "mistral";
        foreach (int _ in Until(() => Workshop.Drafts.Count == 0, 240)) yield return 0;
        Check(rehearsed && Set.Missing != null && Planned("Handed on") && Asked() == asked + 2, $"a rehearsal goes on while the new service has no key yet: {Workshop.Status}, {Asked() - asked} requests. {Master.Decisions[^1].text}");
        Workshop.Cancel([.. Workshop.Drafts.Select(draft => draft.id)]);

        Paid();
        (asked, string cost) = (Asked(), Cost());
        Say(new JsonObject { ["look_up"] = new JsonArray(), ["code"] = Quiet });
        Idea("Asked before");
        foreach (int _ in Until(() => AccessTools.Field(typeof(Workshop), "writer").GetValue(Workshop) is { } writer && AccessTools.Field(typeof(EventWriter), "asking").GetValue(writer) != null, 30)) yield return 0;
        Set.service = "local";
        foreach (int _ in Until(() => Workshop.Status == "in rehearsal", 60)) yield return 0;
        rehearsed = Workshop.Status == "in rehearsal";
        foreach (int _ in Until(() => Workshop.Drafts.Count == 0, 240)) yield return 0;
        Check(rehearsed && Set.Missing == null && Planned("Asked before") && Asked() == asked + 1 && got.Count == 2, $"it goes on with a new service that is ready too, and nothing is written again: {Workshop.Status}, {Asked() - asked} and {got.Count - 2} requests. {Master.Decisions[^1].text}");
        Check(cost != null && Cost() != cost, $"an answer that comes after the change is in the cost of the service that was asked: {cost}, then {Cost()}");
        Workshop.Cancel([.. Workshop.Drafts.Select(draft => draft.id)]);
        (Set.Key, Set.service, Set.model, Set.address, Own.customEvents) = ("", own, model, Service.LocalAddress, false);
        Set.Write(); // An answer above saved them with the wrong service, and test.ps1 starts the game again.
    }

    private static IEnumerable<int> WithAddOn()
    {
        Set.program = Environment.GetEnvironmentVariable("UNWRITTEN_PROGRAM");
        (Set.timeoutSeconds, Set.callLimit) = (5, 1000);
        foreach (int _ in Load(Saved)) yield return 0;
        Check(Workshop is { Drafts.Count: 0, Running.Count: 0 } && Map.mapPawns.FreeColonistsCount > 0, "a colony saved without the add-on loads with it");
        Own.customEvents = true;
        Say(Answer("[]", ""","custom":{"missing":"No step can do it.","title":"Back again","in_days":3,"why":"x","idea":"Something new."}"""));
        foreach (int _ in PlanRound()) yield return 0;
        Check(File.ReadAllText(Directory.GetFiles(Fake, "args-*.txt").Order().Last()).Contains("in_days") && LastReport.Contains("--- CUSTOM EVENTS ---") && Workshop.Drafts.Any(draft => draft.title == "Back again"), "and the AI can invent events again: " + Workshop.Status);
        Workshop.Cancel([.. Workshop.Drafts.Select(draft => draft.id)]);
        foreach (int _ in Ticks(120)) yield return 0;
    }

    private static IEnumerable<int> LiveIdea()
    {
        Set.callLimit = 2 * int.Parse(Environment.GetEnvironmentVariable("UNWRITTEN_LIVE_CALLS") ?? "12");
        Own.customModel = Environment.GetEnvironmentVariable("UNWRITTEN_LIVE_MODEL") ?? "opus";
        Own.customEvents = true;
        AccessTools.Field(typeof(GameMaster), "nextPlanTick").SetValue(Master, int.MaxValue);
        Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 12 * GenDate.TicksPerDay);
        Workshop.Add(new Draft { id = Master.NextId(), title = "Live idea", idea = Idea, due = Find.TickManager.TicksGame + 3 * GenDate.TicksPerDay });
        var folder = Path.Combine(GenFilePaths.SaveDataFolderPath, "live");
        Directory.CreateDirectory(folder);
        var clock = Stopwatch.StartNew();
        object writer = null;
        while (Workshop.Drafts.Count > 0 && clock.Elapsed.TotalMinutes < 40)
        {
            writer = AccessTools.Field(typeof(Workshop), "writer").GetValue(Workshop) ?? writer;
            yield return 0;
        }
        File.WriteAllText(Path.Combine(folder, "custom.txt"), AccessTools.Field(typeof(EventWriter), "message").GetValue(writer).ToString());
        File.WriteAllText(Path.Combine(folder, "custom.cs"), ((EventWriter)writer).Source);
        Check(Master.Plans.Any(Workshop.IsCustom), $"{Own.customModel}: {Set.CallsUsed} requests, {clock.Elapsed.TotalMinutes:0.0} minutes. {Master.Decisions.Last().text}");
    }
}
#endif
