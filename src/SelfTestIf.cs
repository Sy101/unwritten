#if DEBUG
namespace Unwritten;

public partial class SelfTest
{
    private static IEnumerable IfAndWait()
    {
        List<Planned> Plans() => PlanList;
        Plans().Clear();
        var scan = new Scan();
        while (!scan.Tick()) yield return 0;

        string Problems(string steps, params int[] others)
        {
            var check = new Check(scan, Map) { At = "test", Rares = [.. others.Select(hours => (Rare.BigThreat, NowTick + Steps.Hours(hours)))] };
            Steps.CheckList(JsonNode.Parse(steps).AsArray(), check);
            return string.Join("; ", check.Errors);
        }
        static string Tale(string title) => $$"""{"do":"letter","title":"{{title}}","text":"It happened."}""";
        static string If(string ask, string steps, string otherwise = "") => $$"""{"do":"if",{{ask}},"steps":[{{steps}}],"otherwise":[{{otherwise}}]}""";
        const string Raid = """{"do":"event","name":"RaidEnemy"}""", Never = "\"is\":\"has\",\"name\":\"Gold\",\"amount\":90000", Long = Never + ",\"hours\":200";
        void Refused(string steps, string part, string what) => Check(Problems($"[{steps}]").Contains(part), $"{what}: {Problems($"[{steps}]")}");
        void Fine(string steps, string what, params int[] others) => Check(Problems($"[{steps}]", others) == "", $"{what}: {Problems($"[{steps}]", others)}");

        Pawn New(PawnKindDef kind, Faction faction)
        {
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, forceGenerateNewPawn: true, fixedBiologicalAge: 30, canGeneratePawnRelations: false));
            GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(OurPeople.First().Position, Map, 8), Map);
            pawn.health.RemoveAllHediffs();
            return pawn;
        }
        Pawn Prisoner()
        {
            var pawn = New(PawnKindDefOf.Pirate, Find.FactionManager.RandomEnemyFaction());
            pawn.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
            return pawn;
        }
        var (rose, wren) = (New(PawnKindDefOf.Colonist, Faction.OfPlayer), Prisoner());
        string Who(string word, Pawn pawn) => $"\"is\":\"{word}\",\"who\":\"#{pawn.thingIDNumber}\"";
        string friend = Colony.Factions.First(faction => faction.CanEverGiveGoodwillRewards && !faction.defeated).Name;

        string bye = Tale("Bye");
        Fine(string.Join(",", If("\"is\":\"calm\"", bye), If("\"is\":\"night\"", "", bye), If(Who("healthy", rose), bye), If(Who("joined", wren) + ",\"hours\":48", bye), If(Who("gone", rose) + ",\"hours\":48", bye),
            If("\"is\":\"built\",\"name\":\"wall\",\"amount\":900,\"hours\":48", bye), If($"\"is\":\"goodwill\",\"name\":\"{friend}\",\"amount\":100,\"hours\":48", bye), If(Never + ",\"hours\":100", bye)), "every condition passes the check");
        Refused(If("\"is\":\"happy\"", bye), "must be healthy", "an unknown condition is refused");
        Refused(If("\"is\":\"healthy\"", bye), "needs who", "one without a person too");
        Refused(If("\"is\":\"gone\",\"who\":\"random\"", bye), "needs who", "and one about anybody");
        Refused(If("\"is\":\"joined\",\"who\":\"Nobody McNo\"", bye), "nobody is called", "somebody who doesn't exist can't join");
        Refused(If("\"is\":\"has\",\"name\":\"Unobtainium\"", bye), "is not an item", "nor can anyone have what doesn't exist");
        Refused(If("\"is\":\"built\",\"name\":\"Steel\"", bye), "is not a building", "or build it");
        Refused(If($"\"is\":\"goodwill\",\"name\":\"{PermanentEnemy().Name}\"", bye), "never changes its mind", "goodwill needs somebody who has it");
        Refused(If(Never + ",\"hours\":500", bye), "hours must be from 1 to 240", "the wait has a limit");
        Refused(If(Never, ""), "needs steps", "an if without steps does nothing");
        Refused(If(Who("healthy", rose) + ",\"hours\":48", bye), "is already true", "what is already true needs no waiting");
        Refused(If(Never, """{"do":"take_items","name":"steel","amount":5}"""), "only allowed inside a choice", "no hidden price inside if");
        Refused(If(Never, """{"do":"letter","title":"A","text":"B","choices":[{"label":"C","steps":[]},{"label":"D","steps":[]}]}""") + "," + bye, "an if that can end in a letter", "a question inside an if comes last");
        Refused("""{"do":"letter","title":"A","text":"B","choices":[{"label":"C","steps":[""" + If(Never, """{"do":"take_items","name":"steel","amount":5}""") + """]},{"label":"D","steps":[]}]}""", "see the price", "nor inside a choice");

        int gap = Conversation.Hours(GameMaster.Gap(Rare.BigThreat));
        Check(Problems($"[{If(Long, Raid)}]", 100).Contains("too close") && Problems($"[{If(Long, Raid)}]", 200 + gap - 1).Contains("too close"), "a raid that can come at any time keeps its distance all the time");
        Fine(If(Long, Raid), "but not longer", 200 + gap + 1);
        Fine(If(Long, "", Raid), "one that comes when the time is up only keeps it then", 200 - gap - 1);
        Check(Problems($"[{If(Long, "", Raid)}]", 199).Contains("too close"), "and does keep it");
        Check(Problems($$"""[{"do":"chance","percent":50,"steps":[{"do":"delay","hours":200}]},{{Raid}}]""", 100).Contains("too close"), "the same goes for the middle of a chance with a long delay");
        Refused(If(Long, Raid) + "," + Raid, "too close", "what follows counts what the if may have sent");
        Refused(Raid + "," + If(Long, Raid), "too close", "and the other way around");
        Fine(Raid + "," + If(Long, "", Raid), "while the end of a long wait is far enough");
        Fine(If(Long, Raid, Raid), "either one or the other is one threat");
        bool Gapless(string steps, int first)
        {
            int from = 0, to = 0;
            var ticks = Steps.RareTicks(Json.Array(steps), ref from, ref to).Select(rare => rare.tick).Order().ToList();
            return ticks[0] == first && ticks[^1] == Steps.Hours(200) && ticks.Zip(ticks.Skip(1)).All(pair => pair.Second - pair.First <= GenDate.TicksPerDay);
        }
        string running = $"[{If(Never + $",\"hours\":200,\"until\":{Steps.Hours(200)}", Raid)}]";
        Check(Gapless($"[{If(Long, Raid)}]", 0) && Gapless(running, 0) && Gapless($"[{If(Long, "", Raid)}]", Steps.Hours(200)), "a planned one keeps others away all that time, also while it waits");

        Plans().Clear();
        int free = Master.AllowedTick(Map, Rare.BigThreat), start = NowTick;
        Master.Schedule("Late raid", Json.Array($"[{If(Long, "", Raid)}]"), start);
        Check(Master.AllowedTick(Map, Rare.BigThreat) == free, $"a raid at the end of a long wait leaves room before it: {free - start}, {Master.AllowedTick(Map, Rare.BigThreat) - start}");
        Master.Schedule("Raid at any time", Json.Array($"[{If(Long, Raid)}]"), start);
        Check(Master.AllowedTick(Map, Rare.BigThreat) == start + Steps.Hours(200) + GameMaster.Gap(Rare.BigThreat), $"one that can come at any time leaves none: {Master.AllowedTick(Map, Rare.BigThreat) - start}");
        Plans().Clear();
        Refused(If(Never + ",\"hours\":240", bye) + "," + If(Never + ",\"hours\":240", bye), "still be waiting in 15 days", "waits don't add up to weeks");
        Refused(If(Long + ",\"goal\":\"wait\"", "", bye), "needs both steps and otherwise", "a goal has two endings");

        string later = Catalog.Events.First(def => def.TargetAllowed(Map) && !scan.Has(def) && !Catalog.IsBigThreat(def)).defName, rare = $$"""{"do":"event","name":"{{later}}"}""";
        Fine(If(Long, rare) + "," + rare, "what may come later need not be possible now");
        Fine(If(Never, rare), "nor what the colony is not ready for yet");
        Refused(If(Never, "", rare), "can happen now", "but what comes at once does");
        int most = (int)(Steps.GiftLimit(Map) * 0.8f / ThingDefOf.Silver.BaseMarketValue);
        string gift = $$"""{"do":"items","name":"Silver","amount":{{most}}}""";
        Fine(If(Never, gift, gift), "gifts in the two branches don't add up");
        Refused(If(Never, gift) + "," + gift, "gifts in this event", "but with what follows they do");

        JsonObject Step(string json) => JsonNode.Parse(json).AsObject();
        string summary = Steps.Summary(Json.Array($"[{If(Long, Raid, bye)},{If("\"is\":\"calm\"", bye)}]"));
        Check(summary == "wait up to 200h for has Gold x90000 [event RaidEnemy] otherwise [letter \"Bye\"], if calm [letter \"Bye\"]", "the AI reads what it planned: " + summary);
        Check(Steps.DoNothing([Step(If(Long, "", """{"do":"delay","hours":3}"""))]) && !Steps.DoNothing([Step(If(Long, "", bye))]) && Steps.OnlyTells([Step(If(Long, bye))]) && !Steps.OnlyTells([Step(If(Long, Raid))])
            && Steps.Swayed([Step(If(Long, "", $$"""{"do":"goodwill","name":"{{friend}}","amount":5}"""))]).Single() == friend, "what looks into a chance looks into an if");
        Check(Steps.Repeats(Json.Array($"[{Raid}]"), 0, Steps.Times(Json.Array($"[{If(Long, "")},{Raid}]"), 0).ToList()).Count == 0, "nobody knows when an event behind a wait comes, so another one is no repeat");

        int now = NowTick;
        var deadline = Steps.Hours(5);
        string steelAsk = $"\"is\":\"has\",\"name\":\"Uranium\",\"amount\":{Colony.Stock(Map, ThingDefOf.Uranium).Sum(thing => thing.stackCount) + 20},\"hours\":5,\"goal\":\"20 uranium for #{rose.thingIDNumber}\"";
        Master.Schedule("Ready", Json.Array($"[{If(steelAsk, Tale("They thank you"), Tale("They are angry"))},{Tale("The talk is over")}]"), now).why = "A test of will.";
        Master.Schedule("Too late", Json.Array($"[{If(Never + ",\"hours\":5", Tale("Rich"), Tale("Time is up"))}]"), now);
        Master.Schedule("At once", Json.Array($"[{If(Never, Tale("Rich at once"), Tale("Poor at once"))},{If(Who("healthy", rose), Tale("Rose is well"))}]"), now);
        var ids = Plans().Select(item => item.id).ToList();
        yield return Ticks(120);
        Check(Letter("Poor at once") != null && Letter("Rose is well") != null && Letter("Rich at once") == null, "without hours it is asked once");
        Check(Plans().Select(item => item.id).Order().SequenceEqual(ids.Take(2).Order()) && Letter("The talk is over") == null, "two can wait at once with their ids, and what follows waits too: " + string.Join(", ", Plans().Select(item => item.title)));
        Check(!Master.Decisions.Any(line => line.text.Contains("A test of will.")), "the reason isn't told before it is over");
        var alert = new Alert_Goal();
        Check(alert.GetReport().active && alert.GetLabel().StartsWith($"20 uranium for {rose.LabelShort} (") && !alert.GetLabel().Contains('\n') && !alert.GetLabel().Contains('#'), "the goal is an alert with the time left, and one without a goal is silent: " + alert.GetLabel());
        int until = Steps.WaitsUntil(Plans()[0]) ?? 0;

        GameDataSaveLoader.SaveGame("unwritten-if");
        yield return Load("unwritten-if");
        Check(Plans().Count == 2 && Steps.WaitsUntil(Plans()[0]) == until && new Alert_Goal().GetReport().active, $"both waits survive saving and loading, with the same deadline: {Plans().Count}, {until}");
        PlaceNear(ThingDefOf.Uranium, 20, OurPeople.First().Position, Map);
        yield return Ticks(GenDate.TicksPerHour + 200);
        Check(Letter("They thank you") != null && Letter("The talk is over") != null && Letter("They are angry") == null && !new Alert_Goal().GetReport().active, "once it is true, its steps run and then the rest, and the alert is gone");
        Check(Master.Decisions.Any(line => line.text.Contains("A test of will.")) && Master.Log.Any(line => line.text.StartsWith("\"Ready\" asked for") && line.text.EndsWith("it was true")), "then the reason is told, and the AI learns how it went");
        while (NowTick < until - 60) yield return Ticks(60);
        bool early = Letter("Time is up") != null;
        yield return Ticks(240);
        Check(!early && Letter("Time is up") != null && Letter("Rich") == null && Plans().Count == 0, $"the other branch comes when the time is up, not before: {early}, {string.Join(", ", Plans().Select(item => item.steps))}");

        for (int i = 0; i < 6; i++) Master.Schedule("Wait " + i, Json.Array($"[{If(Long, bye)}]"), NowTick);
        yield return Ticks(120);
        int first = Plans()[0].id;
        string more = $$"""[{"title":"One more","in_hours":5,"steps":[{{bye}}]}]""";
        Say(Answer(more));
        Say(Answer(more, $$""","cancel":[{{first}}]"""));
        yield return PlanRound();
        Check(LastReport.Contains("too many events are already waiting") && Plans().All(item => item.id != first) && Plans().Any(item => item.title.English == "One more"), $"what waits counts as a waiting event, and can be cancelled: {Master.Problem}");
        Plans().Clear();

        foreach (var pawn in new[] { rose, wren }.Select(pawn => Colony.Person("#" + pawn.thingIDNumber))) pawn?.Destroy(); // Hours have passed, so anything may have happened to them.
        (var jade, wren) = (New(PawnKindDefOf.Colonist, Faction.OfPlayer), Prisoner());
        string About(Pawn pawn, string title) => $$"""{"do":"letter","title":"{{title}}","text":"This is about #{{pawn.thingIDNumber}}."}""";
        foreach (var (title, ask, who) in new[] { ("Mourning", "gone", jade), ("Recovery", "healthy", jade), ("Joining", "joined", wren) })
            Master.Schedule(title, Json.Array($"[{If(Who(ask, who) + ",\"hours\":3,\"goal\":\"wait\"", About(who, title + " yes"), About(who, title + " no") + "," + gift)}]"), NowTick);
        Master.Schedule("Only recovery", Json.Array($"[{If(Who("healthy", jade) + ",\"hours\":3", About(jade, "She is well"), About(jade, "She is weak"))}]"), NowTick);
        Master.Schedule("Other", Json.Array($"[{If(Long + $",\"goal\":\"Gold for #{jade.thingIDNumber}\"", About(jade, "Other yes") + "," + gift, About(jade, "Other no"))}]"), NowTick + 60_000);
        jade.health.AddHediff(HediffDefOf.Anesthetic);
        yield return Ticks(120);
        jade.Kill(null);
        string StepsOf(string title) => Plans().FirstOrDefault(item => item.title.English == title)?.steps ?? "";
        Check(StepsOf("Mourning").Contains("Mourning yes") && !StepsOf("Mourning").Contains("Mourning no") && StepsOf("Mourning").Contains("goal"), "what waits for a death stays, without the branch that can't happen any more: " + StepsOf("Mourning"));
        Check(!StepsOf("Recovery").Contains("" + jade.thingIDNumber + ".") && StepsOf("Recovery").Contains("Silver") && !StepsOf("Recovery").Contains("goal"), "nobody writes of the recovery of the dead, but what else was to come stays, and is no goal any more: " + StepsOf("Recovery"));
        Check(StepsOf("Only recovery") == "" && Master.Decisions.Any(line => line.text.Contains("\"Only recovery\" was cancelled")), "without anything else it is over, and the player can read that");
        Check(!StepsOf("Other").Contains("" + jade.thingIDNumber) && StepsOf("Other").Contains("Silver"), "in one that asks for something else, only what is about the dead goes: " + StepsOf("Other"));
        var left = Json.Array(Plans().First(item => item.title.English == "Joining").steps);
        Steps.Strip(left, wren);
        Check(left.ToJsonString() is var ending && ending.Contains("Joining no") && ending.Contains("goal") && !ending.Contains("Joining yes"), "somebody who walks away alive still gets the ending in which they don't join: " + ending);
        RecruitUtility.Recruit(wren, Faction.OfPlayer);
        yield return Ticks(GenDate.TicksPerHour + 200);
        Check(Letter("Mourning yes") != null && Letter("Joining yes") != null && Letter("Recovery no") == null, "a death and a recruit are noticed within the hour");
        yield return Ticks(2 * GenDate.TicksPerHour + 200);
        Check(Plans().Count == 1 && StepsOf("Other") != "" && Letter("Recovery no") == null && Letter("Mourning no") == null && Letter("Joining no") == null, "and the rest when the time is up: " + string.Join(", ", Plans().Select(item => item.title)));
        Plans().Clear();

        Steps.RunList(Json.Array($$"""[{"do":"event","name":"UnwrittenTest_Throws","target":"home","if_not":"They turned back."},{{If(Never, "", """{"do":"event","name":"UnwrittenTest_Throws","target":"home","if_not":"They turned back."}""")}}]"""), new Scene(Master, Map, new Planned { title = "Broken if" }));
        Check(LetterList.Count(letter => letter.Label.Resolve() == "Broken if") == 1, "the excuse is told once, also after an if");
        if (!wren.Destroyed) wren.Destroy();
    }
}
#endif
