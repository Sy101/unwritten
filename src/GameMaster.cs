using System.Text.RegularExpressions;
using HarmonyLib;
using RimWorld.Planet;
using Verse.Sound;
using static Unwritten.Phrase;

namespace Unwritten;

public class Planned : IExposable
{
    public int id;
    public int tick;
    public int giveUpTick;
    public Phrase title = "";
    public string steps = "[]";
    public string rollKey = "";
    public string why = "";
    public bool promised; // The player picked it and may have paid, so the AI can't cancel it.
    public int mapId = -1;
    public bool textsChecked; // Not saved: after loading, one more check does no harm.

    public void ExposeData()
    {
        Scribe_Values.Look(ref id, "id");
        Scribe_Values.Look(ref tick, "tick");
        Scribe_Values.Look(ref giveUpTick, "giveUpTick");
        GameMaster.Look(ref title, "title");
        Scribe_Values.Look(ref steps, "steps", "[]");
        Scribe_Values.Look(ref rollKey, "rollKey", "");
        Scribe_Values.Look(ref why, "why", "");
        Scribe_Values.Look(ref promised, "promised");
        Scribe_Values.Look(ref mapId, "mapId", -1);
    }
}

public class HeldRoll : IExposable
{
    public int id;
    public string kind = "";
    public string key = "";
    public string step = "{}";
    public Phrase what = "";
    public int since;

    public void ExposeData()
    {
        Scribe_Values.Look(ref id, "id");
        Scribe_Values.Look(ref kind, "kind", "");
        Scribe_Values.Look(ref key, "key", "");
        Scribe_Values.Look(ref step, "step", "{}");
        GameMaster.Look(ref what, "what");
        Scribe_Values.Look(ref since, "since");
    }
}

public class SkyPlan : IExposable
{
    public int mapId;
    public string weather = "";
    public int ticks;

    public void ExposeData()
    {
        Scribe_Values.Look(ref mapId, "mapId");
        Scribe_Values.Look(ref weather, "weather", "");
        Scribe_Values.Look(ref ticks, "ticks");
    }
}

public class LogLine : IExposable
{
    public int tick;
    public string text = ""; // As the AI reads it.
    public Phrase phrase;
    private string shown;
    public bool lasting;
    public bool problem;
    public bool told; // The player saw it happen, so a chapter may tell it. The rest is only for the AI.
    public bool common; // RimTalk finds it in the game itself: the game's own letters, and moods.
    public bool awaitsLetter;
    public int alreadyTold = -1; // Only for a chapter: how many lines from its own tick it or an earlier one has.

    // Kept, because a long list of these is drawn many times a second.
    public string Shown => shown ??= phrase?.Shown ?? Text.ForPlayer(text);

    public void ExposeData()
    {
        Scribe_Values.Look(ref tick, "tick");
        Scribe_Values.Look(ref text, "text", "");
        string saved = phrase?.Saved;
        Scribe_Values.Look(ref saved, "phrase");
        if (Scribe.mode == LoadSaveMode.LoadingVars && saved != null) phrase = Phrase.Load(saved, text);
        Scribe_Values.Look(ref lasting, "lasting");
        Scribe_Values.Look(ref problem, "problem");
        Scribe_Values.Look(ref told, "told");
        Scribe_Values.Look(ref common, "common");
        Scribe_Values.Look(ref awaitsLetter, "awaitsLetter");
        Scribe_Values.Look(ref alreadyTold, "alreadyTold", -1);
    }
}

public class GameMaster : GameComponent
{
    public const int MaxHoldTicks = 2 * GenDate.TicksPerDay;
    private const int GraceTicks = GenDate.TicksPerDay / 4;
    private const int MinTicksBetweenPlans = GenDate.TicksPerDay / 4;
    private const int MinTicksBeforeRollPlan = GenDate.TicksPerDay / 3;
    private const int MaxLogLines = 5000;
    private const int FullChronicle = 3000;
    private const int MaxLastingChronicle = 1500; // With the AI's own lines, this has to fit into its part of the report.
    public const int MaxNotes = 2400; // The AI is asked to stay under 2,000.

    private static GameMaster instance;
    private readonly Game game;

    private List<Planned> plans = [];
    private List<HeldRoll> held = [];
    public List<SkyPlan> Sky = [];
    public List<Truce> Truces = [];
    private List<LogLine> log = [];
    private List<LogLine> chronicle = []; // Only what the AI reads. The player's own is the history.
    private List<LogLine> history = [];
    private List<LogLine> chapters = [];
    private List<LogLine> decisions = [];
    private Dictionary<int, int> breakHeldSince = [];
    public string Notes = "";
    public Plot Plot;
    private Phrase problem;
    private int nextId = 1;
    private int nextPlanTick;
    private int lastPlanTick = -GenDate.TicksPerDay;
    private int coveredUntil;
    private int condensedUntil;
    private int failures;
    public readonly AddOn AddOn = AddOn.Make();
    public Fights Fights = new();
    public Prayers Prayers = new();
    public Remarks Remarks = new();
    public int lastSettlementTick = -1;
    public int worldStory, worldStoryEnd = -1;
    public Dictionary<int, int> changed = [];
    public int hideout = -1;
    private string backup = Settings.Current.backup;
    private string personality = Settings.Current.personality;
    private string portrait = Settings.Current.portrait;
    private List<Attitude> attitudes = [];
    private int judgedUntil;
    private string toKnow = "";
    private List<PastThreat> threats = [];
    private int threatsInAll = -1;

