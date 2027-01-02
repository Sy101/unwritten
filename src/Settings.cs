using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using UnityEngine;
using static Unwritten.Phrase;

namespace Unwritten;

public enum Period { Hour, Day, Week }

public class BackupAi : IExposable
{
    public string service = "", model = "";

    public void ExposeData()
    {
        Scribe_Values.Look(ref service, "service", "");
        Scribe_Values.Look(ref model, "model", "");
        model = model.Replace("\n", "\\n"); // As with program below.
    }
}

public class Settings : ModSettings
{
    public static Settings Current = new();

    public static readonly (string id, int seconds)[] Efforts = [("low", 90), ("medium", 150), ("high", 240), ("xhigh", 420), ("max", 600)];

    public const int MaxCallLimit = 1000;
    public static readonly Regex ModelName = new(@"^[A-Za-z0-9~][\w.:/@\[\]-]{0,99}$"); // Never a dash first, or a program would read it as an option.
    private static readonly Regex LocalModelName = new(@"^[^\p{C}]{1,300}\z"); // Only ever sent, and with llama.cpp or vLLM it can be the path of a file.

    public bool welcomed;
    public bool aiOn = true;
    public bool unusualEvents = true;
    public bool? askFirst; // Null until the player decides.
    public bool AskFirst => askFirst ?? (Service.OnPlan || backupAis.Any(each => Service.Get(each.service).OnPlan));
    public string service = "claude";
    public bool serviceChosen;
    public string model = "sonnet";
    public string address = Service.LocalAddress;
    public string takenModel;
    internal Dictionary<string, string> keys = [];
    public string effort = "low";
    public int callLimit = 40;
    public Period callPeriod = Period.Hour;
    public int timeoutSeconds = 90;
    public float planDays = 1;
    public string backup = "Cassandra";
    public string personality = "", portrait = "";
    public string program = "";
    public bool everyonePrays;
    public bool talk;
    public bool remarks = true;
    public bool remindOfQuests;
    public bool gossip = true;
    public bool checkChapters, checkLetters;
    public string correctionModel = "", correctionEffort = "";
    public List<BackupAi> backupAis = []; // Not to be confused with "backup", the storyteller of the game.
    public int peopleListed = 24, factionsListed = 20, activeQuestsListed = 12, recentDays = 7, eventsListed = 150, questsListed = 60, settlementsListed = 10;
    public List<string> leftToGame = [];
    private List<long> callTimes = [];
    private Dictionary<string, Spent> spent = [];
    private readonly ConcurrentQueue<(string service, Used used)> arrived = [];

    public Service Service => Service.Get(service);
    public string Model => Own(model) ?? Service.DefaultModel;

    internal (Service service, string model) Ai => (Service, Model);
    internal object Setup => (Ai, Address, Key, Correcting.model); // What a click is for. Has the key in it, which must not get into a log.
    internal IEnumerable<Settings> BackupAis => Untouched ? [] : backupAis.Select(Using);

    // Only to read from and to set a key: saved, it would replace the player's first AI.
    internal Settings Using(BackupAi ai)
    {
        var copy = (Settings)MemberwiseClone();
        (copy.service, copy.model, copy.correctionModel, copy.serviceChosen) = (ai.service, ai.model, "", true);
        // shortcut: a program that only a backup AI uses is found in its usual places only, give it a location of its own if somebody needs that.
        if (copy.Service.Program != Service.Program) copy.program = "";
        return copy;
    }

    public (string model, string effort, TimeSpan timeout) Planning => (Model, effort, Timeout);
    public (string model, string effort, TimeSpan timeout) Correcting =>
        (Own(correctionModel) ?? Model, correctionEffort == "" ? effort : correctionEffort, Limit(correctionEffort == "" ? timeoutSeconds : Seconds(correctionEffort), Own(correctionModel) ?? Model));

    internal Access With((string model, string effort, TimeSpan timeout) how) => new(Service, ProgramPath, Address, Key, how);

    internal string Own(string typed) => (Service.Local ? LocalModelName : ModelName).IsMatch(typed) ? typed : null;
    internal static int Seconds(string effort) => Efforts.First(each => each.id == effort).seconds;

    public string Address => !Service.Local ? Service.Url : Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.AbsolutePath == "/" ? address.TrimEnd('/') + "/v1" : address;
    public string ProgramPath => Service.Program == null ? null : Programs.Find(Service.Program, program);
    public TimeSpan Timeout => Limit(timeoutSeconds, Model);
    private TimeSpan Limit(int seconds, string model) => TimeSpan.FromSeconds(Math.Max(seconds, Service.Local ? 300 : model == Service.FreeModels ? 180 : 0));

    public string Key
    {
        get => keys.GetValueOrDefault(Service.Id, "");
        set => keys[Service.Id] = value;
    }

    // Only a local model is ever chosen for the player: a plan can be banned, and a key costs money.
    public bool Untouched => !serviceChosen && !Service.Local;
    public static Phrase NoneChosen => new("Unwritten.NoneChosen");
    public bool NeedsLocal => Service.Local && model == "" && address == Service.LocalAddress;

    public bool NeedsAdvice => Service.Local && (Model == "" || Model == takenModel && !Model.Contains("muse", StringComparison.OrdinalIgnoreCase));

    public void Take(Found found)
    {
        if (!Untouched && !NeedsLocal) return;
        Use(found);
        takenModel = Model;
    }

    public void Use(Found found)
    {
        if (!Service.Local || address != found.Address) correctionModel = "";
        (service, model, address) = ("local", found.Model, found.Address);
        model = Model;
    }

    public Phrase Missing => MissingWith(ProgramPath);
    public Phrase MissingWith(string path) =>
        Untouched ? NoneChosen
        : Service.Program != null ? path == null ? new("Unwritten.ProgramNotFound", Service.Name) : null
        : !Service.Local ? Key == "" ? new("Unwritten.NoKey", Service.Name) : null
        : !Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ? new("Unwritten.BadAddress")
        : Model == "" ? new("Unwritten.NoLocalModel") : null;

