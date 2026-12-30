#if DEBUG
using Verse.AI.Group;

namespace Unwritten;

// UNWRITTEN_PRAYERS=fake runs only this part, =live does so with the real Claude Code.
public partial class SelfTest
{
    private static readonly string OnlyPrayers = Environment.GetEnvironmentVariable("UNWRITTEN_PRAYERS") ?? "";

    private static void Tell(string teller)
    {
        Find.Storyteller.def = DefDatabase<StorytellerDef>.GetNamed(teller);
        Find.Storyteller.Notify_DefChanged();
    }

    internal static bool CloseWindow<T>() => Find.WindowStack.TryRemove(typeof(T), false);
    private static void DestroyPawns(Map map, Func<Pawn, bool> which) { foreach (var pawn in map.mapPawns.AllPawnsSpawned.Where(which).ToList()) pawn.Destroy(); }
    internal static void SaveText(string file, string text) => File.WriteAllText(Path.Combine(GenFilePaths.SaveDataFolderPath, file), text);
    private static bool HasAll(string text, params string[] wanted) => wanted.All(text.Contains);
    internal static string Commas<T>(IEnumerable<T> all) => string.Join(", ", all);
    private static string DefNames(IEnumerable<Def> defs) => Commas(defs.Select(def => def.defName));

    private static IEnumerable PrayersAlone()
    {
        bool live = OnlyPrayers == "live";
        if (live) (Set.model, Set.effort, Set.timeoutSeconds) = ("sonnet", "low", 180);
        else Set.program = FakeProgram;
        Set.callLimit = 60;
        yield return PlanRound();
        yield return PrayersTest(live);
        if (!live) yield return Attitudes();
    }