    private Scan scan;
    private Conversation talk;
    private ChapterWriter writer;
    private LetterCheck check;
    public readonly StandIn StandIn = new();
    private Rhythm rhythm;
    private StorytellerDef teller;
    private bool fighting;
    private readonly List<Pawn> goneMeanwhile = [];
    private bool planAgainSoon;
    private bool readyToPlan;
    private Service clickedFor; // A click counts only for the service the player had then.
    private bool Clicked
    {
        get => clickedFor == Settings.Current.Service;
        set => clickedFor = value ? Settings.Current.Service : null;
    }
    private object told;
    public ChoiceLetter_Send SendLetter;
    private float clickedAt = -1;

    public GameMaster(Game game)
    {
        this.game = game;
        instance?.talk?.Cancel();
        instance?.writer?.Cancel();
        instance?.check?.Cancel();
        instance?.AddOn.Stop();
        instance = this;
    }

    public static GameMaster Current => instance != null && instance.game == Verse.Current.Game ? instance : null;

    public bool Active => !AddOn.Alone && game.storyteller?.def is { } def && Catalog.IsOurs(def);

    public bool AiInCharge => Active && Settings.Current.aiOn && (Now < coveredUntil || (failures == 0 && Thinking && talk?.AwaitsClick != true));

    public StorytellerDef Backup
    {
        get => DefDatabase<StorytellerDef>.GetNamedSilentFail(backup) is { } def && !Catalog.IsOurs(def) ? def : StorytellerDefOf.Cassandra;
        set
        {
            backup = Settings.Current.backup = value.defName;
            Settings.Current.Write();
        }
    }

    public string OwnPersonality
    {
        get => personality;
        set
        {
            string clean = Text.Clean(value, Unwritten.Personality.MaxLength, lines: true);
            personality = Settings.Current.personality = clean == Text.Clean(Protocol.Balanced, Unwritten.Personality.MaxLength, lines: true) ? "" : clean;
            Settings.Current.Write();
        }
    }

    public string Portrait
    {
        get => portrait;
        set
        {
            portrait = Settings.Current.portrait = value;
            Settings.Current.Write();
        }
    }

    public const int MaxToKnow = 1000;

    public string ToKnow
    {
        get => toKnow;
        set => toKnow = Text.Clean(value, MaxToKnow, lines: true);
    }

    public string Personality => Catalog.PersonalityOf(game.storyteller.def) is { Length: > 0 } own ? own : personality != "" ? personality : Protocol.Balanced;

    public Attitude Attitude => attitudes.Find(attitude => attitude.teller == game.storyteller.def.defName);
    public int JudgedUntil => judgedUntil;

    public Rhythm Rhythm => rhythm?.Of == Backup ? rhythm : rhythm = new Rhythm(Backup);

    public bool Thinking => talk != null || scan != null;
    public bool AwaitsClick => Active && Settings.Current.aiOn && Settings.Current.AskFirst && (readyToPlan || talk?.AwaitsClick == true || writer?.AwaitsClick == true || check?.AwaitsClick == true || AddOn.AwaitsClick);
    public Phrase Problem => problem;
    public Phrase WhyBackupAi => talk?.WhyBackupAi;
    private Conversation NextClick => talk?.AwaitsClick == true && writer?.AwaitsClick != true ? talk : null;
    private Service Asks => NextClick?.Service ?? Settings.Current.Service;
    public Phrase Question => NextClick is { WhyBackupAi: { } why } next ? new("Unwritten.NextLine", why, new Phrase("Unwritten.WantsToAsk", next.Asks)) : new("Unwritten.WantsToAsk", Asks.Label);
    public int NextPlanTick => nextPlanTick;
    public IReadOnlyList<Planned> Plans => plans;
    public IReadOnlyList<HeldRoll> Held => held;
    public IReadOnlyList<LogLine> Log => log;
    public IReadOnlyList<LogLine> Chronicle => chronicle;
    public IReadOnlyList<LogLine> History => history;
    public IReadOnlyList<LogLine> Chapters => chapters;
    public bool WritesChapter => writer != null;
    public bool ChecksChapter => writer?.Result != null;
    public bool ChapterAwaitsClick => AwaitsClick && writer?.AwaitsClick == true;
    public IReadOnlyList<LogLine> Decisions => decisions;
    public int NextId() => nextId++;
    public int CondensedUntil => condensedUntil;
    public bool ChronicleFull => ChronicleLength(lasting: false) > FullChronicle;
    private int ChronicleLength(bool lasting) => chronicle.Where(line => line.lasting == lasting).Sum(line => line.text.Length);

    public override void GameComponentTick()
    {
        if (Active || AddOn.Alone) AddOn.Tick();
        if (AddOn.Alone) return;
        int now = Now;
        if (now % 60 == 7) RunDue();
        if (now % 250 == 19) Truce.Tend(this);
        if (!Active) { LetRollsGo(); return; }
        if (scan != null) ScanTick();
        if (now % 250 == 11) { TendHeldRolls(); TendSky(); }
        if (now % 250 == 13) WatchFight();
        if (now % 250 == 17) StartPlanning();
        if (now % 250 == 21) Remarks.Tend(this);
        if (now % Storyteller.CheckInterval == 23 && !AiInCharge) StandIn.Run(this);
    }

    public override void GameComponentUpdate()
    {
        if (AddOn.Alone) { AddOn.Update(); return; }
        // The scenario's own introduction, which pauses the game too, comes first.
        if (!Settings.Current.welcomed && !Find.WindowStack.WindowsForcePause) Find.WindowStack.Add(new Dialog_Welcome());
        if (!Active && Find.WindowStack.IsOpen<Page_SelectStorytellerInGame>()) return; // There, a click to read about a storyteller already chooses it.
        Work();
        object asks = AwaitsClick ? Asks : null;
        if (told == asks) return;
        TakeLetter();
        if (asks != null)
        {
            told = asks;
            SendLetter = (ChoiceLetter_Send)LetterMaker.MakeLetter(Say("Unwritten.RequestReady"), Alert_Send.What, DefDatabase<LetterDef>.GetNamed("Unwritten_Send"));
            // SendLetterHook shows it outside the letter stack, so what the game does when a letter comes is done here.
            SendLetter.arrivalTime = UnityEngine.Time.time;
            SendLetter.def.arriveSound.PlayOneShotOnCamera();
            if (Prefs.AutomaticPauseMode >= SendLetter.def.pauseMode) Find.TickManager.Pause();
        }
    }