    public bool AtLimit => CallsUsed >= callLimit;
    public string WhyNoRequest(string busy = null) =>
        !aiOn ? Say("Unwritten.AiIsOff") : Untouched ? NoneChosen.Shown : busy ?? (AtLimit ? GameMaster.LimitText.Shown : null);

    public Phrase Usage
    {
        get
        {
            var calls = new Phrase("Unwritten.Used." + callPeriod, $"{CallsUsed}", $"{callLimit}");
            return Spent is { } so ? new("Unwritten.NextSentence", calls, so.Text) : calls;
        }
    }
    public string UsageDetails => Spent?.Details(Service);
    private Spent Spent
    {
        get
        {
            AddUp();
            return Service.Paid ? spent.GetValueOrDefault(Service.Id) : null;
        }
    }

    public int CallsUsed
    {
        get
        {
            var now = DateTime.UtcNow;
            long from = (callPeriod switch { Period.Hour => now.AddHours(-1), Period.Day => now.AddDays(-1), _ => now.AddDays(-7) }).Ticks, soon = now.AddMinutes(5).Ticks;
            return callTimes.Count(ticks => ticks >= from && ticks <= soon);
        }
    }

    public bool TryUseCall()
    {
        if (AtLimit) return false;
        callTimes.Add(DateTime.UtcNow.Ticks);
        if (callTimes.Count > MaxCallLimit) callTimes.RemoveAt(0);
        Write();
        return true;
    }

    public void Answered(Service service, AiReply reply)
    {
        if (reply.Unsent && callTimes.Count > 0) callTimes.RemoveAt(callTimes.Count - 1);
        Arrived(service, reply.Used);
        if (reply.Unsent || service.Paid) Write();
    }

    public void Arrived(Service service, Used used)
    {
        if (used != null && service.Paid) arrived.Enqueue((service.Id, used));
    }

    private void AddUp()
    {
        while (arrived.TryDequeue(out var next))
        {
            if (!spent.TryGetValue(next.service, out var so)) spent[next.service] = so = new Spent();
            so.Add(next.used);
        }
    }

    // The game's own Write empties the file first, so a crash at that moment would lose the API keys.
    public new void Write()
    {
        string folder = Mod.Content.FolderName, name = Mod.GetType().Name, unfinished = name + ".new";
        try
        {
            LoadedModManager.WriteModSettings(folder, unfinished, this);
            File.Move(PathOf(unfinished), PathOf(name), overwrite: true);
        }
        catch (Exception e) { Log.Warning("[Unwritten] The settings could not be saved. They still count, and are saved with the next request or change. " + e.Message); }

        string PathOf(string file) => Path.Combine(GenFilePaths.ConfigFolderPath, GenText.SanitizeFilename($"Mod_{folder}_{file}.xml")); // As in LoadedModManager.GetSettingsFilename.
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref welcomed, "welcomed");
        Scribe_Values.Look(ref aiOn, "aiOn", true);
        Scribe_Values.Look(ref unusualEvents, "unusualEvents", true);
        string ask = askFirst?.ToString();
        Scribe_Values.Look(ref ask, "askFirst");
        askFirst = bool.TryParse(ask, out bool asks) ? asks : null;
        Scribe_Values.Look(ref service, "service", "claude");
        Scribe_Values.Look(ref serviceChosen, "serviceChosen");
        Scribe_Values.Look(ref model, "model", "sonnet");
        Scribe_Values.Look(ref address, "address", Service.LocalAddress);
        Scribe_Values.Look(ref takenModel, "takenModel");
        Scribe_Collections.Look(ref keys, "keys", LookMode.Value, LookMode.Value);
        Scribe_Values.Look(ref effort, "effort", "low");
        Number(ref callLimit, "callLimit", 40, 1, MaxCallLimit);
        Scribe_Values.Look(ref callPeriod, "callPeriod", Period.Hour);
        Number(ref timeoutSeconds, "timeoutSeconds", 90, 5, 600);
        Scribe_Values.Look(ref planDays, "planDays", 1);
        Scribe_Values.Look(ref backup, "standIn", "Cassandra"); // The name in existing settings files.
        Scribe_Values.Look(ref personality, "personality", "");
        Scribe_Values.Look(ref portrait, "portrait", "");
        Scribe_Values.Look(ref program, "program", "");
        Scribe_Values.Look(ref everyonePrays, "everyonePrays");
        Scribe_Values.Look(ref talk, "talk");
        Scribe_Values.Look(ref remarks, "remarks", true);
        Scribe_Values.Look(ref remindOfQuests, "remindOfQuests");
        Scribe_Values.Look(ref gossip, "gossip", true);
        Scribe_Values.Look(ref checkChapters, "checkChapters");
        Scribe_Values.Look(ref checkLetters, "checkLetters");
        Scribe_Values.Look(ref correctionModel, "correctionModel", "");
        Scribe_Values.Look(ref correctionEffort, "correctionEffort", "");
        Scribe_Collections.Look(ref backupAis, "backupAis", LookMode.Deep);
        Number(ref peopleListed, "peopleListed", 24, 5, 100);
        Number(ref factionsListed, "factionsListed", 20, 5, 60);
        Number(ref activeQuestsListed, "activeQuestsListed", 12, 3, 40);
        Number(ref recentDays, "recentDays", 7, 3, 20);
        Number(ref eventsListed, "eventsListed", 150, 50, 400);
        Number(ref questsListed, "questsListed", 60, 10, 200);
        Number(ref settlementsListed, "settlementsListed", 10, 3, 40);
        Scribe_Collections.Look(ref leftToGame, "leftToGame", LookMode.Value);
        AddUp();
        Scribe_Collections.Look(ref spent, "spent", LookMode.Value, LookMode.Deep);
        var times = callTimes.ConvertAll(ticks => ticks.ToString()); // As text, because the game takes up to 8 ms to write this many numbers.
        Scribe_Collections.Look(ref times, "callTimes", LookMode.Value);
        if (Scribe.mode != LoadSaveMode.LoadingVars) return;
        leftToGame ??= [];
        callTimes = (times ?? []).Where(time => long.TryParse(time, out _)).Select(long.Parse).ToList();
        keys ??= [];
        spent ??= [];
        address ??= "";
        (model, correctionModel) = (model.Replace("\n", "\\n"), correctionModel.Replace("\n", "\\n")); // As with program below.
        if (service != Service.Id) (service, model, correctionModel, serviceChosen) = (Service.Id, Service.DefaultModel, "", false); // One we no longer have. The player chooses again.
        keys.RemoveAll(each => Service.Get(each.Key).Id != each.Key);
        backupAis = (backupAis ?? []).Where(each => each != null && Service.Get(each.service).Id == each.service).ToList();
        program = program.Replace("\n", "\\n"); // The game turns the \n in a path like C:\npm into a line break.
        planDays = Mathf.Clamp(planDays, 0.5f, 3);
        model = Model;
        if (!Efforts.Any(each => each.id == effort)) effort = "low";
        if (!Efforts.Any(each => each.id == correctionEffort)) correctionEffort = "";