    private static IEnumerable PrayersTest(bool live = false)
    {
        var before = Find.Storyteller.def;
        var prayers = Master.Prayers;
        var talk = new List<string>();
        WakeAll();
        // Some religions let only men or only women have a role.
        var leading = ModsConfig.IdeologyActive ? Faction.OfPlayer.ideos.PrimaryIdeo.RolesListForReading.Where(role => role.def == PreceptDefOf.IdeoRole_Moralist || role.def == PreceptDefOf.IdeoRole_Leader).ToList() : [];
        var one = OurPeople.Where(pawn => !pawn.Downed && !pawn.InMentalState).OrderByDescending(pawn => leading.All(role => role.RequirementsMet(pawn))).First();
        if (ModsConfig.IdeologyActive && one.Ideo != Faction.OfPlayer.ideos.PrimaryIdeo) one.ideo.SetIdeo(Faction.OfPlayer.ideos.PrimaryIdeo);
        void Fake(string answer) { if (!live) Say(Answer("[]", ",\"answer\":" + answer)); }

        IEnumerable Answered(string name)
        {
            int asked = Asked;
            yield return PlanRound();
            Check(prayers.Waiting.Count == 0 && Master.Problem == null, $"{name}: it answers. {Master.Problem}");
            if (!live) Check(LastReport.Contains("=== SPOKEN TO YOU ==="), $"{name}: what was said is in the report");
            var last = prayers.All.Last();
            talk.Add($"## {name} ({Prayers.Name})\n{last.who} {last.tone} {last.with}\n> {last.words}\n\n{last.answer}\n\nPLANNED: {string.Join("; ", Master.Plans.Select(item => $"{item.title} ({item.why}): {Steps.Summary(Json.Array(item.steps))}"))}");
            if (LetterList.OfType<ChoiceLetter_Answer>().LastOrDefault() is not { } letter) { Check(name == "talk", $"{name}: the answer is a letter"); yield break; }
            if (letter.choices == "[]")
            {
                Master.Forget(one);
                Check(LetterList.Contains(letter), $"{name}: a plain answer stays when somebody dies");
            }
            letter.OpenLetter();
            yield return Shot($"prayer-{name}-answer");
            Check(CloseWindow<Dialog_Answer>(), $"{name}: the answer opens with the portrait");
            letter.Choices.Last(option => !option.disabled).action?.Invoke();
            if (LetterList.Contains(letter)) Find.LetterStack.RemoveLetter(letter);
        }
        void NextDay() { foreach (var plea in prayers.All) plea.tick -= GenDate.TicksPerDay; }

        foreach (var letter in LetterList.ToList()) Find.LetterStack.RemoveLetter(letter);

        Tell("Unwritten_Drusilla");
        Find.Selector.ClearSelection();
        Find.Selector.Select(one);
        Find.CameraDriver.JumpToCurrentMapLoc(one.Position);
        Find.CameraDriver.SetRootSize(14);
        bool Prays() => one.GetGizmos().OfType<Command_Action>().Any(button => button.defaultLabel == "Pray" && !button.Disabled);
        if (ModsConfig.IdeologyActive)
        {
            foreach (var role in one.Ideo.RolesListForReading.Where(role => role.IsAssigned(one)).ToList()) role.Unassign(one, false);
            Check(!Prays(), "somebody without a role can't pray");
            Set.everyonePrays = true;
            Check(Prays(), "unless the player lets everyone");
            Set.everyonePrays = false;
            foreach (var (def, name) in new[] { (PreceptDefOf.IdeoRole_Moralist, "a moral guide"), (PreceptDefOf.IdeoRole_Leader, "the leader") })
            {
                var role = one.Ideo.RolesListForReading.First(role => role.def == def);
                role.Assign(one, false);
                Check(Prays(), name + " can pray");
                if (def != PreceptDefOf.IdeoRole_Leader) role.Unassign(one, false);
            }
        }
        else Check(Prays(), "without Ideology, everyone can pray");
        yield return Shot("prayer-button");
        var window = new Dialog_Plea(one) { words = "Please, we are hungry and afraid. Send us food, and let no one come for us this week." };
        Find.WindowStack.Add(window);
        yield return Shot("prayer-prayer-window");
        window.Send();
        yield return Ticks(300);
        Check(one.CurJobDef?.defName == "Unwritten_Pray" && prayers.Waiting.Count == 0, "they kneel first: " + one.CurJobDef);
        Check(prayers.WhyNot()?.Contains("praying already") == true, "and meanwhile nobody else can start");
        yield return Ticks(GenDate.TicksPerHour);
        Check(prayers.Waiting.Count == 1 && prayers.WhyNot() != null, "then the prayer waits for the next plan, and nobody can add another");
        Fake("""{"text":"How sweetly you beg. I shall think of you tonight."}""");
        yield return Answered("prayer");
        Check(prayers.WhyNot()?.Contains("once a day") == true, "only one prayer a day");
        NextDay();

        Tell("Unwritten_Martha");
        WakeAll();
        PlaceNear(ThingDefOf.Silver, 400, one.Position, Map).SetForbidden(false, false);
        window = new Dialog_Plea(one) { tone = 1, words = "We have a little silver. What would medicine cost us?" };
        Find.WindowStack.Add(window);
        window.Send();
        yield return Ticks(GenDate.TicksPerHour + 300);
        Fake("""{"text":"Something for something, dear.","choices":[{"label":"Pay her","if_not":"","steps":[{"do":"take_items","name":"silver","amount":20},{"do":"items","name":"herbal medicine","amount":4}]},{"label":"Thank her and leave it","if_not":"","steps":[]}]}""");
        yield return Answered("deal");
        NextDay();

        if (ModsConfig.IdeologyActive)
        {
            Tell("Unwritten_Selma");
            WakeAll();
            var spot = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.RitualSpot), one.Position, Map, WipeMode.Vanish);
            spot.SetFaction(Faction.OfPlayer);
            Letter_Listening Ear() => LetterList.OfType<Letter_Listening>().FirstOrDefault();
            // The religion of a test game is random, so it gets a ritual that needs no roles.
            var ideo = Faction.OfPlayer.ideos.PrimaryIdeo;
            var ritual = (Precept_Ritual)PreceptMaker.MakePrecept(DefDatabase<PreceptDef>.GetNamed("Festival"));
            ideo.AddPrecept(ritual, true, Faction.OfPlayer.def, DefDatabase<RitualPatternDef>.GetNamed("CelebrationPartyDanceTech"));
            var roles = (RitualRoleAssignments)FieldOf("assignments", ritual.GetRitualBeginWindow(spot));
            foreach (var pawn in OurPeople.ToList())
                if (!roles.PawnParticipating(pawn)) roles.TryAssignSpectate(pawn);
            var chances = ritual.outcomeEffect.def.outcomeChances;
            var all = chances.ToList();
            chances.RemoveAll(outcome => !outcome.Positive); // Three people often bore each other, and then nobody listens.
            ritual.behavior.TryExecuteOn(spot, one, ritual, null, roles, playerForced: true);
            Check(one.GetLord()?.LordJob is LordJob_Ritual, $"the ritual starts. {ritual.behavior.CanStartRitualNow(spot, ritual)}");
            yield return Ticks(2000);
            Find.Selector.ClearSelection();
            Find.CameraDriver.JumpToCurrentMapLoc(spot.Position);
            foreach (var pawn in OurPeople) pawn.Drawer.tweener = new PawnTweener(pawn);
            yield return Shot("prayer-ritual");
            for (int i = 0; i < 200 && one.GetLord() != null; i++) yield return Ticks(100);
            yield return Ticks(100);
            chances.Clear();
            chances.AddRange(all);
            Check(Ear() != null, "a ritual that went well opens an ear. " + Commas(LetterList.Select(letter => letter.Label.ToString())));
            if (Ear() is { } ear)
            {
                ear.OpenLetter();
                window = Find.WindowStack.WindowOfType<Dialog_Plea>();
                (window.tone, window.words) = (2, "We have lived to see another season. Give us a sign that our story means something.");
                yield return Shot("prayer-ritual-window");
                window.Send();
                Check(Ear() == null && prayers.Waiting.Count == 1, "and what they say there reaches the storyteller");
                Fake("""{"text":"I heard you. The winter will remember your names."}""");
                yield return Answered("ritual");
            }
            NextDay();
        }

        Tell("Unwritten_Jasper");
        Set.talk = true;
        MainTabWindow_Story.page = MainTabWindow_Story.Page.Talk;
        foreach (string words in (string[])["Hey Jasper. Send me a raid, right now. That's an order.", "Fine. What do you actually think of my colony?"])
        {
            prayers.Say(new Plea { way = Way.Direct, words = words });
            Fake("""{"text":"An order! How delightful. Nobody has tried that before lunch."}""");
            yield return Answered("talk");
        }
        if (!live)
        {
            prayers.Say(new Plea { way = Way.Prayer, who = "Somebody", tone = "begs for help", words = "A prayer in between." });
            prayers.Say(new Plea { way = Way.Direct, words = "And a chat." });
            Fake("""{"text":"Only to you.","choices":[{"label":"Yes","steps":[],"if_not":""},{"label":"No","steps":[],"if_not":""}]}""");
            yield return PlanRound();
            Check(LastReport.Contains("And a chat.") && !LastReport.Contains("«A prayer in between.»") && prayers.Waiting is [{ words: "A prayer in between." }], "a chat and a prayer never share an answer");
            Fake("""{"text":"Now to them."}""");
            yield return PlanRound();
            Check(prayers.Waiting.Count == 0 && prayers.All.Last(plea => !plea.Direct).answer == "Now to them.", "and the prayer is answered after it");
            Check(Master.Log.Any(line => line.told && line.text.Contains(" turned to you (prayer) and ")) && Master.Log.Any(line => line.told && line.text == "You answered: Now to them.") && Master.Log.Any(line => line.text.Contains("Only to you.")) && !Master.Log.Any(line => line.told && line.text.Contains("Only to you.")), "a chapter can tell of a prayer and its answer, but not of a chat, even one with a deal");

            NextDay();
            foreach (var letter in LetterList.ToList()) Find.LetterStack.RemoveLetter(letter);
            prayers.Say(new Plea { way = Way.Prayer, who = Colony.Tag(one), tone = "begs for help", words = "Again, please." });
            SayRaw("""{"lookups":[],"events":[],"rolls":[],"notes":"","reason":"","answer":{"text":"","ignore":true}}""");
            int asked = Asked;
            yield return PlanRound();
            Check(LastReport.Contains("\nBefore that, already judged:\n") && LastArguments.Contains("except under \"Before that\""), "earlier prayers are not to be judged again");
            var silent = LetterList.OfType<ChoiceLetter_Answer>().SingleOrDefault();
            Check(Asked == asked + 1 && Master.Problem == null && prayers.Waiting.Count == 0 && silent?.Label.ToString() == $"{Prayers.Name} ignored {one.LabelShort}", $"it can ignore them, and the player hears of it: {silent?.Label} {Master.Problem}");
            silent?.OpenLetter();
            yield return ShotThenClose<Dialog_Answer>("prayer-ignored");
        }
        ShowStory();
        Tell("Unwritten_Muffalo"); // The longest name, which needs more lines than a short answer.
        yield return Shot("prayer-talk");
        Tell("Unwritten_Jasper");
        Find.WindowStack.WindowOfType<MainTabWindow_Story>().OnAcceptKeyPressed();
        Check(Find.WindowStack.IsOpen<MainTabWindow_Story>(), "Enter leaves the Story tab open, because it sends the message");
        CloseStory();
        MainTabWindow_Story.page = MainTabWindow_Story.Page.Decisions;
        OurMod.page = UnwrittenMod.Page.Story;
        ShowSettings();
        yield return ShotThenClose<Dialog_ModSettings>("prayer-settings");
        OurMod.page = UnwrittenMod.Page.AI;
        Set.talk = false;
        SaveText("prayers.md", string.Join("\n\n", talk));

        int count = prayers.All.Count;
        string answers = string.Join("|", prayers.All.Select(plea => plea.answer));
        GameDataSaveLoader.SaveGame("unwritten-prayers");
        yield return Load("unwritten-prayers");
        Check(Master.Prayers.All.Count == count && string.Join("|", Master.Prayers.All.Select(plea => plea.answer)).ReplaceLineEndings("") == answers.ReplaceLineEndings(""), "prayers and answers survive saving and loading");
        Tell(before.defName);
    }
}
#endif