    private void TakeLetter() => (told, SendLetter) = (null, null);

    private void Work()
    {
        if (Active) AddOn.Update();
        else AddOn.Stop();
        if (!Active || !Settings.Current.aiOn)
        {
            talk?.Cancel();
            writer?.Cancel();
            (talk, writer, scan) = (null, null, null);
            readyToPlan = Clicked = false;
            return;
        }
        if (writer?.Poll() == true) ChapterDone();
        if (talk == null || !talk.Poll()) return;
        var done = talk;
        talk = null;
        if (done.Result != null) Accept(done.Result);
        else PlanningFailed(done.Problem, done.HitLimit, done.Unsent);
    }

    private void StartPlanning()
    {
        if (teller != game.storyteller.def)
        {
            if (teller != null)
            {
                Remarks.Drop();
                PlanSoon();
            }
            teller = game.storyteller.def;
        }
        if (Thinking || !Settings.Current.aiOn || Now < nextPlanTick) return;
        readyToPlan = false;
        var missing = Settings.Current.Missing;
        if (missing != null && Settings.Current.BackupAis.All(each => each.Missing != null)) { PlanningFailed(new("Unwritten.SeeSettings", missing), unsent: true); return; }
        if (Settings.Current.AtLimit) { PlanningFailed(LimitText, limit: true); return; }
        if (Colony.Home == null) { nextPlanTick = Now + GenDate.TicksPerHour; return; }
        if (missing == null && Settings.Current.AskFirst && !Clicked) { readyToPlan = true; return; }
        Clicked = false;
        try { scan = new Scan(); }
        catch (Exception e) { ReportFailed(e); }
    }

    private void ScanTick()
    {
        try
        {
            if (!scan.Tick()) return;
            var done = scan;
            scan = null;
            // Ticks run before GameComponentUpdate, so aiOn may be off already.
            if (done.Map == null || done.Map != Colony.Home || done.Service != Settings.Current.Service || !Settings.Current.aiOn) return;
            if (done.Missing && Settings.Current.Missing == null) return; // Nobody was asked for the click it needs now.
            goneMeanwhile.Clear();
            planAgainSoon = Clicked = false;
            talk = new Conversation(this, done, done.Map);
        }
        catch (Exception e) { ReportFailed(e); }
    }

    private void ReportFailed(Exception e)
    {
        Verse.Log.Warning("[Unwritten] Could not make the report for the AI. " + e);
        scan = null;
        PlanningFailed(new("Unwritten.ReportFailed", Text.Clean(e.GetBaseException().Message, 120)));
    }

    public static Phrase LimitText => new("Unwritten.LimitReached." + Settings.Current.callPeriod);

    public void PlanNow(bool byPlayer = false) => (nextPlanTick, Clicked) = (Now, Clicked || byPlayer);

    // The second half of a double click is not meant for the next request.
    public bool JustClicked => UnityEngine.Time.realtimeSinceStartup < clickedAt + 0.5f;

    public void Click()
    {
        if (!AwaitsClick || JustClicked) return;
        clickedAt = UnityEngine.Time.realtimeSinceStartup;
        if (writer?.AwaitsClick == true) writer.Click();
        else if (talk?.AwaitsClick == true) talk.Click();
        else if (readyToPlan) (Clicked, readyToPlan) = (true, false);
        else if (check?.AwaitsClick == true) check.Click();
        else AddOn.Click();
        TakeLetter();
    }

    public void TryAgain()
    {
        bool drop = talk?.OtherChosen == true;
        if (drop)
        {
            talk.Cancel();
            (talk, Clicked) = (null, false);
        }
        if (drop || problem != null) PlanNow();
    }

    public void PlanSoon(int apart = MinTicksBetweenPlans)
    {
        if (talk != null) planAgainSoon = true;
        if (failures > 0) return;
        nextPlanTick = Math.Min(nextPlanTick, Math.Max(Now + GenDate.TicksPerHour, lastPlanTick + apart));
    }

    private void PlanningFailed(Phrase why, bool limit = false, bool unsent = false)
    {
        Clicked = false;
        bool known = (limit || unsent) && why.English == problem?.English;
        problem = why;
        if (unsent) failures = Math.Max(failures, 1);
        else if (!limit) failures++;
        nextPlanTick = Now + (limit ? GenDate.TicksPerHour : unsent ? 4 * GenDate.TicksPerHour : Math.Min(GenDate.TicksPerDay, 4 * GenDate.TicksPerHour << Math.Min(failures - 1, 3)));
        if (!known) Decide(limit ? why : new("Unwritten.NoNewPlan", why), problem: true);
    }

    public void WriteChapter()
    {
        if (writer == null && ChapterWriter.WhyNot(this) == null) writer = new ChapterWriter(this);
    }

    private void ChapterDone()
    {
        var done = writer;
        writer = null;
        if (done.Result == null) Messages.Message(Say("Unwritten.NoChapterWritten", done.Problem), MessageTypeDefOf.NegativeEvent, historical: false);
        else TellReady(done.Result, done.Problem != null ? new("Unwritten.ChapterNotChecked", done.Problem) : done.Corrected is { } count ? new("Unwritten.ChapterChecked", $"{count}") : null);
    }

    public void Add(LogLine chapter)
    {
        chapters.Add(chapter);
        if (Settings.Current is { checkChapters: true, AskFirst: true }) TellReady(chapter);
    }

