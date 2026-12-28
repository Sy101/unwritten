#if DEBUG
using System.Text.RegularExpressions;
using HarmonyLib;

namespace Unwritten;

public partial class SelfTest
{
    // Stands in for EchoColony's class of the same name (commit 8339653), which keeps and returns the same list.
    private static class TalesCache
    {
        private static readonly List<string> kept = ["Married"];

        public static List<string> GetTalesFor(Pawn pawn, int maxCount = 4) => kept;

        public static (List<string> shared, List<string> personal) GetTalesForPair(Pawn pawn, Pawn other, int maxShared = 3, int maxPersonal = 4) => (["Both"], ["Alone"]);
    }

    private static IEnumerable StoryForRimTalk()
    {
        var api = AccessTools.TypeByName("RimTalk.API.RimTalkPromptAPI");
        bool rimTalk = api?.GetMethod("RegisterEnvironmentHook") != null;
        string expected = string.Join(", ", new[] { rimTalk ? "RimTalk" : null, AccessTools.TypeByName("EchoColony.TalesCache") != null ? "EchoColony" : null }.Where(name => name != null));
        Check(Gossip.Listeners == expected, "RimTalk and EchoColony hear of the story if they are there and have not changed: " + Gossip.Listeners);
        Check(((Action<Type>[])[Gossip.LinkRimTalk, Gossip.LinkEchoColony]).All(link => !Gossip.Link("Testmod", null, link) && !Gossip.Link("Testmod", typeof(SelfTest), link)), "without them, or with one that has changed, nothing happens");

        List<LogLine> log = (List<LogLine>)Master.Log, chronicle = (List<LogLine>)Master.Chronicle;
        var (logBefore, chronicleBefore, plansBefore) = (log.ToList(), chronicle.ToList(), PlanList.ToList());
        log.Clear();
        chronicle.Clear();
        PlanList.Clear();
        foreach (var letter in LetterList.ToList()) Find.LetterStack.RemoveLetter(letter);
        var archive = Find.Archive.ArchivablesListForReading.ToList();
        foreach (var each in archive) Find.Archive.Remove(each);
        const int Hour = GenDate.TicksPerHour, Day = GenDate.TicksPerDay;
        string Told(string events = "") => Gossip.Add(Map, events);
        Check(Told("Raid (5h ago)") == "Raid (5h ago)" && Told() == "", "with no story, nothing is added");

        Pawn one = OurPeople[0], other = OurPeople[1];
        string first = Colony.Tag(one), second = Colony.Tag(other);
        void Later(int ticks) { foreach (var line in log) line.tick -= ticks; foreach (var letter in LetterList) letter.arrivalTick -= ticks; }

        RunSteps("Feud", LetterStep("Bad blood", "Somebody has cut the saddle straps."));
        Find.LetterStack.ReceiveLetter("Cargo pods", "You have detected a cluster of cargo pods.", LetterDefOf.NeutralEvent);
        using (Recorder.Watch("AI", "Gift from the sky", "They say it was meant for the old mayor.")) Recorder.Fire(new FiringIncident(IncidentDefOf.Eclipse, null, new IncidentParms { target = Map, forced = true }), out _);
        RunSteps("Mood", $$"""{"do":"mood","who":"{{first}}","amount":5,"hours":24,"text":"Slept like a stone"}""");
        RunSteps("Opinion", $$"""{"do":"mood","who":"{{first}}","with":"{{second}}","amount":-12,"hours":48,"text":"The saddle straps"}""");
        Master.Record($"{first} turned to you (prayer) and begged", told: true);
        Master.Record("You answered: Patience.", told: true);
        Master.Answered("Bad blood", "Look the other way", []);
        Master.Record("SECRET plan of the storyteller");
        Master.Note("SECRET decision");
        AddPlan(-7, "SECRET", NowTick + Day, LetterStep("SECRET", "SECRET"));
        chronicle.Add(new LogLine { tick = NowTick, text = $"Day 1: {first} came to the valley." });
        string kinds = string.Join(" | ", log.Select(line => $"{line.text} [{(line.told ? "told" : "")} {(line.common ? "common" : "")}]"));

        Later(3 * Hour);
        string all = Told();
        SaveText("rimtalk-story.txt", all);
        string[] wanted =
        [
            "The talk of the colony:", "Bad blood: Somebody has cut the saddle straps. (3h ago)", "Gift from the sky: They say it was meant for the old mayor.", $"{one.LabelShort} thinks worse of {other.LabelShort} now: The saddle straps (3h ago)",
            $"{one.LabelShort} turned to the higher being {Prayers.Name} (prayer) and begged", $"The higher being {Prayers.Name} answered: Patience.", "The colony answered \"Bad blood\" with: Look the other way", $"Longer ago (today is {Briefing.Day(NowTick)}): Day 1: {one.LabelShort} came to the valley.",
        ];
        Check(wanted.All(all.Contains), $"what the player saw of the story is passed on, missing: {Commas(wanted.Where(want => !all.Contains(want)))}: {all} / {kinds}");
        Check(!all.Contains("SECRET") && !all.Contains('#'), "but nothing planned or decided, and no numbers of people");
        Check(!all.Contains("Slept like a stone") && log.Any(line => line.text.StartsWith("Cargo pods")) && !all.Contains("Cargo pods"), "nor what RimTalk finds in the game itself, such as moods and the game's own letters");

        Check(Gossip.Link("EchoColony", typeof(TalesCache), Gossip.LinkEchoColony), "a mod built like EchoColony can be linked");
        var (chat, again, pair) = (TalesCache.GetTalesFor(one), TalesCache.GetTalesFor(one), TalesCache.GetTalesForPair(one, other));
        Check(chat.SequenceEqual(["Married", all]) && again.SequenceEqual(chat) && pair.shared.SequenceEqual(["Both", all]) && pair.personal.SequenceEqual(["Alone"]), "it gets the story once, after its own events: " + string.Join(" / ", again));
        Set.gossip = false;
        Check(TalesCache.GetTalesFor(one).Count == 1 && TalesCache.GetTalesForPair(one, other).shared.Count == 1, "but not when it is switched off");
        Set.gossip = true;
        new Harmony("Sy101.Unwritten.Gossip").Unpatch(AccessTools.Method(typeof(TalesCache), "GetTalesFor"), HarmonyPatchType.Postfix, "Sy101.Unwritten.Gossip");
        new Harmony("Sy101.Unwritten.Gossip").Unpatch(AccessTools.Method(typeof(TalesCache), "GetTalesForPair"), HarmonyPatchType.Postfix, "Sy101.Unwritten.Gossip");

        string both = Told("Raid (5h ago)\nBad blood (3h ago)\nBad (4h ago)");
        Check(both.StartsWith("Raid (5h ago)\nBad (4h ago)\nThe talk of the colony:\n") && Regex.Count(both, "Bad blood[:( ]") == 1, "a letter that RimTalk lists too is told once, with its text: " + both);
        string twice = Told("Bad blood (1h ago)");
        Check(twice.StartsWith("Bad blood (1h ago)\n") && twice.Contains("Bad blood: "), "but a newer letter with the same title stays: " + twice);
        Later(-2 * Hour);
        string fresh = Told("Bad blood (1h ago)");
        Check(fresh.StartsWith("Bad blood (1h ago)\n") && !fresh.Contains("saddle straps. "), "and left to RimTalk while it is new, because then it sends the text itself: " + fresh);
        Check(Told().Contains("Bad blood: "), "unless RimTalk leaves letters out");

        Set.gossip = false;
        Check(Told("Raid (5h ago)") == "Raid (5h ago)", "switched off, nothing is added");
        Set.gossip = true;
        var teller = Find.Storyteller.def;
        Find.Storyteller.def = StorytellerDefOf.Cassandra;
        Check(Told("Raid (5h ago)") == "Raid (5h ago)", "nor with another storyteller");
        Find.Storyteller.def = teller;

        PlanList.Add(new Planned { id = -8, title = "Steel", tick = NowTick + Hour, giveUpTick = int.MaxValue, steps = $$"""[{"do":"if","is":"has","name":"Steel","amount":90000,"hours":20,"goal":"Steel for the bridge","until":{{NowTick + 20 * Hour}},"steps":[],"otherwise":[]}]""" });
        Check(Told().Contains("Still to be managed in time: Steel for the bridge ("), "what the alert on the right asks for is in it: " + Told());
        PlanList.Clear();

        if (rimTalk)
        {
            Later(6 * Hour);
            Find.LetterStack.ReceiveLetter("A quiet morning", "Nothing stirs.", LetterDefOf.NeutralEvent);
            object Get(string type, string name) => AccessTools.Property(AccessTools.TypeByName(type), name).GetValue(null);
            var request = Activator.CreateInstance(AccessTools.TypeByName("RimTalk.Data.TalkRequest"), "(Talk about the day)", one, other, Enum.Parse(AccessTools.TypeByName("RimTalk.Source.Data.TalkType"), "Other"));
            var manager = Get("RimTalk.Prompt.PromptManager", "Instance");
            var messages = (IEnumerable)AccessTools.Method(manager.GetType(), "BuildMessages").Invoke(manager, [request, new List<Pawn> { one, other }, "idle"]);
            string sent = string.Join("\n\n", messages.Cast<object>().Select(message => $"=== {FieldOf("Item1", message)} ===\n{FieldOf("Item2", message)}"));
            SaveText("rimtalk-request.txt", sent);
            Check(sent.Contains("A quiet morning (1h ago)") && Regex.Count(sent, "The talk of the colony:") == 1 && Regex.Count(sent, "Bad blood: ") == 1 && !sent.Contains("Bad blood (") && !sent.Contains("SECRET"), "the real RimTalk puts it once into what it sends, see rimtalk-request.txt");
        }

        log.Clear();
        for (int i = 0; i < 60; i++) log.Add(new LogLine { tick = NowTick - (60 - i) * Hour, text = $"Tale {i}: {new string('x', 90)}", told = true });
        log.Insert(0, new LogLine { tick = NowTick - 4 * Day, text = "Ages ago", told = true });
        string full = Told();
        Check(full.Length < 1300 && full.Contains("Tale 59") && !full.Contains("Tale 40"), $"it stays short and starts with the newest ({full.Length} characters)");
        log.RemoveRange(1, log.Count - 1);
        chronicle[0].text = new string('x', 1500);
        Check(Told() == "", "and what is long past, or a whole history, stays out: " + Told());

        foreach (var letter in LetterList.ToList()) Find.LetterStack.RemoveLetter(letter);
        foreach (var each in archive) Find.Archive.Add(each);
        log.Clear();
        log.AddRange(logBefore);
        chronicle.Clear();
        chronicle.AddRange(chronicleBefore);
        PlanList.Clear();
        PlanList.AddRange(plansBefore);
        yield return Frames(5);
    }
}
#endif
