#if DEBUG
using HarmonyLib;
using UnityEngine;

namespace Unwritten;

public partial class SelfTest
{
    private static readonly bool OnlyLanguages = Environment.GetEnvironmentVariable("UNWRITTEN_LANGUAGES") == "True";
    private static readonly HashSet<string> said = [], cut = [];

    private static void Fits(Rect rect, string label)
    {
        if (Event.current.type != EventType.Repaint || label.NullOrEmpty()) return;
        bool shortened = label.EndsWith("...") && !said.Contains(label) && said.Any(whole => whole.Length >= label.Length && whole.StartsWith(label[..^3]));
        if (!shortened && !said.Contains(label)) return;
        bool line = !Verse.Text.WordWrap;
        if (shortened || (line ? Verse.Text.CalcSize(label).x > rect.width : Verse.Text.CalcHeight(label, rect.width) > rect.height + 2)) cut.Add(label);
    }

    private static IEnumerable See(string folder, string what) => OnlyLanguages ? Shot($"{folder}-{what}") : Frames(4);

    private static void FillStory()
    {
        int now = NowTick;
        string rose = Colony.Tag(Map.mapPawns.FreeColonists.First()), osei = Colony.Tag(Map.mapPawns.FreeColonists.Last());
        Phrase rage = new("Unwritten.About.Break", rose, Colony.NameOf(MentalBreakDefOf.Berserk, MentalStateDefOf.Berserk), new Phrase("Unwritten.Intensity.Extreme")), fight = new("Unwritten.About.Fight", rose, osei);
        Fill(Master.Decisions, new("Unwritten.Allowed", fight), new("Unwritten.Changed", Colony.NameOf(MentalStateDefOf.Berserk), rage), new("Unwritten.Dropped", IncidentDefOf.TraderCaravanArrival.LabelCap.ToString()),
            new("Unwritten.NoNewPlan", new Phrase("Unwritten.TimedOut", "Claude Code", "120")));
        Fill(Master.History, new("Unwritten.Married", rose, osei), new("Unwritten.HadChild", rose), new("Unwritten.Kidnapped", osei));
        PlanList.Clear();
        PlanList.Add(new Planned { id = -1, title = IncidentDefOf.TraderCaravanArrival.LabelCap.ToString(), tick = now + 7 * GenDate.TicksPerHour, giveUpTick = int.MaxValue });
        PlanList.Add(new Planned { id = -2, title = IncidentDefOf.RaidEnemy.LabelCap.ToString(), tick = now + 3 * GenDate.TicksPerDay, giveUpTick = int.MaxValue });
        var held = (List<HeldRoll>)Master.Held;
        held.Clear();
        held.Add(new HeldRoll { id = -1, kind = "mental_break", what = rage, since = now });
        Feel(-60, "You swore me an oath at the harvest feast and broke it before the first snow.");
        Master.Sky.Clear();
        Master.Sky.Add(new SkyPlan { weather = "Rain", ticks = 9 * GenDate.TicksPerHour });

        void Fill(IReadOnlyList<LogLine> lines, params Phrase[] phrases)
        {
            ((List<LogLine>)lines).Clear();
            ((List<LogLine>)lines).AddRange(phrases.Select((phrase, i) => new LogLine { tick = now - (phrases.Length - i) * GenDate.TicksPerDay, text = phrase.English, phrase = phrase }));
        }
    }