        static void Number(ref int value, string name, int normal, int least, int most)
        {
            Scribe_Values.Look(ref value, name, normal);
            if (Scribe.mode == LoadSaveMode.LoadingVars) value = Mathf.Clamp(value, least, most);
        }
    }
}

public class UnwrittenMod : Mod
{
    public static UnwrittenMod Instance { get; private set; }
    internal enum Page { AI, Story, Advanced }

    internal Page page;
    internal float height;
    private Vector2 scroll;
    private const string LimitBox = "UnwrittenLimit";
    private string limitText, focused;
    private Task<List<string>> installed;
    private Action<List<string>> showInstalled;
    private string looking;
    private (string address, string key) lookingAt;
    internal string typing;
    private static readonly Dictionary<(Service service, string typed), (string path, float until)> found = [];
    internal Task<Phrase> test;
    private (Service, string, string, string, string) tested;
    internal Task<List<PlanLimit>> plan;
    private (Service, string) planOf;
    internal static Action<Listing_Standard> AddOnPage = _ => { };
    internal static Action SaveAddOn = () => { };
    internal static Func<string[]> OtherModels = () => [];
    internal static (string address, string program)[] LookAt = Service.Places;
    private Task<List<Found>> looked;
    internal List<Found> here;
    internal string HereNames => string.Join(", ", here.Select(each => each.Program));
    private float lookAgain;
    private bool lookedOnce;
    internal Task<(string key, Phrase problem)> signIn;
    private CancellationTokenSource stopSignIn;

    public UnwrittenMod(ModContentPack content) : base(content)
    {
        Instance = this;
        Phrase.EnglishOf = key => LanguageDatabase.defaultLanguage.TryGetTextFromKey(key, out var text) ? text : key;
        // Not Translate: in development mode it garbles what is missing in a language.
        Phrase.ShownOf = key => key.TryTranslate(out var text) ? text : Phrase.EnglishOf(key);
        // Only Korean needs it, for the endings after a name. In French and English it garbles correct text.
        Phrase.Finish = text => Find.ActiveLanguageWorker is LanguageWorker_Korean korean ? korean.PostProcessed(text) : text;
        Settings.Current = GetSettings<Settings>();
        Rolls.PatchAll("Sy101.Unwritten", GetType().Assembly);
    }

    public override string SettingsCategory() => "Unwritten";

    public override void WriteSettings()
    {
        if (focused == LimitBox) TakeLimit(Settings.Current, limitText);
        focused = null;
        Settings.Current.Write();
        SaveAddOn();
        (plan, installed, here, looked) = (null, null, null, null);
        StopSignIn();
        if (!Find.WindowStack.IsOpen<Dialog_Welcome>()) test = null;
        typing = null;
        GameMaster.Current?.TryAgain();
    }

    public override void DoSettingsWindowContents(Rect inRect)
    {
        var asking = installed == null ? null : Settings.Current.BackupAis.Prepend(Settings.Current).FirstOrDefault(each => lookingAt == (each.Address, each.Key));
        if (asking == null) installed = null;
        if (installed is { IsCompleted: true })
        {
            var names = installed.Result.Where(name => asking.Own(name) != null).ToList();
            installed = null;
            if (names.Count == 0) Refuse("Unwritten.NoModelsFound");
            showInstalled(names);
        }
        if (signIn is { IsCompleted: true, Result.key: { } key })
        {
            Settings.Current.keys["openrouter"] = key;
            Settings.Current.Write();
            signIn = null;
        }
        inRect.yMin += TabDrawer.TabHeight;
        Widgets.DrawMenuSection(inRect);
        TabDrawer.DrawTabs(inRect, [.. Enum.GetValues<Page>().Select(each => new TabRecord(Say("Unwritten.Page." + each), () => { page = each; scroll = Vector2.zero; }, () => page == each))]);
        inRect = inRect.ContractedBy(12);
        var view = new Rect(0, 0, inRect.width - 20, height);
        Widgets.BeginScrollView(inRect, ref scroll, view);
        var list = new Listing_Standard { ColumnWidth = view.width, maxOneColumn = true }; // Or it starts a second column, out of sight, when the content grows.
        if (page != Page.Advanced) list.verticalSpacing = 6;
        list.Begin(view);
        switch (page)
        {
            case Page.AI: AiPage(list, Settings.Current); break;
            case Page.Story: StoryPage(list, Settings.Current); break;
            case Page.Advanced: AdvancedPage(list, Settings.Current); break;
        }
        height = list.CurHeight;
        list.End();
        Widgets.EndScrollView();
    }

    // The settings are drawn many times a second, and ProgramPath reads the disk.
    internal static string ShownPath(Settings settings)
    {
        float now = Time.realtimeSinceStartup;
        var asked = (settings.Service, settings.program);
        if (!found.TryGetValue(asked, out var known) || now >= known.until) found[asked] = known = (settings.ProgramPath, now + 1);
        return known.path;
    }

    internal void LookAround(Settings settings)
    {
        if (!settings.Untouched && !settings.NeedsLocal && (!settings.Service.Local || here != null)) return;
        if (looked == null)
        {
            if (Time.realtimeSinceStartup < lookAgain) return;
            looked = Task.Run(() => Service.OnThisComputer(LookAt));
        }
        if (!looked.IsCompleted) return;
        if (looked.IsCompletedSuccessfully)
        {
            here = looked.Result;
            // Only these two: behind the other ports can be anything, also a program that passes the report on to an online service.
            if (here.Find(each => each.Address is Service.LocalAddress or Service.LmStudioAddress) is { } usual) settings.Take(usual);
        }
        (looked, lookAgain, lookedOnce) = (null, Time.realtimeSinceStartup + 5, true);
    }