    private static void TellReady(LogLine chapter, Phrase check = null)
    {
        Phrase ready = new("Unwritten.ChapterReady", ChapterWriter.TitleOf(chapter));
        Messages.Message((check == null ? ready : new("Unwritten.NextSentence", ready, check)).Shown, MessageTypeDefOf.PositiveEvent, historical: false);
    }

    private void Accept(Plan plan)
    {
        failures = 0;
        problem = null;
        lastPlanTick = Now;
        nextPlanTick = Now + (int)(Settings.Current.planDays * GenDate.TicksPerDay);
        coveredUntil = nextPlanTick + GraceTicks;

        if (plan.Reason != "") Decide(plan.Reason);
        if (plan.ByBackupAi != null) Decide(plan.ByBackupAi, problem: true);
        foreach (var title in plans.Where(item => plan.Cancel.Contains(item.id)).Select(item => item.title).ToList())
            Record($"You cancelled \"{title}\"");
        plans.RemoveAll(item => plan.Cancel.Contains(item.id));
        if (Now < worldStoryEnd && plan.Cancel.Contains(worldStory)) worldStoryEnd = Now;
        AddOn.Cancel(plan.Cancel);
        plan.Extra?.Invoke();
        // From now, not from the report: a long think at full speed can take a day, and everything would come at once.
        foreach (var item in plan.Events)
        {
            int start = Now + Steps.Hours(item.InHours);
            var planned = Schedule(item.Title, item.Steps, start, mapId: plan.MapId);
            planned.why = item.Why;
            if (Steps.EndOfWorldStory(item.Steps, start) is { } end) (worldStory, worldStoryEnd) = (planned.id, end);
        }
        if (plan.Weather.Count > 0 && Colony.HomeOf(plan.MapId) is { } map)
        {
            Sky.RemoveAll(entry => entry.mapId == map.uniqueID);
            Sky.AddRange(plan.Weather.Select(entry => new SkyPlan { mapId = map.uniqueID, weather = entry.Name, ticks = Steps.Hours(entry.Hours) }));
            Rolls.StartPlannedWeather(map);
        }
        foreach (var choice in plan.Rolls) DecideRoll(choice);
        Prayers.Answer(this, plan); // Before the next line, because its answer can be a letter about them.
        foreach (var pawn in goneMeanwhile) Forget(pawn, inNewPlan: true);
        if (planAgainSoon) PlanSoon();
        judgedUntil = plan.Asked;
        if (plan.Feeling != 0 && plan.Teller == game.storyteller.def) Feel(plan.Feeling, plan.Because);

        if (plan.Notes != "" || plan.Heard.Count == 0) Notes = plan.Notes; // A plan that is hardly more than an answer must not wipe them.
        Plot = plan.Plot ?? Plot;
        if (plan.ChronicleRewrite != "" && ChronicleFull)
        {
            chronicle.RemoveAll(line => !line.lasting);
            chronicle.Add(new LogLine { tick = Now, text = plan.ChronicleRewrite });
        }
        if (plan.ChronicleAdd != "") Chronicled(new LogLine { tick = Now, text = plan.ChronicleAdd });
        condensedUntil = Math.Max(condensedUntil, plan.CondensedUntil);
        ShortenChronicle(lasting: false, 2 * FullChronicle);
        ShortenChronicle(lasting: true, MaxLastingChronicle);
        Remarks.Take(this, planAgainSoon ? [] : plan.Remarks); // Too much has happened since they were written.
        if (Prefs.DevMode) Verse.Log.Message($"[Unwritten] New plan with {plan.Events.Count} events.");
    }

    private void Feel(float change, string because)
    {
        var attitude = Attitude;
        if (attitude == null) attitudes.Add(attitude = new Attitude { teller = game.storyteller.def.defName });
        Record($"{Prayers.Name} took this to heart: {because} ({change:+0;-0})");
        if (attitude.Move(change, because) is not { } news) return;
        Decide(news);
        Messages.Message(news.Shown, MessageTypeDefOf.NeutralEvent, historical: false);
    }

    private void Chronicled(LogLine line)
    {
        chronicle.Add(line);
        history.Add(line);
    }

    private void ShortenChronicle(bool lasting, int most)
    {
        // shortcut: after about 80 deaths nothing else fits beside them, raise MaxLastingChronicle if colonies get there.
        while (ChronicleLength(lasting) > most)
            chronicle.Remove(chronicle.Find(line => line.lasting == lasting && !line.text.EndsWith(" died")) ?? chronicle.Find(line => line.lasting == lasting));
    }

    public Planned Schedule(Phrase title, JsonArray steps, int tick, int giveUpTick = 0, string rollKey = "", int mapId = -1)
    {
        var item = new Planned
        {
            id = nextId++, tick = tick, title = title, steps = steps.ToJsonString(), rollKey = rollKey, mapId = mapId,
            giveUpTick = giveUpTick > 0 ? giveUpTick : tick + GenDate.TicksPerDay / 2,
        };
        plans.Add(item);
        return item;
    }

    public void StartTruce(Faction faction, int end)
    {
        Truces.Add(new Truce { faction = faction, end = end });
        foreach (var item in plans.Where(item => !item.promised && Steps.RaidsBefore(item, faction, end)).ToList())
        {
            plans.Remove(item);
            Note(new("Unwritten.CancelledByTruce", item.title, Text.Clean(faction.Name, 40)));
        }
    }

