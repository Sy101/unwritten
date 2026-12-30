namespace Unwritten;

public static partial class Steps
{
    private const int TicksBetweenChanges = 30 * GenDate.TicksPerDay;
    private const int MaxLevels = 4;
    private const int MaxOwnTraits = 4; // The game itself gives three, and a fourth for whom they love.

    private static bool CanChange(Pawn pawn) => pawn.IsColonist && !pawn.IsQuestLodger() && !pawn.DevelopmentalStage.Baby();

    private static void CheckChange(JsonObject step, Check check)
    {
        Words(step, true, check);
        var pawn = CheckPerson(step, check, CanChange, "one of the colony's own people, or is a baby");
        if (step.Str("who") == "random") check.Fail("needs one person by name, not \"random\"");
        if (pawn == null || !CanChange(pawn)) return;
        if (FindChange(step, pawn, check.Tick, out _, out _) is { } problem) check.Fail(problem);
        if (check.Claimed.Contains(step.Str("who"))) check.Fail($"another planned event already changes {Colony.Tag(pawn)}, and nobody changes twice in 30 days. Choose somebody else, or keep only one of the two");
    }

    // shortcut: when they come doesn't count, change that if plans ever reach 30 days ahead or a second theft is wrongly refused.
    public static IEnumerable<string> Claims(IEnumerable<JsonObject> steps) => Everything(steps).Where(step => Kind(step) is "change" or "theft").Select(step => Kind(step) == "theft" ? "theft" : step.Str("who"));

    private static Outcome RunChange(JsonObject step, Scene scene)
    {
        var pawn = Someone(step, CanChange);
        if (pawn == null) return Outcome.Failed;
        if (FindChange(step, pawn, Now, out var make, out string what) is { } problem)
        {
            scene.Master.Record($"The change of {Colony.Tag(pawn)} was not possible any more: {problem}");
            return scene.Fail(new("Unwritten.NoChange", pawn.LabelShort));
        }
        make();
        scene.Master.changed[pawn.thingIDNumber] = Now;
        scene.Master.Record($"{Colony.Tag(pawn)} changed for good: {what}", told: true);
        step["text"] = $"{step.Str("text")}\n\n{pawn.LabelShortCap}: {what}";
        return Tell(step, pawn, null);
    }

    private static string FindChange(JsonObject step, Pawn pawn, int tick, out Action make, out string what)
    {
        (make, what) = (null, "");
        if (GameMaster.Current.changed.TryGetValue(pawn.thingIDNumber, out int last) && last + TicksBetweenChanges is var next && next > tick)
            return $"{Colony.Tag(pawn)} already changed not long ago. The next change is possible {Conversation.Hours(next - Now)} hours from now, so choose somebody else or something that passes";
        if (step.Str("name") == "") return "\"name\" must say which trait or skill";
        return step.Str("action") switch
        {
            "gain trait" => FindGain(step, pawn, out make, out what),
            "lose trait" => FindLoss(step, pawn, out make, out what),
            "skill" or "passion" => FindSkill(step, pawn, out make, out what),
            _ => "action must be gain trait, lose trait, skill or passion",
        };
    }

    private static bool CanLose(Trait trait) => trait.sourceGene == null && !trait.Suppressed && !Innate(trait.def);

    // The game never lets anybody grow into or out of whom they love either.
    private static bool Innate(TraitDef def) => def.exclusionTags?.Contains("SexualOrientation") == true;

