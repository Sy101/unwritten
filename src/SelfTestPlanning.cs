#if DEBUG
using System.Xml.Linq;

namespace Unwritten;

public partial class SelfTest
{
    private static IEnumerable OnlyOnePlanned(string first, string second, string because)
    {
        PlanList.Clear();
        string later = PlanEvent("Second", 5, second);
        foreach (var (where, events, waiting, answer) in ((string, string[], string, string)[])[
            ("in the same plan", [PlanEvent("First", 1, first), later], "", ""),
            ("behind a choice of the same plan", [PlanEvent("First", 1, DealStep("Deal", first)), later], "", ""),
            ("in the answer to the player", [later], "", $$""","answer":{"text":"So be it.","choices":[{{Choice("Yes", first)}},{{Choice("No")}}]}"""),
            ("already waiting", [later], first, "")])
        {
            if (waiting != "") AddPlan(-7, "First", NowTick + GenDate.TicksPerDay, waiting);
            if (answer != "") Master.Prayers.Say(new Plea { way = Way.Direct, words = "Well?" });
            SayPlan(events, answer);
            int asked = Asked;
            yield return PlanRound();
            Check(Asked == asked + 2 && LastReport.Contains(because) && !InPlans("Second"), $"a second one is sent back, with the first {where}: asked {Asked - asked} times, {Master.Problem}");
            PlanList.Clear();
        }
        AddPlan(-7, "First", NowTick + GenDate.TicksPerDay, first);
        SayPlan([later], ",\"cancel\":[-7]");
        int before = Asked;
        yield return PlanRound();
        Check(Asked == before + 1 && InPlans("Second") && !InPlans("First"), $"but it may replace the first: asked {Asked - before} times, {Master.Problem}");
        PlanList.Clear();
    }

    private static void NoLetterDue()
    {
        foreach (var line in Master.History) line.awaitsLetter = false;
    }