    internal bool Looking => looked != null && !lookedOnce && Settings.Current.Untouched;

    internal bool Works => test is { IsCompletedSuccessfully: true, Result: null } && tested == Tested(Settings.Current);
    internal bool Failed => test is { IsCompletedSuccessfully: true, Result: not null } && tested == Tested(Settings.Current);
    internal static string Worked(Service service) => service.Program != null ? Say("Unwritten.SignedIn", service.Name, service.Uses) : Say("Unwritten.ItWorks", service.Name);

    private void AiPage(Listing_Standard list, Settings settings)
    {
        LookAround(settings);
        list.CheckboxLabeled(Say("Unwritten.AiOn"), ref settings.aiOn, Say("Unwritten.AiOn.Tip"));
        list.GapLine();

        if (settings.Untouched) { FirstChoice(list, settings); return; }
        Choose(list, Say("Unwritten.AiService"), settings.Service.Label.Shown, Service.All, each => each.Label.Shown, each => PickService(settings, each), Say("Unwritten.AiService.Tip"));
        var service = settings.Service;
        if (service.OnPlan) Warn(list, Say("Unwritten.NextSentence", Sending(settings.AskFirst), service.Risk));

        if (service.Local)
        {
            AddressField(list, settings);
            FoundHere(list, settings);
            if (list.ButtonTextLabeledPct(Say("Unwritten.Model"), installed != null ? Say("Unwritten.Looking") : settings.Model == "" ? Say("Unwritten.Choose") : ModelLabel(settings.Model), 0.6f, TextAnchor.MiddleLeft, null, Say("Unwritten.LocalModel.Tip"))) ModelMenu(settings, "Model", name => (settings.model, settings.takenModel) = (name, null));
            if (settings.Model == "" && here is not { Count: > 0 })
            {
                Todo(list, Say("Unwritten.NoLocalModel"), null, (Say("Unwritten.Get", "Ollama"), () => Application.OpenURL(service.Page)), (Say("Unwritten.Get", "LM Studio"), () => Application.OpenURL(Service.LmStudioPage)));
                Hint(list, Say("Unwritten.InstallLocal"));
            }
            else if (settings.Missing is { } missing) Warn(list, missing.Shown);
            if (settings.NeedsAdvice)
            {
                Buttons(list, Say("Unwritten.LocalAdvice"), null, (Say("Unwritten.OpenGuide"), () => Application.OpenURL(Service.LocalGuide)));
                Hint(list, Say("Unwritten.SmallCard"));
            }
            if (settings.Address != Service.LocalAddress) Hint(list, Say((Chosen(settings)?.Program ?? (settings.Address == Service.KoboldAddress ? "KoboldCpp" : "")) == "KoboldCpp" ? "Unwritten.KoboldLimits" : "Unwritten.ContextLength"));
        }
        else if (service.Program == null) ApiKey(list, settings);
        Connection(list, settings);
        list.GapLine();

        if (!service.Local)
        {
            Choose(list, Say("Unwritten.Model"), ModelLabel(settings.Model), service.Models.Select(each => each.id), ModelLabel, value => settings.model = value,
                service.Id == "claude" ? Say("Unwritten.ClaudeModels.Tip")
                : Say("Unwritten.Models.Tip"));
            if (settings.Model == Service.FreeModels) Hint(list, Say("Unwritten.FreeModels.Hint"), Say("Unwritten.FreeChoice"));
            if (service.Program != null) PlanUsage(list, settings);
            list.GapLine();
        }

        var limit = Row(list, Say("Unwritten.RequestLimit"), Say("Unwritten.RequestLimit.Tip"));
        var (number, period) = Halves(limit);
        TakeLimit(settings, Widgets.DelayedTextField(number, settings.callLimit.ToString(), ref limitText, focused, LimitBox));
        focused = GUI.GetNameOfFocusedControl();
        if (Widgets.ButtonText(period, PeriodLabel(settings.callPeriod)))
            Menu(Enum.GetValues<Period>().Select(each => new FloatMenuOption(PeriodLabel(each), () => settings.callPeriod = each)));
        Hint(list, settings.Usage.Shown, settings.UsageDetails);
    }

    private void AddressField(Listing_Standard list, Settings settings) =>
        settings.address = Field(list, Say("Unwritten.Address"), settings.address, string.Join("\n", Service.Places.Select(each => $"{each.program}: {each.address}"))).Trim();

    private void FirstChoice(Listing_Standard list, Settings settings)
    {
        const float Between = 16, Padding = 14, TitleHeight = 36, ButtonHeight = 42;
        list.Label(Say("Unwritten.TwoFreeWays"));
        list.Gap(4);
        string free = Say("Unwritten.FreeChoice"), own = Say("Unwritten.OwnComputerChoice");
        float width = (list.ColumnWidth - Between) / 2, textWidth = width - 2 * Padding, textHeight = Mathf.Max(Verse.Text.CalcHeight(free, textWidth), Verse.Text.CalcHeight(own, textWidth));
        var row = list.GetRect(TitleHeight + textHeight + ButtonHeight + 3 * Padding);
        if (Card(row.LeftPartPixels(width), Say("Unwritten.FreeChoice.Title"), free, Say("Unwritten.SignInBrowser")))
        {
            PickService(settings, Service.Get("openrouter"));
            (settings.model, settings.correctionModel) = (Service.FreeModels, "");
            if (settings.Key == "") StartSignIn();
        }
        if (Card(row.RightPartPixels(width), Say("Unwritten.OwnComputerChoice.Title"), own, Say("Unwritten.SetUp"))) PickService(settings, Service.Get("local"));
        list.Gap(18);
        FoundHere(list, settings);
        Choose(list, Say("Unwritten.HavePlanOrKey"), Say("Unwritten.OtherWays"), Service.All.Where(each => !each.Local), each => each.Label.Shown, each => PickService(settings, each), Say("Unwritten.AiService.Tip"));

        bool Card(Rect card, string title, string text, string button)
        {
            Widgets.DrawMenuSection(card);
            card = card.ContractedBy(Padding);
            Title(card.TopPartPixels(TitleHeight), title);
            Widgets.Label(new Rect(card.x, card.y + TitleHeight, card.width, textHeight), text);
            return Widgets.ButtonText(card.BottomPartPixels(ButtonHeight), button);
        }
    }