    private static string FindGain(JsonObject step, Pawn pawn, out Action make, out string what)
    {
        (make, what) = (null, "");
        var (def, data) = FindTrait(step.Str("name"), DefDatabase<TraitDef>.AllDefs.SelectMany(each => each.degreeDatas.Select(degree => (each, degree))), out string hint);
        if (def == null) return $"\"{Text.Clean(step.Str("name"), 40)}\" is not a trait. {hint}";
        step["name"] = NameOf(data);
        step.Remove("amount");
        if (pawn.story?.traits is not { } traits) return $"{Colony.Tag(pawn)} can't have traits";
        string name = data.label, who = Colony.Tag(pawn);
        if (Innate(def) || def.GetGenderSpecificCommonality(pawn.gender) <= 0 || data.commonality <= 0) return $"nobody can become {name}";
        if (traits.allTraits.Any(trait => trait.def == def && trait.Degree == data.degree)) return $"{who} already is {name}";
        var against = traits.allTraits.Where(trait => trait.def == def || def.ConflictsWith(trait)).ToList();
        if (against.Count > 1 || against.Any(trait => !CanLose(trait))) return $"{who} can't become {name}, because of: {string.Join(", ", against.Select(trait => trait.Label))}";
        if (against.Count == 0 && traits.allTraits.Count(trait => trait.sourceGene == null) >= MaxOwnTraits) return $"{who} already has {MaxOwnTraits} traits. Only one that replaces its opposite is possible, or losing one";
        if (pawn.genes?.GenesListForReading.Any(gene => gene.Active && gene.def.suppressedTraits?.Any(trait => trait.def == def && trait.degree == data.degree) == true) == true) return $"the genes of {who} don't allow {name}";
        if (pawn.WorkTagIsDisabled(def.requiredWorkTags) || (def.requiredWorkTypes != null && pawn.OneOfWorkTypesIsDisabled(def.requiredWorkTypes))) return $"{who} can't become {name}, because that needs work they can't or won't do";
        if (def.forcedPassions?.Find(skill => pawn.skills?.GetSkill(skill) is not { TotallyDisabled: false, passion: not Passion.None }) is { } needed) return $"{who} can't become {name} without a passion for {needed.label}";
        if (def.conflictingPassions?.Find(skill => pawn.skills?.GetSkill(skill)?.passion > Passion.None) is { } loved) return $"{who} can't become {name} with a passion for {loved.label}";
        var gained = new Trait(def, data.degree);
        var refused = gained.GetDisabledWorkTypes().ToList();
        if (refused.Count > 0 && !DefDatabase<WorkTypeDef>.AllDefs.Any(work => (work.workTags & WorkTags.AllWork) != 0 && !pawn.WorkTypeIsDisabled(work) && !refused.Contains(work))) return $"{who} could do no work at all as {name}";
        var lost = against.FirstOrDefault();
        what = lost == null ? $"+ {name}" : $"{lost.Label} → {name}";
        make = () =>
        {
            if (lost != null) traits.RemoveTrait(lost, unsuppressConflicts: true);
            traits.GainTrait(gained);
        };
        return null;
    }

    private static string FindLoss(JsonObject step, Pawn pawn, out Action make, out string what)
    {
        (make, what) = (null, "");
        var own = pawn.story?.traits?.allTraits ?? [];
        string has = $"{Colony.Tag(pawn)} can lose: {(own.Where(CanLose).Select(trait => trait.Label).ToList() is { Count: > 0 } some ? string.Join(", ", some) : "nothing")}";
        var (def, data) = FindTrait(step.Str("name"), own.Select(trait => (trait.def, trait.CurrentData)), out _);
        if (def == null) return $"{Colony.Tag(pawn)} is not \"{Text.Clean(step.Str("name"), 40)}\". {has}";
        var found = own.Find(trait => trait.def == def && trait.Degree == data.degree && CanLose(trait));
        if (found == null) return $"{data.label} is in the genes or the nature of {Colony.Tag(pawn)}, so it stays. {has}";
        step["name"] = NameOf(data);
        step.Remove("amount");
        what = $"- {found.Label}";
        make = () => pawn.story.traits.RemoveTrait(found, unsuppressConflicts: true);
        return null;
    }

    private static string FindSkill(JsonObject step, Pawn pawn, out Action make, out string what)
    {
        (make, what) = (null, "");
        bool passion = step.Str("action") == "passion";
        int most = passion ? 1 : MaxLevels, by = (int)(step.Num("amount") ?? 0);
        if (Colony.Match(step.Str("name"), DefDatabase<SkillDef>.AllDefs, out string hint) is not { } def) return $"\"{Text.Clean(step.Str("name"), 40)}\" is not a skill.{hint}";
        if (by == 0 || Math.Abs(by) > most) return $"amount must be from -{most} to {most}, and not 0";
        (step["name"], step["amount"]) = (def.defName, by);
        string who = Colony.Tag(pawn), label = Colony.NameOf(def);
        if (pawn.skills?.GetSkill(def) is not { TotallyDisabled: false } skill) return $"{who} can't do anything with {label}";
        if (!passion)
        {
            int before = skill.GetLevel(includeAptitudes: false), after = Math.Clamp(before + by, SkillRecord.MinLevel, SkillRecord.MaxLevel);
            if (before == after) return $"{label} of {who} is {before} and can't change that way";
            what = $"{label} {before} → {after}";
            make = () =>
            {
                skill.Level = after;
                skill.xpSinceLastLevel = skill.XpRequiredForLevelUp / 2; // As the game does it. Too many points from a higher level would bring that level back.
            };
            return null;
        }
        var (now, then) = (skill.passion, by > 0 ? skill.passion.IncrementPassion() : skill.passion switch { Passion.Major => Passion.Minor, Passion.Minor => Passion.None, var other => other });
        if (now == then) return $"the passion of {who} for {label} is {now} and can't change that way";
        if (pawn.story?.traits?.allTraits.Find(trait => then == Passion.None ? trait.def.RequiresPassion(def) : trait.def.ConflictsWithPassion(def)) is { } trait) return $"{who} is {trait.Label}, so their passion for {label} can't change that way";
        what = $"{label}: {now.GetLabel()} → {then.GetLabel()}";
        make = () => skill.passion = then;
        return null;
    }
}
