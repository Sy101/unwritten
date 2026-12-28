#if DEBUG
namespace Unwritten;

public partial class SelfTest
{
    private static IEnumerable RicherChoices()
    {
        var home = Find.FactionManager.AllFactionsVisible.First(faction => !faction.IsPlayer && faction.HasName && faction.def.humanlikeFaction && faction.CanEverGiveGoodwillRewards && faction.PlayerGoodwill < 80);
        CellFinder.TryFindRandomEdgeCellWith(cell => cell.Standable(Map) && !cell.Fogged(Map) && Map.reachability.CanReachColony(cell), Map, 0, out var edge);
        Pawn Prisoner(string name, bool atEdge = false)
        {
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Pirate, home, forceGenerateNewPawn: true, fixedBiologicalAge: 30, canGeneratePawnRelations: false));
            pawn.Name = new NameTriple(name, name, "Smith");
            GenSpawn.Spawn(pawn, atEdge ? edge : CellFinder.RandomClosewalkCellNear(edge, Map, 12, cell => cell.DistanceToEdge(Map) > 4), Map);
            pawn.health.RemoveAllHediffs();
            pawn.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
            return pawn;
        }
        string Hand(Pawn pawn) => $$"""{"do":"hand_over","who":"#{{pawn.thingIDNumber}}"}""";
        string Take(int amount) => $$"""{"do":"take_items","name":"silver","amount":{{amount}}}""";
        string Give(int amount) => $$"""{"do":"items","name":"silver","amount":{{amount}}}""";
        string Option(string label, string steps = "", string needs = "") => $$"""{"label":"{{label}}","if_not":"","needs":"{{needs}}","steps":[{{steps}}]}""";
        string Ask(string title, params string[] options) => $$"""{"do":"letter","title":"{{title}}","text":"What now?","choices":[{{string.Join(",", options)}}]}""";
        string Problems(string steps, JsonArray read = null)
        {
            var check = new Check(null, Map) { At = "test" };
            Steps.CheckList(read ?? Json.Array($"[{steps}]"), check);
            return string.Join("; ", check.Errors);
        }
        string Deal(string first, string last = "", string needs = "", string lastNeeds = "") => Problems(Ask("Deal", Option("Yes", first, needs), Option("No", last, lastNeeds)));
        void Refused(string problems, string because, string what) => Check(problems.Contains(because), $"{what}: {problems}");

        Say(Answer("[]"));
        StartTalk(); // Before there is a prisoner, because the clock runs until the report is written.
        var captive = Prisoner("Raywolfen");
        var named = Json.Array("[" + Ask("Deal", Option("Yes", """{"do":"hand_over","who":"Raywolfen"}"""), Option("No")) + "]");
        Check(Problems("", named) == "" && named.ToJsonString().Contains($"\"#{captive.thingIDNumber}\""), "a prisoner can be the price of a choice: " + Problems("", named));
        string service = Set.service;
        Set.service = "local";
        Check(Deal("""{"do":"hand_over","who":"Raywolfen"}""") == "", "for a local model too, letting somebody go is a real choice");
        Refused(Deal(TakeStep("silver", 1) + """,{"do":"hand_over","who":"Raywolfen"}"""), "give the colony nothing", "but not paying for it as well");
        Set.service = service;
        Refused(Problems(Hand(captive)), "only allowed inside a choice", "but not without the player's consent");
        Refused(Deal($$"""{"do":"chance","percent":50,"steps":[{{Hand(captive)}}]}"""), "see the price", "nor by chance");
        Refused(Deal("""{"do":"hand_over","who":"random"}"""), "by name", "nor a random one");
        Refused(Deal(Hand(OurPeople.First())), "is not a prisoner", "nor a colonist");
        Refused(Deal("", Hand(captive)), "last choice must be free", "nor in the last choice");
        var quest = Quest.MakeRaw();
        Find.QuestManager.Add(quest);
        QuestUtility.AddQuestTag(captive, $"Quest{quest.id}.prisoner");
        Refused(Deal(Hand(captive)), "a quest is about them", "nor somebody a quest is about");
        Find.QuestManager.Remove(quest);
        Check(Deal(Hand(captive)) == "", "once the quest is gone, they can be: " + Deal(Hand(captive)));

        int limit = (int)Steps.GiftLimit(Map);
        Check(Deal($"{Give(limit + 900)},{Take(1000)}") == "", "what is paid makes room for a bigger gift: " + Deal($"{Give(limit + 900)},{Take(1000)}"));
        Refused(Deal($"{Take(1000)},{Give(limit + 1100)}"), "gifts in this event", "but only as much as is paid");
        Refused(Problems(Ask("Deal", Option("Pay", Take(1000)), Option("Free", Give(limit + 100)), Option("No"))), "gifts in this event", "and not in another choice");
        Refused(Problems($"{Give(limit - 50)},{Ask("Deal", Option("Pay", $"{Take(1000)},{Give(1100)}"), Option("No"))}"), "gifts in this event", "nor for what came before the letter");
        Refused(Deal($"{Take(1000)},{Give(10)},{Ask("More", Option("Free", Give(limit + 100)), Option("No"))}"), "gifts in this event", "nor in a later letter");
        var rifle = DefDatabase<ThingDef>.GetNamed("Gun_AssaultRifle");
        var looted = Enumerable.Range(0, 5).Select(_ => PlaceNear(rifle, 1, OurPeople.First().Position, Map)).ToList();
        foreach (var gun in looted) gun.HitPoints = gun.MaxHitPoints / 4;
        Refused(Deal($$"""{"do":"take_items","name":"Gun_AssaultRifle","amount":5},{{Give(limit + (int)rifle.BaseMarketValue)}}"""), "gifts in this event", "five worn rifles don't buy what one new one is worth");
        foreach (var gun in looted) gun.Destroy();
        string either = $$"""{{Take(1000)}},{"do":"chance","percent":50,"steps":[{{Give(900)}}],"otherwise":[{{Give(900)}}]}""";
        Check(Deal($"{either},{Give(limit)}") == "", "of two outcomes only one uses the price up: " + Deal($"{either},{Give(limit)}"));
        Refused(Deal($"{either},{Give(limit + 200)}"), "gifts in this event", "but one does");
        Check(Deal($"{Hand(captive)},{Give(limit + 250)}") == "", "a prisoner makes room for a little more: " + Deal($"{Hand(captive)},{Give(limit + 250)}"));
        Refused(Deal($"{Hand(captive)},{Hand(captive)},{Give(limit + 350)}"), "gifts in this event", "but not twice for the same one");

        var skilled = Json.Array("[" + Ask("Deal", Option("Operate", Give(5), "medicine: 15"), Option("No")) + "]");
        Check(Problems("", skilled) == "" && skilled.ToJsonString().Contains("\"Medicine 15\""), "a choice can need a skill: " + skilled.ToJsonString());
        foreach (string wrong in (string[])["Medicine", "Flying 5", "Medicine 0", "Medicine 21", "Medicine 100"]) Refused(Deal(Give(5), "", wrong), "must be a skill and a level", $"\"{wrong}\" is refused");
        Refused(Deal(Give(5), "", "", "Medicine 1"), "last choice must be free", "the last choice needs no skill");

        ChoiceLetter_Story Open(string title, params string[] options)
        {
            Steps.RunList([JsonNode.Parse(Ask(title, options))], new Scene(Master, Map, new Planned { title = title }));
            return (ChoiceLetter_Story)Letter(title);
        }
        var before = OurPeople.Where(pawn => pawn.skills != null).ToDictionary(pawn => pawn, pawn => pawn.skills.GetSkill(SkillDefOf.Medicine).levelInt);
        foreach (var pawn in before.Keys) pawn.skills.GetSkill(SkillDefOf.Medicine).Level = 0;
        var surgeon = before.Keys.First(pawn => !pawn.Downed && !pawn.skills.GetSkill(SkillDefOf.Medicine).TotallyDisabled);
        var operate = Open("Operation", Option("Operate", Give(5), "Medicine 15"), Option("No"));
        DiaOption First(ChoiceLetter letter) => letter.Choices.First();
        Check(First(operate).disabled && First(operate).disabledReason.Contains("15"), "without a surgeon it can't be picked: " + First(operate).disabledReason);
        surgeon.skills.GetSkill(SkillDefOf.Medicine).Level = 20;
        Check(!First(operate).disabled, "with one it can");
        surgeon.health.AddHediff(HediffDefOf.Anesthetic);
        Check(surgeon.Downed && First(operate).disabled, "a surgeon who is down is no help");
        surgeon.health.RemoveHediff(surgeon.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.Anesthetic));
        foreach (var (pawn, level) in before) pawn.skills.GetSkill(SkillDefOf.Medicine).Level = level;
        Find.LetterStack.RemoveLetter(operate);

        int far = NowTick + GenDate.TicksPerDay;
        void Plan(string title, string steps) => PlanList.Add(new Planned { id = -8, title = title, tick = far, giveUpTick = far, steps = $"[{steps}]" });
        string Coming(string title) => Master.Plans.FirstOrDefault(item => item.title.English == title)?.steps ?? "";
        var ransom = Open("Ransom", Option("Agree", $$"""{{Hand(captive)}},{"do":"delay","hours":20},{{Give(7)}},{"do":"letter","title":"Thanks","text":"Raywolfen is home."}"""), Option("No"));
        Open("Rival offer", Option("Agree", $"{Hand(captive)},{Give(50)}"), Option("Wait", Give(1)), Option("No"));
        Plan("Song", """{"do":"letter","title":"A song","text":"Raywolfen sings."}""");
        Check(OptionText(First(ransom)).Contains("hand over Raywolfen") && !First(ransom).disabled, "the price is on the choice: " + OptionText(First(ransom)));
        captive.health.AddHediff(HediffDefOf.Anesthetic);
        Check(First(ransom).disabled, "a prisoner who can't walk can't be handed over: " + First(ransom).disabledReason);
        captive.health.RemoveHediff(captive.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.Anesthetic));
        int goodwill = home.PlayerGoodwill;
        bool thinking = Master.Thinking;
        First(ransom).action();
        string after = Coming("Ransom");
        Check(captive is { Spawned: true, guest.Released: true } && !after.Contains("hand_over") && after.Contains("\"items\"") && after.Contains("Raywolfen is home"), "the prisoner is let go, and the rest of the deal comes: " + after);
        Check(Letter("Ransom") == null && !Master.Decisions.Any(line => line.text.Contains("Ransom\" was withdrawn")), "the letter counts as answered, not as withdrawn");
        Check(Coming("Song") == "" && !((ChoiceLetter_Story)Letter("Rival offer")).choices.Contains("Agree"), "other plans about them are withdrawn, and nobody can be handed over twice");
        while (Master.Thinking) yield return 0;
        Check(thinking && Master.Problem == null && Coming("Ransom").Contains("Raywolfen is home"), $"also after a plan the AI was thinking about at that moment: {thinking}, {Master.Problem}");
        for (int i = 0; i < 40 && captive.Spawned; i++) yield return Ticks(100);
        Check(!captive.Spawned && !captive.Dead && home.PlayerGoodwill >= goodwill + 10, $"they walk off the map, and their faction likes it: {captive.Position}, goodwill {goodwill} to {home.PlayerGoodwill}");
        Check(Coming("Ransom").Contains("Raywolfen is home"), "what was agreed about them still stands then");

        var close = Prisoner("Dorothea", atEdge: true);
        bool fit = !PawnBanishUtility.WouldBeLeftToDie(close, Map.Tile); // On a cold map the game takes them for dead, and nobody is glad.
        First(Open("At the border", Option("Agree", $"{Hand(close)},{Give(7)}"), Option("No"))).action();
        bool glad = OurPeople.Any(pawn => pawn.needs?.mood?.thoughts.memories.Memories.Any(memory => memory.def == ThoughtDefOf.ReleasedHealthyPrisoner && memory.otherPawn == close) == true);
        Check(!close.Spawned && glad == fit && Coming("At the border").Contains("\"items\"") && !Master.Decisions.Any(line => line.text.Contains("At the border")), $"somebody who stands at the edge is gone at once, and nothing breaks: spawned {close.Spawned}, glad {glad}, fit to travel {fit}, {Master.Decisions.LastOrDefault()?.text}");

        var doomed = Prisoner("Beatrix");
        string[] ways = [Option("Agree", $"{Hand(doomed)},{Give(50)}"), Option("Work", Give(1)), Option("No")];
        var three = Open("Three ways", ways);
        Open("Two ways", ways[0], ways[2]);
        Plan("Planned", Ask("Later", ways));
        Plan("Inside", Ask("Outer", Option("Listen", Ask("Inner", ways)), Option("No")));
        var early = First(three);
        doomed.Kill(null);
        Check(Letter("Two ways") == null && ((List<string>)[three.choices, Coming("Planned"), Coming("Inside")]).All(text => text.Contains("Work") && !text.Contains("Agree") && !text.Contains("50")), $"when the prisoner dies, the choice goes with its reward, wherever it is: {three.choices} {Coming("Planned")} {Coming("Inside")}");
        int Rewards() => Master.Plans.Count(item => item.title.English == "Three ways");
        early.action();
        Check(Rewards() == 0, "also if the letter was open all along");

        var convert = Prisoner("Cornelius");
        var tempting = Open("Tempting", Option("Agree", $"{Hand(convert)},{Give(50)}"), Option("No"));
        early = First(tempting);
        RecruitUtility.Recruit(convert, Faction.OfPlayer);
        early.action();
        Check(!early.disabled && First(tempting).disabled && Letter("Tempting") != null && Coming("Tempting") == "" && convert.IsFreeColonist, "somebody who has joined the colony is no price any more");

        Find.WindowStack.TryRemove(typeof(Dialog_NodeTreeWithFactionInfo), false);
        string[] ours = ["Ransom", "At the border", "Rival offer", "Three ways", "Tempting"];
        foreach (string title in ours) if (Letter(title) is { } letter) Find.LetterStack.RemoveLetter(letter);
        PlanList.RemoveAll(item => item.id == -8 || ours.Contains(item.title.English));
        convert.Destroy();
        doomed.Corpse?.Destroy();
    }
}
#endif