    private void StartSignIn()
    {
        StopSignIn();
        stopSignIn = new();
        signIn = SignIn.Start(SignIn.Site, Application.OpenURL, Say("Unwritten.SignInDone"), Say("Unwritten.SignInNotDone", Say("CancelButton")), TimeSpan.FromMinutes(5), stopSignIn.Token);
    }

    private void StopSignIn()
    {
        stopSignIn?.Cancel();
        (signIn, stopSignIn) = (null, null);
    }

    private Found Chosen(Settings settings) => settings.Service.Local ? here?.Find(each => each.Address == settings.Address) : null;

    private void FoundHere(Listing_Standard list, Settings settings)
    {
        if (here is not { Count: > 0 }) return;
        var now = Chosen(settings);
        Choose(list, Say("Unwritten.FoundHere", HereNames), now?.Program ?? Say("Unwritten.Choose"), here, each => $"{each.Program} ({each.Address})", each => { if (each != now) settings.Use(each); }, Say("Unwritten.FoundHere.Tip"));
    }

    private static void TakeLimit(Settings settings, string typed)
    {
        if (int.TryParse(typed, out int limit)) settings.callLimit = Mathf.Clamp(limit, 1, Settings.MaxCallLimit);
    }

    private static string Sending(bool asks) => Say(asks ? "Unwritten.SendsOnClick" : "Unwritten.SendsByItself");

    private static void WarnFirst(Settings settings, Service picked, Action pick)
    {
        if (picked.OnPlan && (settings.Untouched || picked != settings.Service))
            Find.WindowStack.Add(new Dialog_MessageBox($"{Sending(settings.askFirst ?? true)}\n\n{picked.Risk.Shown}\n\n{Say("Unwritten.SafestChoices")}", Say("Unwritten.UseMyPlan"), pick, Say("GoBack"), null, picked.Label.Shown));
        else pick();
    }

    internal void PickService(Settings settings, Service picked)
    {
        WarnFirst(settings, picked, Pick);

        void Pick()
        {
            (settings.serviceChosen, looked, lookAgain) = (true, null, 0);
            if (picked == settings.Service) return;
            (settings.service, settings.model, settings.correctionModel, settings.program) = (picked.Id, picked.DefaultModel, "", "");
            installed = null;
            StopSignIn();
        }
    }

    private void PlanUsage(Listing_Standard list, Settings settings)
    {
        var (service, program) = (settings.Service, ShownPath(settings));
        if (program == null) return;
        if (service.Id == "antigravity") { Hint(list, Say("Unwritten.AgyUsage")); return; }
        if (!service.OnPlan) return;
        if (plan == null || planOf != (service, program)) (planOf, plan) = ((service, program), Task.Run(() => Programs.PlanLimits(service, program)));
        if (!plan.IsCompleted)
        {
            foreach (var name in (Phrase[])[Programs.FiveHours, Programs.Weekly]) Bar(Row(list, name.Shown, null), 0, Say("Unwritten.Looking"));
            return;
        }
        if (plan.Result == null) { if (!Failed) Hint(list, Say("Unwritten.PlanUseUnknown", service.Name, service.Uses)); return; }
        string[] used = [settings.Model, settings.Correcting.model, .. settings.BackupAis.Where(each => each.Service == service).Select(each => each.Model), .. OtherModels()];
        foreach (var limit in plan.Result.Where(each => each.Model == null || used.Any(model => model.Contains(each.Model, StringComparison.OrdinalIgnoreCase))))
            Bar(Row(list, limit.Name.Shown, Say("Unwritten.PlanUse.Tip", service.Uses)), limit.Percent / 100f,
                limit.Resets is { } resets ? Say("Unwritten.PlanUseResets", $"{limit.Percent}", $"{resets.ToLocalTime():yyyy-MM-dd HH:mm}") : Say("Unwritten.PlanUse", $"{limit.Percent}"));
    }

    private static void Bar(Rect rect, float part, string text)
    {
        Widgets.DrawBoxSolid(rect, new Color(0.1f, 0.1f, 0.1f));
        Widgets.DrawBoxSolid(rect.LeftPart(Mathf.Clamp01(part)), new Color(0.2f, 0.4f, 0.5f));
        Verse.Text.Anchor = TextAnchor.MiddleCenter;
        Widgets.Label(rect, text);
        Verse.Text.Anchor = TextAnchor.UpperLeft;
    }

    private void Connection(Listing_Standard list, Settings settings)
    {
        if (this.test != null && !Settings.Current.BackupAis.Prepend(Settings.Current).Any(each => tested == Tested(each))) this.test = null;
        var test = tested == Tested(settings) ? this.test : null;
        var service = settings.Service;
        string program = ShownPath(settings);
        if (settings.MissingWith(program) is { } missing)
        {
            if (service.Program == null) return;
            Todo(list, missing.Shown, null, (Say("Unwritten.OpenInstallPage"), () => Application.OpenURL(service.Page)));
            if (service.Program == Settings.Current.Service.Program) Hint(list, Say("Unwritten.InstallProgram"));
            return;
        }
        if (list.ButtonTextLabeledPct(Say("Unwritten.Connection"), Say(test is { IsCompleted: false } ? "Unwritten.Testing" : "Unwritten.TestConnection"), 0.6f, TextAnchor.MiddleLeft, null,
            service.Program != null ? Say("Unwritten.TestProgram.Tip", service.Name, service.Uses) : Say("Unwritten.TestWeb.Tip"))) TestConnection(settings);
        if (test is not { IsCompleted: true })
            Hint(list, service.Program != null ? Say("Unwritten.FoundNotTested", service.Name) : Say("Unwritten.NotTested"), program);
        else if (test.Result == null) Line(list, Worked(service), ColorLibrary.LightGreen, null);
        else if (service.Program == null || test.Result.English != Programs.NotSignedIn(service).English) Warn(list, test.Result.Shown);
        else
        {
            string command = Programs.SignInCommand(service, program);
            Todo(list, test.Result.Shown, command + (service.Id is "claude" or "codex" ? "\n\n" + Say("Unwritten.KeyNotUsed") : ""),
                (Say("Unwritten.CopyCommand"), () => Copy(command, "Unwritten.CommandCopied")));
            Hint(list, Say(OperatingSystem.IsWindows() ? "Unwritten.SignInWindows" : "Unwritten.SignInTerminal"));
            if (service.Id == "claude-key") Warn(list, Say("Unwritten.SwitchesToPaid", Service.Get("claude").Label));
        }
    }