    private void RunDue()
    {
        if (check != null && (!AiInCharge || !Settings.Current.checkLetters || !plans.Contains(check.Item)))
        {
            check.Cancel();
            check = null;
        }
        // The player may have paid for a promise, so it comes under any storyteller.
        foreach (var item in plans.Where(item => item.tick <= Now && (Active || item.promised)).ToList())
        {
            if (Recorder.Asking) return;
            if (AiInCharge && NewsFor(item) != null && Steps.WaitsUntil(item) == null)
            {
                item.tick = Now + GenDate.TicksPerHour;
                item.giveUpTick = Math.Max(item.giveUpTick, item.tick + GenDate.TicksPerDay / 2);
                continue;
            }
            if (Briefing.Safely("the check of an event", () => InCheck(item))) continue;
            if (!plans.Remove(item)) continue; // Removed before it runs, so an event that breaks can't come back every tick.
            if (Now <= item.giveUpTick) Run(item);
        }
    }

    private bool InCheck(Planned item)
    {
        if (item.textsChecked || !AiInCharge || Colony.HomeOf(item.mapId) is not { } map) return false;
        if (check?.Item != item)
        {
            if (!Settings.Current.checkLetters || Now > item.tick + LetterCheck.MaxTicks || !Tells(item) || Steps.CheckedLater(item, map)) return false;
            if (check != null) return true;
            if (!LetterCheck.Possible) return false;
            check = new LetterCheck(item);
        }
        if (check.Waits(this, map)) return true;
        item.textsChecked = true;
        item.giveUpTick = Math.Max(item.giveUpTick, Now + GenDate.TicksPerDay / 2);
        if (check.Drop)
        {
            plans.Remove(item);
            Note(new("Unwritten.CancelledAsUntrue", item.title));
        }
        check = null;
        return false;
    }

    // The text of a custom event is only the idea, and it has cost many requests.
    private static bool Tells(Planned item) => item.rollKey == "" && Json.Array(item.steps) is var steps && !(steps is [JsonObject first, ..] && first.Str("do") == "custom") && Steps.Texts(steps, "text").Any();

    // Such as a marriage since the AI last read its plans, so that a letter may still call them engaged.
    public LogLine NewsFor(Planned item)
    {
        if (item.promised || !Tells(item)) return null;
        string words = string.Join("\n", Steps.Texts(Json.Array(item.steps)).Prepend(item.title.English));
        return History.Reverse().TakeWhile(line => line.tick >= judgedUntil).FirstOrDefault(line => line.lasting
            && line.phrase?.Is("Unwritten.Joined") != true && line.phrase?.Is("Unwritten.CameHome") != true // Only the AI's own plans bring them, and go on with them.
            && Regex.Matches(line.text, @"#\d+").SelectMany(tag => Colony.Anyone(tag.Value)).Any(pawn => Steps.Names(words, pawn)));
    }

    private void Run(Planned item)
    {
        var map = Colony.HomeOf(item.mapId);
        if (map == null) { PlanAgain(item, Json.Array(item.steps), GenDate.TicksPerHour, retry: true); return; }
        item.mapId = map.uniqueID;
        Rolls.Releasing = true;
        try { Steps.RunList(Json.Array(item.steps), new Scene(this, map, item)); }
        catch (Exception e) { Verse.Log.Warning($"[Unwritten] \"{item.title}\" was stopped. {e}"); }
        finally { Rolls.Releasing = false; }
        if (item.why != "") Decide(new("Unwritten.TitleAndWhy", item.title, item.why));
    }

    public void PlanRest(Planned item, IEnumerable<JsonObject> left, int ticks, bool retry) =>
        PlanAgain(item, new JsonArray([.. left.Select(step => step.DeepClone())]), ticks, retry);

    private void PlanAgain(Planned item, JsonArray left, int ticks, bool retry)
    {
        string why = retry ? item.why : "";
        if (retry) item.why = "";
        if (retry && Now + ticks > item.giveUpTick)
        {
            Note(new("Unwritten.Dropped", item.title));
            Steps.TellWhyNot(item.title, left.OfType<JsonObject>());
            return;
        }
        var rest = Schedule(item.title, left, Now + ticks, retry ? item.giveUpTick : 0, item.rollKey, item.mapId);
        (rest.id, rest.why, rest.promised) = (item.id, why, item.promised); // The AI may be about to cancel it by the id it was told.
        rest.textsChecked = item.textsChecked && ticks <= GenDate.TicksPerHour;
    }

    // What was agreed or asked while the AI was thinking is newer than their leaving, and may be the reward for it.
    public void Forget(Pawn gone, bool inNewPlan = false)
    {
        if (talk != null) goneMeanwhile.Add(gone);
        AddOn.Forget(gone);
        held.RemoveAll(roll => Steps.Strip([JsonNode.Parse(roll.step)], gone));
        foreach (var item in plans.Where(item => !(inNewPlan && item.promised)).ToList())
        {
            var steps = Json.Array(item.steps);
            if (!Steps.Strip(steps, gone)) continue;
            item.steps = steps.ToJsonString();
            if (!Steps.DoNothing(steps.OfType<JsonObject>())) continue;
            plans.Remove(item);
            if (item.rollKey == "") Note(new("Unwritten.CancelledAbout", item.title, Colony.Tag(gone)));
        }
        foreach (var letter in Find.LetterStack.LettersListForReading.OfType<ChoiceLetter_Story>().Where(letter => letter.choices != "[]" && !(inNewPlan && letter is not ChoiceLetter_Answer)).ToList())
            if (letter.Forget(gone)) Note(new("Unwritten.LetterWithdrawn", letter.Title, Colony.Tag(gone)));
    }

    public void Answered(Phrase title, string choice, JsonArray steps, int mapId = -1)
    {
        Record($"The player answered \"{title}\" with: {choice}", told: true);
        if (steps is { Count: > 0 })
        {
            var item = Schedule(title, steps, Now, mapId: mapId);
            item.promised = item.textsChecked = true; // Not checked, because the player waits for what they just chose.
        }
        PlanSoon();
    }

