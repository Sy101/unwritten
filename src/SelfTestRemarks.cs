#if DEBUG
using HarmonyLib;

namespace Unwritten;

public partial class SelfTest
{
    private static IEnumerable ShortRemarks()
    {
        PlanList.Clear();
        Master.Fights.All.ToList().ForEach(fight => fight.lastDanger = -GenDate.TicksPerDay);
        var conditions = Map.gameConditionManager.ActiveConditions.Concat(Find.World.gameConditionManager.ActiveConditions).ToList();
        foreach (var condition in conditions) condition.End();
        var live = (List<Message>)AccessTools.Field(typeof(Messages), "liveMessages").GetValue(null);
        var one = OurPeople.First(pawn => pawn.IsFreeNonSlaveColonist && !pawn.IsQuestLodger());
        void Healthy()
        {
            foreach (var pawn in OurPeople)
            {
                pawn.health.hediffSet.hediffs.Where(hediff => hediff.def.makesSickThought || hediff.Bleeding).ToList().ForEach(pawn.health.RemoveHediff);
                if (pawn.needs.mood != null) Mood(pawn, 0.9f);
                Recover(pawn);
            }
        }
        void Cut() => one.TakeDamage(new DamageInfo(DamageDefOf.Cut, 6, 999, hitPart: one.RaceProps.body.corePart));
        void FallIll() => HealthUtility.AdjustSeverity(one, HediffDef.Named("Flu"), 0.5f);
        static string Remark(string when, string text) => new JsonObject { ["when"] = when, ["text"] = text }.ToJsonString();
        static void Plan(params string[] remarks) => Say(Answer("[]", $",\"remarks\":[{string.Join(",", remarks)}]"));
        string Told() => string.Join(" | ", live.Select(message => message.text));
        string Left() => Commas(Master.Remarks.Waiting.Keys);
        void NoneLately() => SetField("last", Master.Remarks, NowTick - GenDate.TicksPerDay);

        Healthy();
        FallIll();
        int asked = Asked;
        const string Mess = "Somebody is making a mess on the floor.";
        Plan(Remark("hurt", Mess), Remark("hurt", "A second one for the same thing."), Remark("sick", "A cough. How charming."), Remark("food_low", "Food for 2 days."), Remark("mood_low", $"Poor {one.LabelShort}."),
            Remark("idle", new string('x', 121)), Remark("raid", "They come."), """{"when":"quiet","text":7}""", "\"quiet\"");
        yield return PlanRound();
        Check(Asked == asked + 1 && Master.Problem == null && Left() == "hurt" && Master.Remarks.Waiting["hurt"] == Mess, $"only remarks that can be true are kept, not even bad ones cost a correction, and what is so already needs none: {Left()}, {Asked - asked} requests, {Master.Problem}");
        Check(LastArguments.Contains("- remarks: ") && LastArguments.Contains("survived"), "the AI is asked for them with the plan");
        NoneLately();
        var fights = (List<Fight>)Master.Fights.All;
        var fight = new Fight { mapId = Map.uniqueID, home = true, start = NowTick, lastDanger = NowTick };
        fights.Add(fight);
        live.Clear();
        Cut();
        yield return Ticks(251);
        Check(live.All(message => !message.text.Contains(Mess)) && Left() == "hurt", "nothing is said during a fight: " + Told());
        fights.Remove(fight);
        one.health.hediffSet.hediffs.Where(hediff => hediff.Bleeding).ToList().ForEach(one.health.RemoveHediff);
        yield return Ticks(251);
        Check(live.All(message => !message.text.Contains(Mess)), "nor when it is no longer true: " + Told());
        Cut();
        yield return Ticks(251);
        string line = $"{Find.Storyteller.def.LabelCap}: {Mess}";
        Check(live.Any(message => message.text == line) && LastDecision == line && Left() == "", $"once somebody bleeds, it is said, and can be read again in the Story tab: {Told()} / {LastDecision}");
        Check(Find.Archive.ArchivablesListForReading.All(item => !$"{item.ArchivedLabel} {item.ArchivedTooltip}".Contains(Mess)), "it is no letter, and other mods don't take it for news");
        CloseWindow<Dialog_NamePlayerFactionAndSettlement>();
        for (int i = 0; i < 30; i++) yield return 0;
        ScreenshotTaker.TakeNonSteamShot("remark");
        yield return Frames(20);
        yield return StoryShot("story-remark");

        Healthy();
        const string Pale = "Somebody looks rather green today.";
        Plan(Remark("sick", Pale), Remark("survived", "All still standing."));
        yield return PlanRound();
        Check(LastReport.Contains($"--- YOUR LAST REMARKS ---\n{Mess}\n"), "the AI reads what it said last, so that it doesn't repeat itself");
        FallIll();
        yield return Ticks(1000);
        Check(Left() == "sick, survived", "the next one waits for some hours: " + Left());
        GameDataSaveLoader.SaveGame("unwritten-remarks");
        yield return Load("unwritten-remarks");
        one = SameOne(one);
        Check(Left() == "sick, survived" && Master.Remarks.Said.SequenceEqual([Mess]), "they survive saving and loading: " + Left());
        NoneLately();
        Healthy();
        FallIll();
        live.Clear();
        yield return Ticks(251);
        Check(live.Any(message => message.text.EndsWith(Pale)) && Left() == "survived", $"then it comes, if it is still so: {Told()}");
        ((List<Fight>)Master.Fights.All).Add(fight = new Fight { mapId = Map.uniqueID, home = true, over = true, start = NowTick, lastDanger = NowTick });
        NoneLately();
        yield return Ticks(251);
        Check(Left() == "" && live.Any(message => message.text.EndsWith("All still standing.")), "a fight without a loss has its own: " + Told());
        ((List<Fight>)Master.Fights.All).Remove(fight);

        Healthy();
        const string Quiet = "Quiet. I could get used to this.";
        Plan(Remark("quiet", Quiet), Remark("mood_low", "Somebody is about to snap."));
        yield return PlanRound();
        NoneLately();
        SetField("since", Master.Remarks, NowTick - GenDate.TicksPerDay);
        var told = Master.Log.Where(entry => entry.told).ToList();
        PlaceNear(ThingDefOf.MealSurvivalPack, 100, one.Position, Map);
        told.ForEach(entry => entry.told = false);
        Master.Record("Something happened", told: true);
        yield return Ticks(251);
        Check(Left() == "quiet, mood_low", "a day with news is not quiet: " + Told());
        Master.Log.Where(entry => entry.told).ToList().ForEach(entry => entry.told = false);
        Healthy();
        yield return Ticks(251);
        told.ForEach(entry => entry.told = true);
        Check(Left() == "mood_low" && live.Any(message => message.text.EndsWith(Quiet)), $"one without is: {Left()} / {Told()}");
        yield return QuietPlan();
        Check(Left() == "", "the next plan drops what did not fit: " + Left());

        Check(!LastArguments.Contains("Open quests belong"), "the AI is not asked to remind of quests");
        (Set.remarks, Set.remindOfQuests) = (false, true);
        yield return QuietPlan();
        Check(LastArguments.Contains("Open quests belong"), "until the player switches it on");
        Check(!LastArguments.Contains("remarks") && !LastReport.Contains("REMARKS"), "switched off, the AI hears nothing of them");
        (Set.remarks, Set.remindOfQuests) = (true, false);
        Healthy();
    }
}
#endif