    private static (Service, string, string, string, string) Tested(Settings settings) => (settings.Service, ShownPath(settings), settings.Address, settings.Key, settings.Model);

    internal void TestConnection(Settings settings)
    {
        if (test is { IsCompleted: false }) return;
        tested = Tested(settings);
        plan = null;
        var (service, program, address, key, model) = tested;
        var timeout = settings.Timeout;
        test = service.Program != null ? Task.Run(() => Programs.SignInProblem(service, program, default))
            : !Settings.Current.TryUseCall() ? Task.FromResult(GameMaster.LimitText)
            : Task.Run(async () =>
            {
                var reply = await WebAi.Ask(service, address, key, model, "low", "This only tests the connection.", """{"type":"object","properties":{"ok":{"type":"boolean"}}}""", ["Answer with {\"ok\":true}"], timeout, default);
                settings.Arrived(service, reply.Used);
                return reply.Error;
            });
    }

    private static void StoryPage(Listing_Standard list, Settings settings)
    {
        settings.planDays = Mathf.Round(list.SliderLabeled(Say("Unwritten.PlanDays", $"{settings.planDays:0.#}"), settings.planDays, 0.5f, 3, 0.6f, Say("Unwritten.PlanDays.Tip")) * 2) / 2;
        list.GapLine();

        list.Label(Say("Unwritten.AlsoDecides"));
        Hint(list, Say("Unwritten.AlsoDecides.Hint"));
        const int Columns = 3;
        Rect row = default;
        for (int i = 0; i < Rolls.Kinds.Length; i++)
        {
            if (i % Columns == 0) row = list.GetRect(28);
            string kind = Rolls.Kinds[i];
            bool on = !settings.leftToGame.Contains(kind), before = on;
            float width = row.width / Columns;
            Widgets.CheckboxLabeled(new Rect(row.x + i % Columns * width, row.y, width - 24, row.height), Say("Unwritten.Kind." + kind), ref on);
            if (on == before) continue;
            if (on) settings.leftToGame.Remove(kind);
            else settings.leftToGame.Add(kind);
        }
        list.GapLine();

        if (ModsConfig.IdeologyActive) list.CheckboxLabeled(Say("Unwritten.EveryonePrays"), ref settings.everyonePrays, Say("Unwritten.EveryonePrays.Tip"));
        list.CheckboxLabeled(Say("Unwritten.TalkDirectly"), ref settings.talk, Say("Unwritten.TalkDirectly.Tip"));
        list.CheckboxLabeled(Say("Unwritten.Remarks"), ref settings.remarks, Say("Unwritten.Remarks.Tip"));
        list.CheckboxLabeled(Say("Unwritten.RemindOfQuests"), ref settings.remindOfQuests, Say("Unwritten.RemindOfQuests.Tip"));
        if (Gossip.Listeners != "") list.CheckboxLabeled(Say("Unwritten.Gossip", Gossip.Listeners), ref settings.gossip, Say("Unwritten.Gossip.Tip", Gossip.Listeners));
        list.CheckboxLabeled(Say("Unwritten.CheckChapters"), ref settings.checkChapters, Say("Unwritten.CheckChapters.Tip"));
        list.CheckboxLabeled(Say("Unwritten.CheckLetters"), ref settings.checkLetters, Say("Unwritten.CheckLetters.Tip"));
    }

    private void AdvancedPage(Listing_Standard list, Settings settings)
    {
        var service = settings.Service;
        if (!settings.Untouched)
        {
            list.Label(Say("Unwritten.WhichModel"));
            Hint(list, Say("Unwritten.WhichModel.Hint", $"{settings.Timeout.TotalSeconds:0}"),
                Say("Unwritten.WhichModel.Tip"));
            Job(list, settings, Say("Unwritten.PlanJob"), settings.model, settings.Planning.model, value => settings.model = value,
                settings.effort, value => (settings.effort, settings.timeoutSeconds) = (value, Settings.Seconds(value)), null,
                Say("Unwritten.PlanJob.Tip"));
            Job(list, settings, Say("Unwritten.CorrectJob"), settings.correctionModel, settings.Correcting.model, value => settings.correctionModel = value,
                settings.correctionEffort, value => settings.correctionEffort = value, Say("Unwritten.SameAsPlanning"),
                Say("Unwritten.CorrectJob.Tip"));
            OtherAis(list, settings);
        }
        AddOnPage(list);
        list.GapLine();

        if (service.Program != null && !settings.Untouched) settings.program = Field(list, Say("Unwritten.ProgramLocation", service.Name), settings.program, Say("Unwritten.ProgramLocation.Tip"));
        if (service.Program != null && settings.MissingWith(ShownPath(settings)) is { } missing) Warn(list, missing.Shown);
        if (service.Local) ApiKey(list, settings);
        bool ask = settings.AskFirst;
        list.CheckboxLabeled(Say("Unwritten.AskFirst"), ref ask, Say("Unwritten.AskFirst.Tip"));
        if (ask != settings.AskFirst) settings.askFirst = ask;
        list.CheckboxLabeled(Say("Unwritten.UnusualEvents"), ref settings.unusualEvents, Say("Unwritten.UnusualEvents.Tip"));
        list.GapLine();

        list.Label(Say("Unwritten.MostTold"), -1, new TipSignal(Say(service.Local ? "Unwritten.MostToldLocal.Tip" : "Unwritten.MostTold.Tip")));
        Slide(list, "Unwritten.People", ref settings.peopleListed, 5, 100, tooltip: Say("Unwritten.People.Tip"));
        Slide(list, "Unwritten.Factions", ref settings.factionsListed, 5, 60);
        Slide(list, "Unwritten.Settlements", ref settings.settlementsListed, 3, 40, tooltip: Say("Unwritten.Settlements.Tip"));
        Slide(list, "Unwritten.ActiveQuests", ref settings.activeQuestsListed, 3, 40);
        Slide(list, "Unwritten.RecentDays", ref settings.recentDays, 3, 20, tooltip: Say("Unwritten.RecentDays.Tip"));
        Slide(list, "Unwritten.Events", ref settings.eventsListed, 50, 400, 10, Say("Unwritten.Events.Tip"));
        Slide(list, "Unwritten.NewQuests", ref settings.questsListed, 10, 200, 10);
    }