    public bool Hold(string kind, string key, JsonObject step, Phrase what)
    {
        string rollKey = kind + ":" + key;
        int since = Now;
        if (kind == "mental_break")
        {
            int pawn = int.Parse(key);
            if (!breakHeldSince.TryAdd(pawn, Now)) since = breakHeldSince[pawn];
            if (Now - since >= MaxHoldTicks) return false;
        }
        if (held.Any(roll => roll.kind == kind && roll.key == key) || plans.Any(item => item.rollKey == rollKey)) return true;
        held.Add(new HeldRoll { id = nextId++, kind = kind, key = key, step = step.ToJsonString(), what = what, since = since });
        if (kind is "mental_break" or "prison_break" or "slave_rebellion") PlanSoon();
        return true;
    }

    public void ForgetHold(int pawnId)
    {
        breakHeldSince.Remove(pawnId);
        held.RemoveAll(roll => roll.kind == "mental_break" && roll.key == pawnId.ToString());
    }

    private void DecideRoll(RollChoice choice)
    {
        var roll = held.Find(roll => roll.id == choice.Id);
        if (roll == null) return;
        held.Remove(roll);
        if (choice.Action == "drop") { NoteRoll(new("Unwritten.Prevented", roll.what)); return; }
        if (choice.Action == "change") roll.step = choice.Step.ToJsonString();
        int latest = roll.since + MaxHoldTicks;
        int when = choice.Action == "delay" ? Math.Min(Now + Steps.Hours(choice.Hours), Math.Max(Now, latest - GenDate.TicksPerHour)) : Now;
        NoteRoll(choice.Action switch { "delay" => new("Unwritten.Delayed", roll.what), "change" => new("Unwritten.Changed", NewBreak(choice), roll.what), _ => new("Unwritten.Allowed", roll.what) });
        Release(roll, when);

        void NoteRoll(Phrase decision) => Note(choice.Why == "" ? decision : new("Unwritten.WithReason", decision, choice.Why));
    }

    private static Phrase NewBreak(RollChoice choice) =>
        DefDatabase<MentalBreakDef>.GetNamedSilentFail(choice.Step.Str("name")) is { } def ? Colony.NameOf(def, def.mentalState) : new Phrase("Unwritten.SomethingElse");

    private void Release(HeldRoll roll, int when) =>
        Schedule(roll.what, [JsonNode.Parse(roll.step)], when, Math.Max(roll.kind == "mental_break" ? when : when + GenDate.TicksPerDay / 2, roll.since + MaxHoldTicks), roll.kind + ":" + roll.key);

    private void TendHeldRolls()
    {
        bool inCharge = AiInCharge;
        foreach (var roll in held.ToList())
        {
            bool tooLong = Now - roll.since >= MaxHoldTicks;
            if (inCharge && !tooLong && !Settings.Current.leftToGame.Contains(roll.kind)) continue;
            held.Remove(roll);
            bool released = !tooLong || roll.kind != "mental_break";
            if (released) Release(roll, Now);
            Record((released ? "Went ahead without your decision: " : "Back to the game's dice, because it waited too long: ") + roll.what);
        }
        if (inCharge && !Thinking && held.Any(roll => Now - roll.since >= GenDate.TicksPerHour)) PlanSoon(MinTicksBeforeRollPlan);
        if (breakHeldSince.Count == 0) return;
        var people = Colony.People().ToDictionary(pawn => pawn.thingIDNumber);
        foreach (int id in breakHeldSince.Keys.ToList())
            if (!people.TryGetValue(id, out var pawn) || Colony.MoodAllows(pawn) == MentalBreakIntensity.None) ForgetHold(id);
    }

    private void LetRollsGo()
    {
        foreach (var roll in held) Record("Back to the game's dice, because another storyteller took over: " + roll.what);
        held.Clear();
        breakHeldSince.Clear();
        Remarks.Drop();
    }

    private void TendSky() => Sky.RemoveAll(entry => Settings.Current.leftToGame.Contains("weather") || !Find.Maps.Any(map => map.uniqueID == entry.mapId));

    public (WeatherDef def, int ticks) NextWeather(Map map)
    {
        while (Sky.Find(entry => entry.mapId == map.uniqueID) is { } next)
        {
            var def = DefDatabase<WeatherDef>.GetNamedSilentFail(next.weather);
            bool possible = def != null && Rolls.PossibleWeather(map).Contains(def);
            // The game makes rain much more likely then. 0.1 is where rain begins in WeatherDecider.
            if (possible && def.rainRate <= 0.1f && map.fireWatcher.LargeFireDangerPresent) return default;
            Sky.Remove(next);
            if (possible) return (def, next.ticks);
        }
        return default;
    }

    public void Record(string text, bool told = false, bool common = false)
    {
        log.Add(new LogLine { tick = Now, text = Text.Clean(text, 260), told = told, common = common });
        if (log.Count > MaxLogLines) log.RemoveRange(0, log.Count - MaxLogLines);
    }

    public void Milestone(Phrase phrase, bool ownLetter = false)
    {
        Record(phrase.English, told: true);
        Chronicled(new LogLine { tick = Now, text = Text.Clean(phrase.English, 120), phrase = phrase, lasting = true, awaitsLetter = ownLetter });
        if (ownLetter) PlanSoon();
    }

    public List<LogLine> AwaitingLetter(HashSet<int> cancelled)
    {
        var coming = plans.Where(item => !cancelled.Contains(item.id)).SelectMany(item => Json.Array(item.steps).OfType<JsonObject>()).SelectMany(Steps.MomentsIn).ToHashSet();
        return History.Reverse().TakeWhile(line => Now - line.tick < 3 * GenDate.TicksPerDay).Where(line => line.awaitsLetter && !coming.Contains(line.text)).Take(12).Reverse().ToList();
    }