    private static IEnumerable BigMoments()
    {
        PlanList.Clear();
        yield return QuietPlan();
        static Pawn Settler() => SpawnNear(PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true, fixedBiologicalAge: 30, canGeneratePawnRelations: false)), OurPeople.First().Position, 8);
        Pawn bride = OurPeople[0], groom = OurPeople[1], lost = Settler(), other = Settler();
        string pair = $"{Colony.Tag(bride)} and {Colony.Tag(groom)}", dead = $"{Colony.Tag(lost)} and {Colony.Tag(other)}";
        string Listed() => LastReport.Split("\n--- " + Briefing.MomentsTitle).ElementAtOrDefault(1)?.Split("\n--- ")[0] ?? "";
        int asked = Asked;
        int Requests() => -asked + (asked = Asked);

        int planned = Master.NextPlanTick;
        TaleRecorder.RecordTale(TaleDefOf.Marriage, bride, groom);
        Check(Master.NextPlanTick < planned && Master.NextPlanTick <= NowTick + GenDate.TicksPerDay / 4, $"a wedding brings the next plan forward: from {planned - NowTick} to {Master.NextPlanTick - NowTick} ticks");
        SayPlan([PlanEvent("Supper", 1, LetterStep("Supper", $"{Colony.Tag(bride)} cooks.")), PlanEvent("The wedding", 10, LetterStep("The wedding", pair + " said yes."))]);
        yield return PlanRound(letterDue: true);
        Check(Requests() == 2 && Listed().Contains(pair + " got married") && LastReport.Contains($"no event starts with a letter about \"{pair} got married\""), "a plan is sent back if its letter about a wedding names only one of them or comes too late: " + Listed());
        PlanList.Clear();
        yield return QuietPlan(letterDue: true);
        Check(Requests() == 1 && Listed().Contains(pair + " got married"), "but only once, though the AI still reads that the letter is missing");

        for (int i = 0; i < Conversation.MaxWaiting; i++) AddPlan(-20 - i, "Waiting", NowTick + GenDate.TicksPerDay, LetterStep("Waiting", "It waits."));
        SayPlan([PlanEvent("Wed at last", 0, LetterStep("Wed at last", pair + " said yes."))]);
        yield return PlanRound(letterDue: true);
        Check(Requests() == 1 && Master.AwaitingLetter([]).Count == 0 && InPlans("Wed at last"), $"with six events waiting there is still room for it: {Master.Problem}");
        yield return Ticks(120);
        PlanList.Clear();
        Check(Letter("Wed at last") != null && Master.AwaitingLetter([]).Count == 0, "once it has come, the moment has its letter");

        lost.Kill(null);
        other.Kill(null);
        for (int i = 0; i < 2; i++) SayPlan([PlanEvent("Two graves", 0, LetterStep("Two graves", dead + " are gone."), PawnStep("illness", "nobody", "nothing"))]);
        yield return PlanRound(letterDue: true);
        Check(Requests() == 2 && Listed().Contains(Colony.Tag(lost) + " died") && Listed().Contains(Colony.Tag(other) + " died") && !Listed().Contains("married") && !LastReport.Contains("no event starts with a letter") && Master.AwaitingLetter([]).Count == 0
            && PlanTitled("Two graves") is { } graves && !graves.steps.Contains("illness"), $"one letter is enough for two who died, and it stays when what follows it is wrong: {Listed()} {Commas(PlanList.Select(item => item.title + item.steps))}");
        yield return Ticks(120);
        Check(Letter("Two graves") != null, "and it comes at once");
        yield return QuietPlan(letterDue: true);
        Check(Requests() == 1 && Listed() == "", "then the AI is not told of it again");

        Master.Milestone(new("Unwritten.HadChild", Colony.Tag(bride)), ownLetter: true);
        Master.History[^1].tick -= 4 * GenDate.TicksPerDay;
        Master.Milestone(new("Unwritten.CameHome", Colony.Tag(groom)));
        Check(Master.AwaitingLetter([]).Count == 0, "what is long ago gets no letter any more, and who came with one needs no other");
        foreach (var pawn in (Pawn[])[lost, other]) pawn.Corpse?.Destroy();
        PlanList.Clear();

        const string TellsOfGreta = ",\"tells_of\":[\"Greta #987654321 died\"]";
        Master.Milestone(new("Unwritten.Died", "Greta #987654321"), ownLetter: true);
        SayPlan([PlanEvent("A trader", 0, LetterStep("A trader", "He greets you.", TellsOfGreta))]);
        yield return PlanRound(letterDue: true);
        Check(Requests() == 2 && Master.AwaitingLetter([]).Count == 1, "nor does a letter about something else count for somebody the game no longer finds");
        PlanList.Clear();
        SayPlan([PlanEvent("Greta", 10, LetterStep("Greta", "Greta is gone."))]);
        yield return PlanRound(letterDue: true);
        Check(Requests() == 1 && InPlans("Greta") && Master.AwaitingLetter([]).Count == 0, "a late letter that is taken anyway is not asked for again");
        SayPlan([PlanEvent("Greta's grave", 10, LetterStep("Greta's grave", "Greta rests."))], $",\"cancel\":[{PlanTitled("Greta").id}]");
        yield return PlanRound(letterDue: true);
        Check(Requests() == 1 && PlanList is [{ title.English: "Greta's grave" }] && Master.AwaitingLetter([]).Count == 0, $"nor when the AI replaces it with another: {Commas(PlanList.Select(item => item.title))}");
        SayPlan([], $",\"cancel\":[{PlanList[0].id}]");
        yield return PlanRound(letterDue: true);
        Check(Requests() == 1 && Listed() == "" && PlanList.Count == 0 && Master.AwaitingLetter([]).Count == 1, "when the AI cancels it without another, the moment waits again");
        yield return QuietPlan(letterDue: true);
        Check(Requests() == 1 && Listed().Contains("Greta"), "and the AI is reminded, but no plan is sent back for it");
        Master.Schedule("Too late", Json.Array($"[{LetterStep("Too late", "Greta is gone.", TellsOfGreta)}]"), NowTick - 1, NowTick - 1);
        bool onItsWay = Master.AwaitingLetter([]).Count == 0;
        yield return Ticks(120);
        Check(onItsWay && PlanList.Count == 0 && Letter("Too late") == null && Master.AwaitingLetter([]).Count == 1, "it waits again too when its letter could not come in time");

        NoLetterDue();
        Pawn ann = Settler(), bob = Settler(), cleo = Settler();
        string mourner = Colony.Tag(cleo), buried = $"{Colony.Tag(ann)} and {Colony.Tag(bob)}";
        ann.Kill(null);
        bob.Kill(null);
        SayPlan([PlanEvent("Cleo mourns", 3, LetterStep("Cleo mourns", $"{mourner} mourns {buried}."), """{"do":"mood","who":"all","amount":-3,"hours":60,"text":"two graves"}""")]);
        yield return PlanRound(letterDue: true);
        GameDataSaveLoader.SaveGame("unwritten-moments");
        yield return Load("unwritten-moments");
        Check(Requests() == 1 && InPlans("Cleo mourns") && Master.AwaitingLetter([]).Count == 0, $"two moments are not asked for while the letter they share is on the way, also after loading: {Master.Problem}");
        Colony.Anyone(mourner).Single().Kill(null);
        Check(InPlans("Cleo mourns") && Master.AwaitingLetter([]).Count == 3, $"but both are again once the letter is lost, though the rest of the event stays: {Commas(Master.AwaitingLetter([]).Select(line => line.text))}");
        PlanList.Clear();
        SayPlan([PlanEvent("Three graves", 0, LetterStep("Three graves", $"{buried} and {mourner} are gone."))]);
        yield return PlanRound(letterDue: true);
        yield return Ticks(120);
        Check(Requests() == 1 && Letter("Three graves") != null && Master.AwaitingLetter([]).Count == 0, "and then another letter tells of them");
        PlanList.Clear();
    }

    private static IEnumerable SecretPlot()
    {
        static string Told(string stages, int at) => $$""","plot":{"goal":"Gorblat wants the colony","driver":"Gorblat","stages":{{stages}},"now":{{at}}}""";
        const string Three = """["Gorblat asks","Gorblat steals","Gorblat attacks"]""";
        Master.Plot = null;
        Say(Answer("[]", Told(Three, 1)));
        yield return PlanRound();
        Check(LastReport.Contains("You have no main plot yet") && Master.Plot is { now: 1, stages.Count: 3 }, $"the AI is asked for a main plot, and it is kept: {Master.Problem}");
        int began = Master.Plot.since -= 2 * GenDate.TicksPerDay, asked = Asked;
        Say(Answer("[]"));
        yield return PlanRound();
        Check(LastReport.Contains("stage 1 (NOW): Gorblat asks\nstage 2: Gorblat steals") && LastReport.Contains("Stage 1 of 3 of your main plot began 2"), "the next report has it, with the stage under way");
        foreach (string broken in (string[])[Told("[]", 2), Told("7", 2), Told("""["Gorblat asks",{},"Gorblat attacks"]""", 2), Told("""["a","b","c","d","e","f"]""", 6), Told(Three, 2).Replace(":2}", ":\"stage 2\"}")])
        {
            Say(Answer("[]", broken));
            yield return PlanRound();
        }
        Check(Asked == asked + 6 && Master.Plot is { now: 1, stages.Count: 3 }, $"it stays when it is left out or broken, without another request: {Asked - asked}");
        Say(Answer("[]", Told("""["They paid Gorblat","Gorblat wants more","Gorblat attacks"]""", 1)));
        yield return PlanRound();
        Check(Master.Plot.since == began && Master.Plot.stages[0] == "They paid Gorblat", "a stage that is only rewritten goes on");
        Say(Answer("[]", Told(Three, 9)));
        yield return PlanRound();
        Say(Answer("[]"));
        yield return PlanRound();
        Check(Master.Plot.now == 4 && Master.Plot.since > began && LastReport.Contains("Let it rest"), "after the last stage it is over, and no new one is asked for yet");
        Check(!ChapterWriter.Data(Master).Contains("Gorblat") && !Master.Log.Concat(Master.Decisions).Concat(HistoryList).Any(line => line.text.Contains("Gorblat")), "nothing that the player, a chapter or RimTalk reads has it");
        Master.Plot = null;
    }

    private static IEnumerable WorldStory()
    {
        const string Nudge = "Nothing is going on between the other factions";
        PlanList.Clear();
        (Master.Plot, Master.worldStoryEnd) = (null, -1);
        yield return QuietPlan();
        Check(!LastReport.Contains(Nudge), "the other factions wait until there is a main plot");
        Master.Plot = new Plot { goal = "Who owns Ytt", driver = "The clan", stages = ["A demand", "A theft"], now = 1, since = NowTick };
        var (north, south, _) = TestFactions();
        north.TryAffectGoodwillWith(south, -north.GoodwillWith(south), canSendMessage: false, canSendHostilityLetter: false);
        SayPlan([PlanEvent("Toll", 1, LetterStep("Shouting", "They shout."), DelayStep(60), $$"""{"do":"relations","name":"{{north.Name}}","faction":"{{south.Name}}","to":"hostile","title":"War","text":"They are at war."}""", DelayStep(72), LetterStep("Refugees", "They flee."))]);
        yield return PlanRound();
        int end = NowTick + 133 * GenDate.TicksPerHour;
        Check(LastReport.Contains(Nudge) && InPlans("Toll") && Math.Abs(Master.worldStoryEnd - end) < GenDate.TicksPerHour, $"then the AI is asked for a story among them, and its end is known: {Master.Problem}, {Master.worldStoryEnd - end}");
        yield return QuietPlan();
        Check(!LastReport.Contains(Nudge) && LastReport.Contains($"factions, {Master.worldStory} under ALREADY PLANNED"), "but for no second one while it goes on");
        foreach (string stage in (string[])["Shouting", "War", "Refugees"])
        {
            foreach (var item in PlanList) (item.tick, item.giveUpTick) = (NowTick, NowTick + GenDate.TicksPerDay);
            yield return Ticks(120);
            Check(Letter(stage) != null, $"its stages come without the AI: {stage}");
        }
        Check(north.HostileTo(south) && PlanList.Count == 0, "and the two are at war");
        Master.worldStoryEnd = NowTick - 6 * GenDate.TicksPerDay;
        yield return QuietPlan();
        Check(LastReport.Contains(Nudge), "some days after its end comes the next one");
        Say(Answer($$"""[{"title":"War","in_hours":1,"steps":[{{DelayStep(200)}},{"do":"relations","name":"{{north.Name}}","faction":"{{south.Name}}","to":"neutral","title":"Peace","text":"They made peace."}]}]"""));
        yield return PlanRound();
        int began = Master.worldStory;
        bool runs = Master.worldStoryEnd > NowTick && PlanList.Any(item => item.id == began);
        Say(Answer("[]", $$""","cancel":[{{began}}]"""));
        yield return PlanRound();
        Check(runs && Master.worldStoryEnd <= NowTick && PlanList.Count == 0, $"one that is cancelled is over at once: {Master.Problem}");
        north.TryAffectGoodwillWith(south, -north.GoodwillWith(south), canSendMessage: false, canSendHostilityLetter: false);
        (Master.Plot, Master.worldStory, Master.worldStoryEnd) = (null, 0, -1);
    }

    private static IEnumerable PlansAndMemory()
    {
        Set.askFirst = true;
        Say(null, "hang");
        int had = Asked;
        Master.PlanNow(byPlayer: true);
        yield return WaitForTalk();
        while (Asked == had) yield return 0;
        GameDataSaveLoader.SaveGame("unwritten-click");
        yield return Load("unwritten-click");
        yield return Ticks(600);
        Check(Asked == had + 1 && !Master.Thinking && Master.AwaitsClick, $"a game saved in the middle of a plan needs a new click after loading: {Asked - had}");
        Set.askFirst = false;
        yield return BigMoments();
        yield return SecretPlot();
        yield return WorldStory();
        PlanList.Clear();
        static string Tale(string title) => LetterStep(title, "It happened.");
        string later = DelayStep(1);
        int now = NowTick;

        int id = Master.Schedule("Two parts", Json.Array($"[{Tale("Part one")},{later},{Tale("Part two")}]"), now).id;
        yield return Ticks(120);
        Check(Letter("Part one") != null && PlanList is [{ title.English: "Two parts" } rest] && rest.id == id, $"the next part of an event keeps its id: {id}, {Commas(PlanList.Select(item => item.id))}");
        if (PlanList.Count > 0)
        {
            var again = PlanList[0];
            PlanList.Clear();
            Master.PlanRest(again, Json.Array($"[{Tale("Part two")}]").OfType<JsonObject>(), GenDate.TicksPerHour, retry: true);
        }
        var cancel = Answer("[]", $$""","cancel":[{{id}}]""");
        Say(cancel);
        yield return PlanRound();
        Check(PlanList.Count == 0 && Master.Log[^1].text == "You cancelled \"Two parts\"", $"and so does one that is tried again, so the AI can still cancel it: {PlanList.Count} left, {Master.Log[^1].text}");

        Pawn bride = OurPeople[0], groom = OurPeople[1];
        string Engaged(string title) => LetterStep(title, $"{Colony.Tag(bride)} is engaged.");
        void Soon(string title, string step) => Master.Schedule(title, Json.Array($"[{step}]"), NowTick + 60);
        Soon("One wedding supper", Engaged("One wedding supper"));
        Soon("Too early to tell", Engaged("Too early to tell"));
        Soon("Nobody's wedding", Tale("Nobody's wedding"));
        Soon("Paid for the wedding", Engaged("Paid for the wedding"));
        PlanTitled("Paid for the wedding").promised = true;
        TaleRecorder.RecordTale(TaleDefOf.Marriage, bride, groom);
        Master.Milestone(new("Unwritten.CameHome", Colony.Tag(OurPeople[2])));
        Soon("Home again", LetterStep("Home again", $"{Colony.Tag(OurPeople[2])} tells of it."));
        Check(Master.NewsFor(new Planned { steps = $$"""[{"do":"custom","name":"x","text":"{{Colony.Tag(bride)}} gets ready for her wedding."}]""" }) == null, "a custom event that was paid for is never called outdated");
        NoLetterDue();
        int plansAsked = Asked;
        yield return Ticks(180);
        Check(Letter("Nobody's wedding") != null && Letter("Paid for the wedding") != null && Letter("Home again") != null && Letter("One wedding supper") == null && InPlans("One wedding supper") && InPlans("Too early to tell") && Asked == plansAsked,
            $"a letter about somebody who has married since waits for the next plan, without asking for one, and others don't: {Commas(PlanList.Select(item => item.title))}");
        Say(Answer("[]", $$""","cancel":[{{PlanTitled("Too early to tell")?.id}}]"""));
        yield return PlanRound();
        Check(LastReport.Split('\n').Count(line => line.Contains($"{Colony.Tag(bride)} and {Colony.Tag(groom)} got married\". If a text") && line.Contains($"«{Colony.Tag(bride)} is engaged.»")) == 2, "the AI reads what has happened since, and the text it wrote before");
        yield return Ticks(GenDate.TicksPerHour + 120);
        Check(Letter("One wedding supper") != null && Letter("Too early to tell") == null && PlanList.Count == 0, $"then it comes, unless the AI cancels it: {Commas(PlanList.Select(item => item.title))}");
        Soon("Without the AI", Engaged("Without the AI"));
        TaleRecorder.RecordTale(TaleDefOf.Marriage, bride, groom);
        NoLetterDue();
        int covered = (int)FieldOf("coveredUntil", Master);
        SetField("coveredUntil", Master, 0);
        yield return Ticks(180);
        Check(Letter("Without the AI") != null, "nor does it wait for an AI that no longer answers");
        SetField("coveredUntil", Master, covered);

        Master.Sky.Clear();
        Master.Sky.Add(new SkyPlan { mapId = -77, weather = "Clear", ticks = 1000 });
        Master.Sky.Add(new SkyPlan { mapId = Map.uniqueID, weather = "Clear", ticks = 1000 });
        SetField("curWeatherDuration", Map.weatherDecider, 10 * GenDate.TicksPerDay);
        yield return Ticks(251);
        Check(Master.Sky.Count == 1 && Master.Sky[0].mapId == Map.uniqueID, $"weather planned for a place that is gone is dropped: {Master.Sky.Count} left");
        string sky = $$"""{"name":"{{Map.weatherManager.curWeather.defName}}","hours":5}""", weather = $$""","weather":[{{sky}},{{sky}}]""";
        Set.leftToGame.Add("weather");
        yield return Ticks(251);
        int waiting = Master.Sky.Count, asked = Asked;
        Say(Answer("[]", weather));
        yield return PlanRound();
        Check(waiting == 0 && Master.Sky.Count == 0 && Asked == asked + 1 && Master.Problem == null, $"weather left to the game: what waited is gone, and nothing is taken from an answer: {waiting}, {Master.Sky.Count}, {Master.Problem}");
        Check(!LastReport.Contains("--- WEATHER") && !LastArguments.Contains("- weather:") && !LastArguments.Contains("\"weather\"") && !LastArguments.Contains("\\\"weather"), "and the AI is neither told nor asked about it");
        var scan = new Scan();
        while (!scan.Tick()) yield return 0;
        string Refused() => string.Join("; ", Mistakes(Json.Array($$"""[{"do":"weather","name":"{{Map.weatherManager.curWeather.defName}}","hours":5}]"""), new Check(scan, Map)));
        string refused = Refused();
        Set.leftToGame.Remove("weather");
        Check(refused.Contains("leaves the weather to the game") && Refused() == "", $"nor may an event of its own change it: {refused} / {Refused()}");
        Say(Answer("[]", weather));
        yield return PlanRound();
        Check(Master.Sky.Count > 0 && LastReport.Contains("--- WEATHER") && LastArguments.Contains("- weather:"), $"otherwise it is asked for as before: {Master.Sky.Count}");

        IEnumerable Asking()
        {
            Master.PlanNow();
            for (int i = 0; i < 6000 && Talk(Master) == null; i++) yield return Ticks(1);
        }
        Say(Answer("[]"));
        yield return Asking();
        ShowStorytellers();
        Tell("Cassandra");
        yield return Frames(10);
        bool thinking = Master.Thinking;
        Tell(Catalog.Ours.defName);
        CloseWindow<Page_SelectStorytellerInGame>();
        while (Master.Thinking) yield return 0;
        Check(thinking && Master.Problem == null, "reading about another storyteller stops no plan: " + Master.Problem);

        yield return Asking();
        var reply = (Task)FieldOf("waiting", Talk(Master));
        now = NowTick;
        PlanList.Clear();
        Master.Answered("A bargain", "Pay", Json.Array($"[{Tale("As promised")},{later},{Tale("The rest of it")}]"));
        Master.Schedule("Not promised", Json.Array($"[{Tale("Not promised")}]"), now, now + 60);
        ((List<HeldRoll>)Master.Held).Add(new HeldRoll { id = -5, kind = "illness", key = "test", step = Tale("Weeks later"), what = "A test roll", since = now });
        ShowStorytellers();
        Tell("Cassandra");
        yield return Frames(5);
        bool before = Master.Thinking;
        CloseWindow<Page_SelectStorytellerInGame>();
        yield return Frames(5);
        Check(before && !Master.Thinking, "but once the page is closed, the other storyteller is the choice");
        while (!reply.IsCompleted) yield return 0;
        yield return Ticks(GenDate.TicksPerHour + 200);
        Check(Letter("As promised") != null && Letter("The rest of it") != null && Letter("Not promised") == null, $"what the player was promised still comes then, and nothing else: {Commas(PlanList.Select(item => item.title))}");
        Check(Master.Held.Count == 0 && Master.Log.Any(line => line.text.StartsWith("Back to the game's dice, because another storyteller") && line.text.EndsWith("A test roll")), $"held rolls go back to the game's dice: {Master.Held.Count}");
        Tell(Catalog.Ours.defName);
        yield return Ticks(300);
        Check(Letter("Weeks later") == null && Letter("Not promised") == null, "and don't come once the AI is back");

        var chronicle = (List<LogLine>)Master.Chronicle;
        var history = HistoryList;
        var (chronicleBefore, historyBefore) = (chronicle.ToList(), history.ToList());
        chronicle.Clear();
        history.Clear();
        for (int i = 0; i < 300; i++)
        {
            var death = new LogLine { tick = i, text = $"Settler{i} #{987000000 + i} died", lasting = true };
            chronicle.Add(death);
            history.Add(death);
        }
        chronicle.Add(new LogLine { tick = now, text = "The AI's own words." });
        for (int i = 0; i < 2; i++)
        {
            Say(Answer("[]", $$""","chronicle_rewrite":"Shorter.","chronicle_add":"Plan {{i}}." """));
            yield return PlanRound();
        }
        Check(!LastReport.Contains("CHRONICLE (full") && HasAll(LastReport, "The AI's own words.", "Plan 0.", "Settler299 ") && chronicle.All(line => line.text != "Shorter."), "many deaths alone don't make the chronicle full, and leave room for the AI's own words");
        Check(history.Count == 302 && history[0].text.StartsWith("Settler0 ") && history[^1].text == "Plan 1." && Text.ForPlayer(history[0].text) == "Settler0 died" && chronicle.Count < 100, $"the player's history keeps every line, while the AI reads only the latest: {history.Count} and {chronicle.Count}");

        chronicle.Clear();
        chronicle.Add(new LogLine { tick = now, text = "Founder #987000000 died", lasting = true });
        for (int i = 0; i < 100; i++) chronicle.Add(new LogLine { tick = now, text = $"Settler{i} #{987000001 + i} had a child", lasting = true });
        yield return QuietPlan();
        Check(chronicle[0].text.StartsWith("Founder ") && chronicle[^1].text.StartsWith("Settler99 ") && !chronicle.Any(line => line.text.StartsWith("Settler0 ")), $"a death stays when older births have to go: {chronicle[0].text}, {chronicle.Count}");

        Master.Record("The well ran dry", told: true);
        SayRaw("""{"title":"The Well","text":"There was no water."}""");
        Master.WriteChapter();
        while (Master.WritesChapter) yield return 0;

        GameDataSaveLoader.SaveGame("unwritten-old");
        string path = GenFilePaths.FilePathForSavedGame("unwritten-old");
        var save = XDocument.Load(path, LoadOptions.PreserveWhitespace);
        save.Descendants("li").Single(node => (string)node.Attribute("Class") == typeof(GameMaster).FullName).Element("history").Remove();
        save.Descendants("alreadyTold").Remove();
        save.Save(path, SaveOptions.DisableFormatting);
        yield return Load("unwritten-old");
        Check(Master.History.Count == chronicle.Count && Master.History.Select(line => line.text).SequenceEqual(chronicle.Select(line => line.text)), $"a save from before keeps the history it still has: {Master.History.Count} of {chronicle.Count}");
        bool nothingNew = ChapterWriter.WhyNot(Master) != null;
        ((List<LogLine>)Master.Log).Add(new LogLine { tick = Master.Chapters[^1].tick, text = "The well is full again", told = true });
        SayRaw("""{"title":"The Rain","text":"There was water."}""");
        Master.WriteChapter();
        while (Master.WritesChapter) yield return 0;
        Check(nothingNew && LastReport.Contains("The well is full again") && !LastReport.Contains("The well ran dry"), "nor is anything told twice after a chapter from before, and what comes in the same moment is told");
        foreach (var (list, was) in new[] { (Master.Chronicle, chronicleBefore), (Master.History, historyBefore) })
        {
            ((List<LogLine>)list).Clear();
            ((List<LogLine>)list).AddRange(was);
        }
    }
}
#endif