    internal void Job(Listing_Standard list, Settings settings, string label, string model, string used, Action<string> setModel, string effort, Action<string> setEffort, string same, string tooltip)
    {
        var row = Row(list, label, tooltip);
        if (Typed(row, settings, label, model, setModel)) return;
        var (left, right) = Halves(row);
        string shown = installed != null && looking == label ? Say("Unwritten.Looking") : model == "" && same != null ? same : used == "" ? Say("Unwritten.Choose") : ModelLabel(used);
        if (Widgets.ButtonText(left, shown.Truncate(left.width - 20)))
            ModelMenu(settings, label, setModel, [.. Same(setModel), new(Say("Unwritten.TypeName"), () => typing = label)]);
        if (Widgets.ButtonText(right, effort == "" ? Say("Unwritten.Same") : EffortLabel(effort)))
            Menu([.. Same(setEffort), .. Settings.Efforts.Select(each => new FloatMenuOption(EffortLabel(each.id), () => setEffort(each.id)))]);

        FloatMenuOption[] Same(Action<string> set) => same == null ? [] : [new(same, () => set(""))];
    }

    private bool Typed(Rect row, Settings settings, string label, string model, Action<string> setModel)
    {
        if (typing != label) return false;
        setModel(Widgets.TextField(row.LeftPart(0.8f), model).Trim());
        if (!Widgets.ButtonText(row.RightPart(0.18f), Say("OK"))) return true;
        if (model == "" || settings.Own(model) != null) typing = null;
        else Refuse("Unwritten.NoModelName");
        return true;
    }

    private void OtherAis(Listing_Standard list, Settings settings)
    {
        list.GapLine();
        var ais = settings.backupAis;
        if (Widgets.ButtonText(Row(list, Say("Unwritten.OtherAis"), Say("Unwritten.OtherAis.Tip")), "+  " + Say("Unwritten.AddAi")))
            Menu(Service.All.Select(each => new FloatMenuOption(each.Label.Shown, () => AddBackupAi(settings, each))));
        if (ais.Count > 0) Hint(list, Say("Unwritten.OtherAis.Hint", settings.Service.Name));
        List<Service> shown = [settings.Service];
        for (int i = 0; i < ais.Count; i++)
        {
            var (ai, its) = (ais[i], settings.Using(ais[i]));
            var service = its.Service;
            string label = $"{i + 1}. {service.Label.Shown}";
            var row = Row(list, label, service.Risk?.Shown);
            void SetModel(string model) => ai.model = model;
            if (!Typed(row, its, label, ai.model, SetModel))
            {
                var pick = row.LeftPartPixels(row.width - 60);
                string name = installed != null && looking == label ? Say("Unwritten.Looking") : its.Model == "" ? Say("Unwritten.Choose") : service.NameOf(its.Model).Shown;
                if (Widgets.ButtonText(pick, name.Truncate(pick.width - 20))) ModelMenu(its, label, SetModel, new FloatMenuOption(Say("Unwritten.TypeName"), () => typing = label));
                if (i > 0 && Widgets.ButtonImage(new Rect(row.xMax - 54, row.y + 3, 24, 24), TexButton.ReorderUp, true, Say("Unwritten.AskEarlier"))) { (ais[i - 1], ais[i], typing) = (ai, ais[i - 1], null); return; }
                if (Widgets.ButtonImage(new Rect(row.xMax - 24, row.y + 3, 24, 24), TexButton.Delete, true, Say("Unwritten.Remove"))) { ais.RemoveAt(i); typing = null; return; }
            }
            if (service.Local && its.Missing is { } missing) Warn(list, missing.Shown);
            if (shown.Contains(service)) continue;
            shown.Add(service);
            if (service.Local) AddressField(list, settings);
            if (service.Program == null) ApiKey(list, its);
            Connection(list, its);
            if (its.UsageDetails is { } details) Hint(list, its.Usage.Shown, details);
        }
    }

    internal static void AddBackupAi(Settings settings, Service picked) => WarnFirst(settings, picked, () =>
    {
        var used = settings.BackupAis.Prepend(settings).Select(each => each.Ai).ToList();
        string model = picked.Models.Select(each => each.id).Prepend(picked.DefaultModel).FirstOrDefault(each => !used.Contains((picked, each))) ?? picked.DefaultModel;
        settings.backupAis.Add(new BackupAi { service = picked.Id, model = model });
    });

    private void ModelMenu(Settings settings, string label, Action<string> pick, params FloatMenuOption[] more)
    {
        if (!settings.Service.Local) Show(settings.Service.Models.Select(each => each.id));
        else if (installed == null) (installed, looking, lookingAt, showInstalled) = (WebAi.Models(settings.Address, settings.Key), label, (settings.Address, settings.Key), Show);

        void Show(IEnumerable<string> names)
        {
            List<FloatMenuOption> options = [.. names.Select(name => new FloatMenuOption(settings.Service.NameOf(name).Shown, () => pick(name))), .. more];
            if (options.Count > 0) Menu(options);
        }
    }

    private static string KeyTooltip => Say("Unwritten.ApiKey.Tip");