    public void LetterCame(JsonObject letter)
    {
        var moments = Steps.MomentsIn(letter).ToHashSet();
        foreach (var line in history.Where(line => line.awaitsLetter && moments.Contains(line.text))) line.awaitsLetter = false;
    }

    public void Decide(Phrase phrase, bool problem = false)
    {
        decisions.Add(new LogLine { tick = Now, text = Text.ForPlayer(Text.Clean(phrase.English, 400)), phrase = phrase.Saved == "" ? null : phrase, problem = problem });
        if (decisions.Count > 200) decisions.RemoveAt(0);
    }

    public void Note(Phrase phrase)
    {
        Decide(phrase);
        Record(phrase.English);
    }

    // The English text is there for saves from before the translations, and for a phrase that no longer exists.
    internal static void Look(ref Phrase phrase, string name)
    {
        string english = phrase?.English ?? "", saved = phrase?.Saved ?? "";
        Scribe_Values.Look(ref english, name, "");
        Scribe_Values.Look(ref saved, name + "Phrase", "");
        if (Scribe.mode == LoadSaveMode.LoadingVars) phrase = Phrase.Load(saved, english);
    }

    private void WatchFight()
    {
        bool now = Colony.Home?.dangerWatcher.DangerRating == StoryDanger.High;
        if (fighting && !now) PlanSoon();
        fighting = now;
        try { Fights.Look(this); }
        catch (Exception e) { Verse.Log.WarningOnce("[Unwritten] Could not follow a fight. " + e, 0x51A4); }
    }

    private const int MaxThreats = 50;

    public IReadOnlyList<PastThreat> Threats => threats;
    // Threats from before the mod are only in the game's own statistics.
    public int ThreatsInAll => threatsInAll >= 0 ? threatsInAll : threatsInAll = Find.StoryWatcher.statsRecord.numThreatBigs;

    public void RecordThreat(string what, string by, IIncidentTarget target)
    {
        threatsInAll = ThreatsInAll + 1;
        threats.Add(new PastThreat
        {
            tick = Now, what = Text.Clean(what, 60), by = Text.Clean(by, 60),
            place = target is Caravan ? "a caravan" : target is Map map && map != Colony.Home ? Text.Clean(map.Parent?.LabelCap ?? "another map", 40) : "home",
        });
        if (threats.Count > MaxThreats) threats.RemoveAt(0);
    }

    // The game remembers only the last big threat of each map, and none on a caravan.
    public List<int> ThreatTicks(Map map) => Find.Maps.Where(other => other == map || other.IsPlayerHome).Select(other => other.StoryState.LastThreatBigTick).Where(tick => tick >= 0)
        .Concat(threats.Select(threat => threat.tick)).Distinct().ToList();

    public bool TooSoon(Map map) => ThreatTicks(map).Any(tick => Now - tick < Gap(Rare.BigThreat));
    public bool TooSoonAfterAi => threats.Any(threat => threat.by == PastThreat.ByAi && Now - threat.tick < Gap(Rare.BigThreat));

    public static int FirstBigThreatTick => Find.TickManager.SettleTick + (int)(Current.Rhythm.FirstDay * GenDate.TicksPerDay);

    // Up to 6 days on easier difficulties, because Randy's own single day would allow a raid every day.
    public static float ThreatGapDays => Math.Max(Current.Rhythm.GapDays, Math.Clamp(3 / Math.Max(0.01f, Find.Storyteller.difficulty.threatScale), 1, 6));

    public static int Gap(Rare what) => (int)((what == Rare.BigThreat ? ThreatGapDays : 3) * GenDate.TicksPerDay);

    public List<(Rare what, int tick)> RareTicks(Map map, HashSet<int> cancelled)
    {
        List<(Rare, int)> found = [.. ThreatTicks(map).Select(tick => (Rare.BigThreat, tick))];
        foreach (var other in Find.Maps.Where(other => (other == map || other.IsPlayerHome) && Catalog.ShipSiege(other)))
            found.AddRange(Steps.Throughout(Rare.BigThreat, Now, Math.Max(Now, Catalog.SiegeEnd(other))));
        if (lastSettlementTick >= 0) found.Add((Rare.Settlement, lastSettlementTick));
        foreach (var item in plans.Where(item => !cancelled.Contains(item.id)))
        {
            int tick = item.tick, latest = tick;
            found.AddRange(Steps.RareTicks(Json.Array(item.steps), ref tick, ref latest));
        }
        return found;
    }

    public int AllowedTick(Map map, Rare what)
    {
        int free = what == Rare.BigThreat ? Math.Max(Now, FirstBigThreatTick) : Now;
        foreach (int tick in RareTicks(map, []).Where(rare => rare.what == what).Select(rare => rare.tick).Order())
            if (tick - free < Gap(what)) free = Math.Max(free, tick + Gap(what));
        return free;
    }

