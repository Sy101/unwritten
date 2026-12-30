#if DEBUG
using HarmonyLib;

namespace Unwritten;

public partial class SelfTest
{
    private static IEnumerable LastingChanges()
    {
        var scan = new Scan();
        while (!scan.Tick()) yield return 0;
        var plain = DefDatabase<BackstoryDef>.AllDefs.First(past => past.slot == BackstorySlot.Childhood && past.workDisables == WorkTags.None && past.forcedTraits.NullOrEmpty());
        var ann = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true, fixedBiologicalAge: 30, canGeneratePawnRelations: false, forcedXenotype: ModsConfig.BiotechActive ? XenotypeDefOf.Baseliner : null));
        GenSpawn.Spawn(ann, CellFinder.RandomClosewalkCellNear(OurPeople.First().Position, Map, 8), Map);
        (ann.story.Childhood, ann.story.Adulthood) = (plain, null);
        var traits = ann.story.traits;
        void Become(params (string def, int degree)[] wanted)
        {
            foreach (var old in traits.allTraits.ToList()) traits.RemoveTrait(old);
            foreach (var (def, degree) in wanted) traits.GainTrait(new Trait(TraitDef.Named(def), degree));
            foreach (var skill in ann.skills.skills) skill.passion = Passion.None;
            Master.changed.Clear();
        }
        string Is() => string.Join(", ", traits.allTraits.Select(trait => trait.Label));
        string Change(string action, string name, string more = "", string who = null) => $$"""{"do":"change","who":"{{who ?? "#" + ann.thingIDNumber}}","action":"{{action}}","name":"{{name}}"{{more}},"title":"A new Ann","text":"Something in her changed.","tone":"bad"}""";
        string Problems(string steps)
        {
            var check = new Check(scan, Map) { At = "test" };
            Steps.CheckList(Json.Array($"[{steps}]"), check);
            return string.Join("; ", check.Errors);
        }
        void Refused(string step, string because, string what) => Check(Problems(step) is var problems && problems.Contains(because), $"{what}: {problems}");
        void Run(string step, string title = "A new Ann")
        {
            foreach (var old in LetterList.Where(letter => letter.Label.Resolve() == title).ToList()) Find.LetterStack.RemoveLetter(old);
            var steps = Json.Array($"[{step.Replace("A new Ann", title)}]");
            Steps.CheckList(steps, new Check(scan, Map) { At = "test" });
            Steps.RunList(steps, new Scene(Master, Map, new Planned { title = "Changing" }));
        }

        Become(("Kind", 0));
        Check(Problems(Change("gain trait", "Abrasive")) == "", "a kind person can become abrasive: " + Problems(Change("gain trait", "Abrasive")));
        Run(Change("gain trait", "abrasive"));
        Check(Is() == "abrasive" && Letter("A new Ann") is ChoiceLetter told && told.lookTargets.PrimaryTarget.Thing == ann && Master.Log.Any(line => line.told && line.text.Contains("kind → abrasive")) && told.Text.Resolve().EndsWith($"{ann.LabelShortCap}: kind → abrasive"), $"which replaces the kindness, with a letter that leads to them: {Is()}");
        Refused(Change("skill", "Cooking", ""","amount":2"""), "already changed", "nobody changes twice in 30 days");
        Master.changed[ann.thingIDNumber] -= 29 * GenDate.TicksPerDay;
        Check(Problems("""{"do":"delay","hours":30},""" + Change("skill", "Cooking", ""","amount":2""")) == "", "but a later step may, once they are over");
        Become(("Nerves", 1));
        Run(Change("gain trait", "iron-willed"));
        Check(traits.allTraits is [{ Degree: 2 }], $"a trait with degrees is found by the name of the degree: {Is()}");
        Become(("Nerves", 1));
        Refused(Change("gain trait", "steadfast"), "already is", "what somebody is already, they can't become");
        Refused(Change("gain trait", "steadfst"), "Closest: steadfast", "a misspelled trait gives suggestions");
        Refused(Change("gain trait", ""), "\"name\" must say which trait", "a missing name says which field it belongs in");
        Refused(Change("lose trait", "kind"), "can lose: steadfast", "nobody loses what they don't have");
        Refused(Change("gain trait", "gay"), "nobody can become", "whom somebody loves stays as it is");
        Run(Change("lose trait", "steadfast"));
        Check(traits.allTraits.Count == 0, "a trait can go: " + Is());

        Become(("Nerves", 1), ("SlowLearner", 0));
        Refused(Change("gain trait", "too smart"), "because of: steadfast, slow learner", "one change doesn't replace two traits");
        Become(("Kind", 0), ("Nudist", 0), ("Tough", 0), ("Nimble", 0));
        Refused(Change("gain trait", "night owl"), "already has 4 traits", "there is a limit to how many");
        Check(Problems(Change("gain trait", "abrasive")) == "", "but not for one that replaces another: " + Problems(Change("gain trait", "abrasive")));
        Become();
        Refused(Change("gain trait", "tortured artist"), "without a passion for", "a trait that needs a passion needs it here too");
        ann.skills.GetSkill(SkillDefOf.Shooting).passion = Passion.Minor;
        Refused(Change("gain trait", "brawler"), "with a passion for", "and one that can't stand a passion is refused");
        Become(("Brawler", 0));
        Refused(Change("passion", "Shooting", ""","amount":1"""), "is brawler", "nor can that passion come later");
        Become();
        ann.story.Childhood = DefDatabase<BackstoryDef>.AllDefs.First(past => past.slot == BackstorySlot.Childhood && past.workDisables.HasFlag(WorkTags.Social));
        ann.Notify_DisabledWorkTypesChanged();
        ann.skills.Notify_SkillDisablesChanged();
        Refused(Change("gain trait", "abrasive"), "needs work they can't", "a trait that needs work they don't do is refused");
        Refused(Change("skill", "Social", ""","amount":2"""), "can't do anything with", "and so is a skill they can't use");
        ann.story.Childhood = plain;
        ann.Notify_DisabledWorkTypesChanged();
        ann.skills.Notify_SkillDisablesChanged();
        var idle = new TraitDef { defName = "UnwrittenTest_Idle", disabledWorkTags = WorkTags.AllWork, degreeDatas = [new TraitDegreeData { label = "test idler" }] };
        DefDatabase<TraitDef>.Add(idle);
        Refused(Change("gain trait", "test idler"), "no work at all", "nobody ends up unable to work");
        AccessTools.Method(typeof(DefDatabase<TraitDef>), "Remove").Invoke(null, [idle]);

        var cooking = ann.skills.GetSkill(SkillDefOf.Cooking);
        (cooking.Level, cooking.xpSinceLastLevel) = (12, 12_000);
        Refused(Change("skill", "Cooking", ""","amount":5"""), "from -4 to 4", "skills move by four levels at most");
        Refused(Change("skill", "Cooking"), "from -4 to 4", "and an amount is needed");
        Run(Change("skill", "cooking", ""","amount":-4"""));
        cooking.Learn(1, direct: true);
        Check(cooking.GetLevel(false) == 8, $"a skill goes down and stays there: {cooking.GetLevel(false)}");
        Become();
        cooking.Level = 19;
        Run(Change("skill", "cooking", ""","amount":4"""));
        Check(cooking.GetLevel(false) == 20 && Master.Log.Any(line => line.text.Contains("19 → 20")), $"and up to 20 at most: {cooking.GetLevel(false)}");
        Become();
        Refused(Change("skill", "cooking", ""","amount":1"""), "can't change that way", "from there on nothing is promised");
        Run(Change("passion", "cooking", ""","amount":1"""));
        Check(cooking.passion == Passion.Minor, $"a passion grows by one step: {cooking.passion}");
        Become();
        Refused(Change("passion", "cooking", ""","amount":-1"""), "can't change that way", "and none can't shrink");

        string cook = Change("skill", "cooking", ""","amount":-1"""), kind = Change("gain trait", "kind");
        string Ask(string yes, string no) => $$"""{"do":"letter","title":"Well?","text":"Well?","choices":[{"label":"Yes","steps":[{{yes}}]},{"label":"No","steps":[{{no}}]}]}""";
        Refused($"{cook},{kind}", "only one change", "one change in an event");
        Refused($$"""{{cook}},{"do":"if","is":"night","steps":[{{kind}}]}""", "only one change", "also if the second has a condition");
        Refused($"{cook},{Ask(kind, "")}", "only one change", "also if a choice brings the second");
        Check(Problems(Ask(cook, kind)) == "" && Problems($$"""{"do":"chance","percent":50,"steps":[{{cook}}],"otherwise":[{{kind}}]}""") == "", "but each choice may have its own: " + Problems(Ask(cook, kind)));
        yield return OnlyOnePlanned(cook, Change("gain trait", "kind", who: ann.LabelShort), $"another planned event already changes {Colony.Tag(ann)}");
        string other = OurPeople.Where(pawn => pawn != ann).SelectMany(pawn => DefDatabase<SkillDef>.AllDefs.Select(skill => Change("skill", skill.defName, ""","amount":1""", "#" + pawn.thingIDNumber))).First(step => Problems(step) == "");
        SayPlan([PlanEvent("Ann", 1, cook), PlanEvent("Somebody else", 5, other)]);
        int asked = Asked;
        yield return PlanRound();
        Check(Asked == asked + 1 && InPlans("Ann") && InPlans("Somebody else"), "changes of two people fit into one plan: " + Master.Problem);
        PlanList.Clear();
        Refused(Change("gain trait", "kind", who: "random"), "by name", "it is about somebody the AI chose");
        var prisoner = Colony.People().Find(pawn => pawn.IsPrisonerOfColony);
        if (prisoner != null) Refused(Change("gain trait", "kind", who: "#" + prisoner.thingIDNumber), "own people", "and not about a prisoner");
        Refused(kind.Replace("Something in her changed.", ""), "needs a title and a text", "the player has to be told");
        Refused(Change("destroy", "kind"), "action must be gain trait", "an unknown action says what is possible");
        Check(Steps.Summary(Json.Array($"[{cook}]")).Contains($"change \"A new Ann\" skill cooking #{ann.thingIDNumber} -1"), "the AI reads in its plans what will change: " + Steps.Summary(Json.Array($"[{cook}]")));

        var late = JsonNode.Parse(kind).AsObject();
        late["if_not"] = "She stayed herself.";
        Become(("Kind", 0));
        Steps.RunList([late], new Scene(Master, Map, new Planned { title = "Too late for Ann" }));
        Check(Letter("Too late for Ann") != null && !Master.changed.ContainsKey(ann.thingIDNumber), "what is no longer possible when it runs is told, and doesn't count");

        if (ModsConfig.BiotechActive)
        {
            Become();
            var gene = DefDatabase<GeneDef>.AllDefs.First(def => def.forcedTraits is [{ def: var trait }] && trait.degreeDatas.Count > 1);
            var added = ann.genes.AddGene(gene, xenogene: true);
            string label = traits.allTraits.Single().Label;
            Refused(Change("lose trait", label), "genes", $"a trait from a gene stays ({label})");
            Check(ann.genes.GenesListForReading.Contains(added), "and so does the gene");
            string opposite = gene.forcedTraits[0].def.degreeDatas.First(data => data.degree != gene.forcedTraits[0].degree).label;
            Refused(Change("gain trait", opposite), "because of", $"nor is it replaced ({opposite})");
            ann.genes.RemoveGene(added);
            var suppressor = new GeneDef { defName = "UnwrittenTest_Suppressor", label = "test", suppressedTraits = [new GeneticTraitData { def = TraitDef.Named("Kind") }] };
            ann.genes.GenesListForReading.Add(new Gene { def = suppressor, pawn = ann });
            Refused(kind, "genes of", "a trait their genes keep down is refused");
            ann.genes.GenesListForReading.RemoveAll(each => each.def == suppressor);
        }
        Master.changed.Clear();
        ann.Destroy();
    }
}
#endif