    // The names of the game's own things stay English here, because they can't be changed while it runs.
    private static IEnumerable EveryLanguage()
    {
        var harmony = new Harmony("Sy101.Unwritten.Languages");
        harmony.Patch(AccessTools.Method(typeof(Widgets), nameof(Widgets.Label), [typeof(Rect), typeof(string)]), new(Fits));
        var (finish, active, before) = (Phrase.Finish, LanguageDatabase.activeLanguage, (Set.service, Set.model, Set.program, Set.serviceChosen, Set.talk, Set.effort));
        Phrase.Finish = text => { string shown = finish(text); said.Add(shown); return shown; };
        Set.talk = true;
        void MarkTested() => SetField("tested", OurMod, AccessTools.Method(typeof(UnwrittenMod), "Tested").Invoke(null, [Set]));
        SetField("lookAgain", OurMod, float.MaxValue);
        foreach (string folder in Directory.GetDirectories(Path.Combine(OurMod.Content.RootDir, "Languages")).Select(Path.GetFileName))
        {
            var language = LanguageDatabase.AllLoadedLanguages.First(each => each.LegacyFolderName == folder || each.folderName == folder);
            language.LoadMetadata();
            language.LoadData();
            LanguageDatabase.activeLanguage = language;
            if (folder == "French") Check(finish("Relisez-le avant de le publier.") == "Relisez-le avant de le publier.", "the game's own corrector doesn't garble good French");
            if (folder == "Korean") Check(finish("무팔로(을)를") == "무팔로를", "but it picks the right Korean particle: " + finish("무팔로(을)를"));
            cut.Clear();
            var tall = new List<string>();

            var welcome = new Dialog_Welcome();
            Find.WindowStack.Add(welcome);
            foreach (bool works in new[] { false, true })
                foreach (var service in Service.All)
                {
                    (Set.service, Set.model, Set.serviceChosen) = (service.Id, service.DefaultModel, service.Id != "local");
                    OurMod.test = works ? Task.FromResult<Phrase>(null) : null;
                    MarkTested();
                    yield return Frames(3);
                    if (welcome.height > welcome.Room) tall.Add($"welcome {service.Id} {welcome.height:0} of {welcome.Room:0}");
                }
            UseAi("claude", "sonnet");
            OurMod.test = null;
            yield return See(folder, "welcome");
            welcome.Close(false);

            ShowSettings();
            foreach (var service in Service.All)
                foreach (string state in new[] { "", "nothing", "signed out", "works", "KoboldCpp" })
                {
                    if (!service.Local && (state == "KoboldCpp" || state == "nothing" && service.Program == null)) continue;
                    OurMod.here = service.Local && state != "nothing" ? [new Found(Service.KoboldAddress, "", "KoboldCpp"), new Found("http://localhost:1235/v1", "", "LM Studio Bionic")] : null;
                    Set.address = state == "KoboldCpp" ? Service.KoboldAddress : Service.LocalAddress;
                    (Set.service, Set.model, Set.program) = (service.Id, service.DefaultModel, state == "nothing" ? @"C:\nowhere\x.exe" : before.program);
                    if (state is "works" or "signed out")
                    {
                        OurMod.test = Task.FromResult(state == "works" ? null : service.Program != null ? Programs.NotSignedIn(service) : new Phrase("Unwritten.TimedOut", service.Name, "120"));
                        MarkTested();
                    }
                    yield return service.Local && state is "" or "nothing" ? See(folder, "local" + state) : Frames(3);
                    if (OurMod.height > 528) tall.Add($"AI settings {service.Id} {state} {OurMod.height:0}");
                }
            (Set.service, Set.model, OurMod.test, OurMod.signIn) = ("openrouter", Service.FreeModels, null, new TaskCompletionSource<(string, Phrase)>().Task);
            yield return See(folder, "sign-in");
            if (OurMod.height > 528) tall.Add($"signing in {OurMod.height:0}");
            OurMod.signIn = null;
            NewPlayer();
            yield return See(folder, "choices");
            if (OurMod.height > 528) tall.Add($"first choice {OurMod.height:0}");
            Set.address = Service.LocalAddress;
            OurMod.here = [new Found(Service.KoboldAddress, "", "KoboldCpp"), new Found("http://localhost:1235/v1", "", "LM Studio Bionic")];
            yield return See(folder, "settings-found");
            if (OurMod.height > 528) tall.Add($"AI settings with nothing chosen {OurMod.height:0}");
            var untouched = new Dialog_Welcome();
            Find.WindowStack.Add(untouched);
            yield return See(folder, "welcome-found");
            if (untouched.height > untouched.Room) tall.Add($"welcome with nothing chosen {untouched.height:0} of {untouched.Room:0}");
            untouched.Close(false);
            Set.serviceChosen = true;
            Set.program = before.program;
            foreach (var page in Enum.GetValues<UnwrittenMod.Page>())
            {
                OurMod.page = page;
                yield return See(folder, $"settings-{page}");
                if (OurMod.height > 528) tall.Add($"{page} settings {OurMod.height:0}");
            }
            foreach (var effort in Settings.Efforts)
            {
                Set.effort = effort.id;
                yield return Frames(2);
            }
            OurMod.page = UnwrittenMod.Page.AI;
            OurMod.PickService(Set, Service.Get("codex"));
            yield return See(folder, "risk");
            CloseWindow<Dialog_MessageBox>();
            CloseSettings();

            var report = ProblemReport.WhereToReport();
            Find.WindowStack.Add(report);
            yield return See(folder, "report");
            // What the game leaves for the text of such a window, next to its title, buttons and scroll bar.
            if (Verse.Text.CalcHeight(report.text, 588) is > 342 and var needed) tall.Add($"problem report {needed:0}");
            report.Close(false);

            FillStory();
            said.UnionWith(Master.Decisions.Select(line => MainTabWindow_Story.When(line.tick)));
            foreach (var page in Enum.GetValues<MainTabWindow_Story.Page>())
            {
                MainTabWindow_Story.page = page;
                ShowStory();
                MainTabWindow_Story.spoilers = true;
                yield return See(folder, $"story-{page}");
                CloseStory();
            }
            var usual = Find.Storyteller.def;
            (Find.Storyteller.def, Set.serviceChosen) = (StorytellerDefOf.Cassandra, false);
            ShowStory();
            yield return See(folder, "story-other");
            CloseStory();
            (Find.Storyteller.def, Set.serviceChosen) = (usual, true);
            Verse.Text.Font = GameFont.Medium;
            foreach (string state in new[] { "Off", "WaitingForYou", "Planning", "InCharge", "Away", "Waiting", "NotTelling" })
                if (Phrase.Say("Unwritten.State." + state) is var title && Verse.Text.CalcSize(title).x + (state is "Off" or "Away" or "NotTelling" ? 0 : MainTabWindow_Story.AnimalGap + MainTabWindow_Story.AnimalWidth) > MainTabWindow_Story.TitleWidth) cut.Add(title);
            Verse.Text.Font = GameFont.Small;

            int what = 0;
            foreach (var dialog in new Window[] { new Dialog_Personality(Master), new Dialog_ToKnow(Master), new Dialog_Plea(Map.mapPawns.FreeColonists.First()), new Dialog_Plea(null, new Letter_Listening { what = Phrase.Say("Unwritten.ListensNow", "Funeral", "good", Prayers.Name) }), new Page_SelectStorytellerInGame() })
            {
                Find.WindowStack.Add(dialog);
                yield return See(folder, $"{dialog.GetType().Name}{(dialog is Dialog_Plea && what++ % 2 == 1 ? "-ritual" : "")}");
                dialog.Close(false);
            }
            Check(cut.Count == 0 && tall.Count == 0, $"in {folder} everything fits: {string.Join(" | ", tall.Concat(cut))}");
        }
        (Phrase.Finish, LanguageDatabase.activeLanguage) = (finish, active);
        // Only with the game in another language, see -Language.
        var wrong = active.defInjections.SelectMany(package => package.loadErrors).Concat(active.loadErrors).Where(error => error.Contains("Unwritten")).ToList();
        Check(wrong.Count == 0, "the game knows what each translated name belongs to: " + string.Join(" | ", wrong));
        (Set.service, Set.model, Set.program, Set.serviceChosen, Set.talk, Set.effort) = before;
        MainTabWindow_Story.page = MainTabWindow_Story.Page.Decisions;
        harmony.UnpatchAll(harmony.Id);
    }
}
#endif