    public override void ExposeData()
    {
        Look(ref plans, "plans");
        Look(ref held, "held");
        Look(ref Sky, "sky");
        Look(ref Truces, "truces");
        Look(ref log, "log");
        Look(ref chronicle, "chronicle");
        history ??= chronicle; // Older saves have only the chronicle.
        Look(ref history, "history");
        Look(ref chapters, "chapters");
        Look(ref decisions, "decisions");
        Scribe_Collections.Look(ref breakHeldSince, "breakHeldSince", LookMode.Value, LookMode.Value);
        Scribe_Values.Look(ref Notes, "notes", "");
        Scribe_Deep.Look(ref Plot, "plot");
        Look(ref problem, "problem");
        Scribe_Values.Look(ref nextId, "nextId", 1);
        Scribe_Values.Look(ref nextPlanTick, "nextPlanTick");
        Scribe_Values.Look(ref lastPlanTick, "lastPlanTick", -GenDate.TicksPerDay);
        Scribe_Values.Look(ref coveredUntil, "coveredUntil");
        Scribe_Values.Look(ref condensedUntil, "condensedUntil");
        Scribe_Values.Look(ref failures, "failures");
        AddOn.ExposeData();
        Scribe_Deep.Look(ref Fights, "fights");
        Scribe_Deep.Look(ref Prayers, "prayers");
        Scribe_Deep.Look(ref Remarks, "remarks");
        Scribe_Values.Look(ref lastSettlementTick, "lastSettlementTick", -1);
        Scribe_Values.Look(ref worldStory, "worldStory");
        Scribe_Values.Look(ref worldStoryEnd, "worldStoryEnd", -1);
        Scribe_Collections.Look(ref changed, "changed", LookMode.Value, LookMode.Value);
        Scribe_Values.Look(ref hideout, "hideout", -1);
        Scribe_Values.Look(ref backup, "backup", Settings.Current.backup, forceSave: true); // forceSave, because the default is a setting that can change later.
        Scribe_Values.Look(ref personality, "personality", "");
        Scribe_Values.Look(ref portrait, "portrait", "");
        Look(ref attitudes, "attitudes");
        Scribe_Values.Look(ref judgedUntil, "judgedUntil");
        Scribe_Values.Look(ref toKnow, "toKnow", "");
        Look(ref threats, "threats");
        Scribe_Values.Look(ref threatsInAll, "threatsInAll", -1);
        if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
        Truces.RemoveAll(truce => truce.faction == null);
        breakHeldSince ??= [];
        changed ??= [];
        foreach (var chapter in chapters.Where(chapter => chapter.alreadyTold < 0)) chapter.alreadyTold = ChapterWriter.ToldAt(log, chapter.tick); // From an older save, which doesn't say.
        if (problem?.English == "") problem = null;
        Fights ??= new Fights();
        Prayers ??= new Prayers();
        Remarks ??= new Remarks();
    }

    public override void LoadedGame()
    {
        foreach (var item in plans.Where(item => !Steps.Known(item)).ToList())
        {
            plans.Remove(item);
            Note(new("Unwritten.ModMissing", item.title));
        }
        AddOn.Loaded();
    }

    internal static void Look<T>(ref List<T> list, string name)
    {
        Scribe_Collections.Look(ref list, name, LookMode.Deep);
        if (Scribe.mode == LoadSaveMode.PostLoadInit) list = list?.Where(entry => entry != null).ToList() ?? [];
    }
}

public sealed class StandIn
{
    private StorytellerDef def;
    private List<StorytellerComp> comps;

    public List<StorytellerComp> CompsOf(StorytellerDef backup)
    {
        if (def == backup) return comps;
        def = backup;
        // Skip what our own storyteller already runs, or endings and story quests would come twice.
        return comps = def.comps.Where(props => props.Enabled && !Catalog.Ours.comps.Any(own => Same(own, props))).Select(props =>
        {
            var comp = (StorytellerComp)Activator.CreateInstance(props.compClass);
            comp.props = props;
            comp.Initialize();
            return comp;
        }).ToList();
    }

    public void Run(GameMaster master)
    {
        var comps = CompsOf(master.Backup);
        var storyteller = Find.Storyteller;
        var ours = storyteller.storytellerComps;
        foreach (var comp in comps)
        {
            var found = new List<FiringIncident>();
            try
            {
                // The game seeds each component's timing with its place in this list, so ours is swapped out meanwhile.
                storyteller.storytellerComps = comps;
                found.AddRange(storyteller.MakeIncidentsForInterval(comp, storyteller.AllIncidentTargets.ToList()));
            }
            catch (Exception e) { Log.WarningOnce($"[Unwritten] Part of the backup storyteller failed: {comp}. {e}", comp.GetType().GetHashCode()); }
            finally { storyteller.storytellerComps = ours; }

            foreach (var incident in found)
            {
                if (Catalog.IsBigThreat(incident.def) && master.TooSoonAfterAi) continue;
                try
                {
                    using (Recorder.Watch("the backup storyteller " + def.label)) Recorder.Fire(incident, out _);
                }
                catch (Exception e) { Log.Warning($"[Unwritten] The event {incident.def.defName} failed and was skipped. {e}"); }
            }
        }
    }

    private static bool Same(StorytellerCompProperties a, StorytellerCompProperties b) =>
        a.GetType() == b.GetType() && a.GetType().GetFields().Where(field => field.FieldType == typeof(IncidentDef) || field.FieldType == typeof(ThingDef))
            .All(field => field.GetValue(a) == field.GetValue(b));
}

// Without the mod the game would load no storyteller at all, so a save names the backup, and ours beside it.
[HarmonyPatch(typeof(Storyteller), nameof(Storyteller.ExposeData))]
public static class SavedStoryteller
{
    private const string Ours = "unwrittenStoryteller";

    private static void Prefix(Storyteller __instance, out StorytellerDef __state)
    {
        __state = Scribe.mode == LoadSaveMode.Saving && __instance.def is { } def && Catalog.IsOurs(def) ? def : null;
        if (__state == null) return;
        Scribe_Defs.Look(ref __state, Ours);
        __instance.def = GameMaster.Current?.Backup ?? StorytellerDefOf.Cassandra;
    }

    private static void Postfix(Storyteller __instance)
    {
        if (Scribe.mode != LoadSaveMode.LoadingVars) return;
        StorytellerDef ours = null;
        Scribe_Defs.Look(ref ours, Ours);
        if (ours != null) __instance.def = ours; // Before the game makes its components.
    }

    // Also when saving broke, or the colony would lose the AI.
    private static void Finalizer(Storyteller __instance, StorytellerDef __state)
    {
        if (__state != null) __instance.def = __state;
    }
}
