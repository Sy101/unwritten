#if DEBUG
namespace Unwritten;

public partial class SelfTest
{
    private static IEnumerable CheckedLetters()
    {
        Pawn ann = OurPeople[0], bob = OurPeople[1];
        string a = Text.Clean(ann.LabelShort, 30), b = Text.Clean(bob.LabelShort, 30);
        string wrong = $"{a} has not forgiven {b}.", right = $"{a} and {b} are friends again.";
        static LetterCheck Running() => (LetterCheck)FieldOf("check", Master);
        static void Reply(string texts = "", bool drop = false) => SayRaw($$"""{"texts":[{{texts}}],"drop":{{(drop ? "true" : "false")}}}""");
        static string Better(int number, string text) => $$"""{"number":{{number}},"fact":"f","corrected":"{{text}}"}""";
        static Planned Due(string title, params string[] steps) => Master.Schedule(title, Json.Array($"[{string.Join(",", steps)}]"), NowTick);
        static IEnumerable Answered()
        {
            yield return Ticks(61);
            while (Running() is { } check && FieldOf("asked", check) is Exchange { Reply.IsCompleted: false }) yield return 0;
            yield return Ticks(61);
        }

        PlanList.Clear();
        foreach (string tick in (string[])["nextPlanTick", "coveredUntil"]) SetField(tick, Master, NowTick + 10 * GenDate.TicksPerDay); // A plan in between would take the answers.
        (Set.askFirst, int limit) = (false, Set.callLimit);
        Check(!new Settings().checkLetters, "the check of events is off until the player wants it");
        int asked = Asked;
        Due("Unchecked", LetterStep("Unchecked", wrong));
        yield return Ticks(61);
        Check(Letter("Unchecked") != null && Asked == asked, "without it an event comes at once, and costs nothing");

        Set.checkLetters = true;
        Set.Write();
        Check(SavedSettings().checkLetters, "the choice is saved");
        var log = (List<LogLine>)Master.Log;
        LogLine Old(string text, bool told) => new() { tick = NowTick - 15 * GenDate.TicksPerDay, text = text, told = told };
        log.InsertRange(0, [Old($"Supper: {a} and {b} made up over a stew", told: true), Old($"Secret raid on {a} and {b}", told: false)]);
        int used = Set.CallsUsed;
        Reply(Better(3, right));
        Due("Old sore", AskStep("Old sore", wrong, Choice("Talk"), Choice("Wait"))).why = "A sore spot.";
        yield return Ticks(61);
        Check(Letter("Old sore") == null && InPlans("Old sore") && Running() != null, "an event waits for its check, while the game goes on");
        yield return Answered();
        Check(Asked == asked + 1 && Set.CallsUsed == used + 1 && Letter("Old sore") is ChoiceLetter_Story { Text: var told } && told.Resolve().Contains(right) && !told.Resolve().Contains(wrong), $"then it comes with the mistake corrected, for one request: {Asked - asked}");
        Check(HasAll(LastReport, "made up over a stew", $"1: Old sore\n2: A sore spot.\n3: {wrong}\n4: Talk\n5: Wait", "--- PEOPLE", "--- FACTIONS") && !LastReport.Contains("Secret raid") && !LastReport.Contains("CAN HAPPEN NOW"), "the AI reads every text, and what these people went through long ago, but no secrets");
        SaveText("event-check-request.txt", LastReport);
        Check(Master.Decisions.Any(line => line.text == "\"Old sore\" was corrected before it came."), "the player can see that it was corrected");

        asked = Asked;
        ((ChoiceLetter_Story)Letter("Old sore")).Choices.First().action();
        yield return Ticks(61);
        Check(Asked == asked, "what the player chooses is not checked again");

        Reply(drop: true);
        Due("Pointless", LetterStep("Pointless", wrong));
        yield return Answered();
        Check(Letter("Pointless") == null && !InPlans("Pointless") && Master.Log[^1].text.StartsWith("\"Pointless\" was left out"), "an event that makes no sense any more is left out, and the AI hears of it: " + Master.Log[^1].text);

        asked = Asked;
        ((List<LogLine>)Master.History).Add(new LogLine { tick = NowTick, text = "Greta #987654321 died", awaitsLetter = true });
        Reply(drop: true);
        Due("Greta", LetterStep("Greta", wrong, ",\"tells_of\":[\"Greta #987654321 died\"]"));
        bool onItsWay = Master.AwaitingLetter([]).Count == 0;
        int next = Master.NextPlanTick;
        yield return Answered();
        Check(onItsWay && !InPlans("Greta") && Master.AwaitingLetter([]).Count == 1 && Asked == asked + 1 && Master.NextPlanTick == next, "a big moment whose letter is left out waits for the next plan, which comes no sooner for it");
        NoLetterDue();
        Reply(Better(2, right), drop: true);
        Due("Promised", LetterStep("Promised", wrong)).promised = true;
        yield return Answered();
        Check(Letter("Promised") is StandardLetter { Text: var kept } && kept.Resolve().Contains(right), "what was promised is corrected, but never left out");

        string wealth = ThingDefOf.Silver.defName;
        Reply(drop: true);
        var gift = Due("Gift", LetterStep("Gift", wrong), GiveStep(wealth, 5));
        gift.giveUpTick = NowTick;
        yield return Answered();
        Check(Letter("Gift") != null && LastReport.Contains("can't be dropped") && LastReport.Contains($"\"name\":\"{wealth}\""), "nor is an event in which something happens, and the time for the check doesn't count against it");

        foreach (string broken in (string[])["crash", "nonsense", "half the limit", "no answer in time", "the check is off", "cancelled"])
        {
            asked = Asked;
            if (broken == "crash") Say(null, "crash");
            if (broken == "nonsense") SayRaw($$"""{"texts":[7,{{Better(0, "x")}},{{Better(99, "x")}},{{Better(2, "")}},{{Better(1, new string('x', 61))}},{"number":2}]}""");
            if (broken is "no answer in time" or "the check is off" or "cancelled") Say(null, "hang");
            if (broken == "half the limit") Set.callLimit = 2 * Set.CallsUsed;
            var item = Due("Broken", LetterStep("Broken " + broken, wrong));
            yield return Ticks(61);
            while (Running() != null && Asked == asked) yield return 0;
            bool waited = Letter("Broken " + broken) == null;
            if (broken == "the check is off") Set.checkLetters = false;
            if (broken == "cancelled") PlanList.Remove(item);
            if (broken == "no answer in time") item.tick -= LetterCheck.MaxTicks;
            yield return broken is "crash" or "nonsense" ? Answered() : Ticks(61);
            (Set.callLimit, Set.checkLetters) = (limit, true);
            bool came = Letter("Broken " + broken) is StandardLetter { Text: var text } && text.Resolve().Contains(wrong);
            Check(came == (broken != "cancelled") && waited == (broken != "half the limit") && Asked == asked + (waited ? 1 : 0) && Running() == null, $"{broken}: the event comes as it was written, or not at all if it was cancelled meanwhile: came {came}, waited {waited}, asked {Asked - asked}");
        }

        asked = Asked;
        Reply();
        Reply();
        Due("First", LetterStep("First", wrong));
        Due("Second", LetterStep("Second", wrong), DelayStep(1), LetterStep("An hour later", wrong), DelayStep(20), LetterStep("A day later", wrong));
        yield return Answered();
        bool first = Letter("First") != null && Letter("Second") == null;
        yield return Answered();
        Check(first && Letter("Second") != null && Asked == asked + 2, $"two at once are checked one after the other: {Asked - asked}");
        yield return Ticks(GenDate.TicksPerHour + 61);
        Check(Letter("An hour later") != null && Asked == asked + 2 && PlanTitled("Second") is { textsChecked: false }, "the next part is checked again only if it comes much later");
        PlanList.Clear();

        asked = Asked;
        Due("Not yet", $$"""{"do":"if","is":"gone","who":"{{Colony.Tag(ann)}}","hours":5,"steps":[{{LetterStep("Gone", wrong)}}]}""");
        yield return Ticks(61);
        Due("Later", DelayStep(5), LetterStep("Later", wrong));
        Due("Reached", $$"""{"do":"if","is":"healthy","who":"{{Colony.Tag(ann)}}","hours":5,"goal":"Stay well","steps":[{{LetterStep("Reached", wrong)}}],"otherwise":[{{LetterStep("Missed", wrong)}}]}""");
        yield return Ticks(61);
        Check(Asked == asked && Steps.WaitsUntil(PlanTitled("Not yet")) != null && InPlans("Later") && Letter("Reached") != null, "an event that waits for something is not checked before that, and a goal that was reached counts at once");
        PlanList.Clear();

        Set.askFirst = true;
        Due("Clicked", LetterStep("Clicked", wrong));
        yield return Ticks(61);
        yield return Frames(3);
        Check(Asked == asked && Master.AwaitsClick && Letter("Clicked") == null, "the check waits for a click of its own");
        NoLetterDue();
        Say(Answer());
        Master.PlanNow(byPlayer: true);
        yield return WaitForTalk();
        while (Master.Thinking) yield return 0;
        yield return Ticks(61);
        Check(Asked == ++asked && Master.AwaitsClick && Letter("Clicked") == null, "and doesn't get through on the click for a plan");
        Reply(Better(2, right));
        Master.Click();
        yield return Answered();
        Check(Asked == asked + 1 && !Master.AwaitsClick && Letter("Clicked") is StandardLetter { Text: var sent } && sent.Resolve().Contains(right), "and goes on after it");
        var late = Due("Not clicked", LetterStep("Not clicked", wrong));
        yield return Ticks(61);
        bool waits = Master.AwaitsClick && Letter("Not clicked") == null;
        late.tick -= LetterCheck.MaxTicks;
        yield return Ticks(61);
        Check(waits && Asked == asked + 1 && !Master.AwaitsClick && Letter("Not clicked") != null, "without a click the event comes a few hours later, as it was written");

        (Set.askFirst, Set.checkLetters) = (false, false);
        PlanList.Clear();
        yield return QuietPlan();
    }
}
#endif