    // Pasted, not typed, so the key is never on screen, for example in a stream.
    private void ApiKey(Listing_Standard list, Settings settings)
    {
        string key = settings.Key;
        if (key == "" && settings.Service.Id == "openrouter")
        {
            if (signIn is { IsCompleted: false }) Todo(list, Say("Unwritten.WaitingForBrowser"), null, (Say("CancelButton"), StopSignIn));
            else Todo(list, Say("Unwritten.NotConnected"), KeyTooltip, (Say("Unwritten.SignInBrowser"), StartSignIn));
            if (signIn is { IsCompleted: true, Result.problem: { } problem }) Warn(list, problem.Shown);
            Hint(list, Say("Unwritten.SpendingLimit", $"${SignIn.DollarLimit}"));
            Buttons(list, Say("Unwritten.OrPasteKey"), Say("Unwritten.CreateKey"), (Say("Unwritten.GetKey"), () => Application.OpenURL(settings.Service.Page)), (Say("Paste"), Paste));
            return;
        }
        if (key == "" && !settings.Service.Local)
        {
            Todo(list, settings.Missing.Shown, KeyTooltip, (Say("Unwritten.GetKey"), () => Application.OpenURL(settings.Service.Page)), (Say("Paste"), Paste));
            Hint(list, Say("Unwritten.CreateKey"));
            return;
        }
        string label = key == "" ? Say("Unwritten.KeyNotNeeded") : key.Length > 12 ? Say("Unwritten.KeySavedEnds", key[^4..]) : Say("Unwritten.KeySaved");
        if (!list.ButtonTextLabeledPct(label, Say(key == "" ? "Unwritten.PasteFromClipboard" : "Unwritten.Change"), 0.6f, TextAnchor.MiddleLeft, null, KeyTooltip)) return;
        if (key == "") { Paste(); return; }
        Menu(new(Say("Unwritten.PasteFromClipboard"), Paste), new(Say("Unwritten.Remove"), () => settings.Key = ""));

        void Paste()
        {
            string pasted = (GUIUtility.systemCopyBuffer ?? "").Trim();
            if (!WebAi.CanBeKey(pasted)) { Refuse("Unwritten.NoKeyOnClipboard"); return; }
            settings.Key = pasted;
            StopSignIn();
        }
    }

    internal static void Hint(Listing_Standard list, string text, string tooltip = null) => Line(list, text, ColoredText.SubtleGrayColor, tooltip);

    internal static void Warn(Listing_Standard list, string text) => Line(list, text, ColorLibrary.Yellow, null);

    private static void Todo(Listing_Standard list, string text, string tooltip, params (string label, Action click)[] buttons)
    {
        GUI.color = ColorLibrary.Yellow;
        Buttons(list, text, tooltip, buttons);
    }

    private static void Buttons(Listing_Standard list, string text, string tooltip, params (string label, Action click)[] buttons)
    {
        var row = Row(list, text, tooltip);
        GUI.color = Color.white;
        var (left, right) = Halves(row);
        Rect[] places = buttons.Length == 1 ? [row] : [left, right];
        for (int i = 0; i < buttons.Length; i++) if (Widgets.ButtonText(places[i], buttons[i].label)) buttons[i].click();
    }

    private static void Line(Listing_Standard list, string text, Color color, string tooltip)
    {
        GUI.color = color;
        list.Label(text, -1, tooltip == null ? (TipSignal?)null : tooltip); // Not as a TaggedString: the game would colour the times in it.
        GUI.color = Color.white;
        list.Gap(4);
    }

    private static Rect Row(Listing_Standard list, string label, string tooltip)
    {
        var row = list.GetRect(Mathf.Max(30, Verse.Text.CalcHeight(label, list.ColumnWidth * 0.6f)));
        list.Gap(list.verticalSpacing);
        if (tooltip != null) TooltipHandler.TipRegion(row, tooltip);
        Verse.Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(row.LeftPart(0.6f), label);
        Verse.Text.Anchor = TextAnchor.UpperLeft;
        return row.RightPart(0.4f).TopPartPixels(30);
    }

    private static (Rect left, Rect right) Halves(Rect row)
    {
        float width = (row.width - 6) / 2;
        return (row.LeftPartPixels(width), row.RightPartPixels(width));
    }

    private static string Field(Listing_Standard list, string label, string now, string tooltip) => Widgets.TextField(Row(list, label, tooltip), now);

    private static string PeriodLabel(Period period) => Say("Unwritten.Per." + period);

    private static string ModelLabel(string id) => Settings.Current.Service.NameOf(id).Shown;

    private static string EffortLabel(string id) => Say("Unwritten.Effort." + id);

    private static void Slide(Listing_Standard list, string key, ref int value, int min, int max, int step = 1, string tooltip = null) =>
        value = Mathf.RoundToInt(list.SliderLabeled(Say(key, $"{value}"), value, min, max, 0.6f, tooltip) / step) * step;

    internal static void Choose<T>(Listing_Standard list, string label, string now, IEnumerable<T> options, Func<T, string> name, Action<T> pick, string tooltip, float labelPart = 0.6f)
    {
        if (list.ButtonTextLabeledPct(label, now, labelPart, TextAnchor.MiddleLeft, null, tooltip))
            Menu(options.Select(option => new FloatMenuOption(name(option), () => pick(option))));
    }

    internal static void Menu(params IEnumerable<FloatMenuOption> options) => Find.WindowStack.Add(new FloatMenu([.. options]));

    internal static void Refuse(string why) => Messages.Message(Say(why), MessageTypeDefOf.RejectInput, historical: false);

    internal static void Title(Rect rect, string text)
    {
        Verse.Text.Font = GameFont.Medium;
        Widgets.Label(rect, text);
        Verse.Text.Font = GameFont.Small;
    }

    internal static void Gray(Rect rect, string text)
    {
        GUI.color = ColoredText.SubtleGrayColor;
        Widgets.Label(rect, text);
        GUI.color = Color.white;
    }

    internal static void Copy(string text, string done)
    {
        GUIUtility.systemCopyBuffer = text;
        Messages.Message(Say(done), MessageTypeDefOf.NeutralEvent, historical: false);
    }
}
