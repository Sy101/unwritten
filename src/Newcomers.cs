using System.Text.RegularExpressions;
using RimWorld.Planet;

namespace Unwritten;

public static partial class Steps
{
    private const int MaxSkill = 12;
    private const int DaysGone = 3;
    private const int MaxAge = 100; // Nobody the game makes is older.

    public static bool MayGrow => StorytellerUtilityPopulation.PopulationIntent > 0;
    public static int MinAge => Find.Storyteller.difficulty.ChildrenAllowed ? 0 : 13;

    private static int Most(string kind, IEnumerable<JsonObject> steps) => steps.Sum(step => Kind(step) == kind ? 1
        : ((IEnumerable<JsonObject>[])[step.List("steps"), step.List("otherwise"), .. step.List("choices").Select(choice => choice.List("steps"))]).Max(inner => Most(kind, inner)));

    private static bool CanComeHome(Pawn pawn) => pawn is { Dead: false, RaceProps.Humanlike: true } && PawnUtility.EverBeenColonistOrTameAnimal(pawn)
        && Find.WorldPawns.GetSituation(pawn) is WorldPawnSituation.Free or WorldPawnSituation.Kidnapped;

    private static Phrase FindLost(string who, int ticksFromNow, out Pawn pawn)
    {
        var known = Colony.Anyone(who);
        var lost = known.Where(CanComeHome).ToList();
        pawn = lost.Count == 1 ? lost[0] : null;
        if (pawn == null) return known.Count == 1 ? new Phrase("Unwritten.CantComeHome", Colony.Tag(known[0])) : $"nobody is called \"{Text.Clean(who, 40)}\", or several are. Use #number. For somebody new leave who out";
        return GenTicks.TicksAbs + ticksFromNow - pawn.becameWorldPawnTickAbs < DaysGone * GenDate.TicksPerDay ? new("Unwritten.NotGoneLong", Colony.Tag(pawn), $"{DaysGone}") : null;
    }

    // The weakest, because better ones bring gear that is worth a lot. Only humans, or other mods' races would come unasked.
    private static PawnKindDef KindFrom(Faction home) => home == null ? PawnKindDefOf.Villager
        : (home.def.pawnGroupMakers ?? []).SelectMany(maker => maker.options ?? []).Select(option => option.kind).Append(home.def.basicMemberKind)
            .Where(kind => kind is { factionLeader: false, mutant: null, pawnGroupDevelopmentStage: null or DevelopmentalStage.Adult } && kind.race == ThingDefOf.Human).OrderBy(kind => kind.combatPower).FirstOrDefault();

    private static string NameOf(TraitDegreeData trait) => trait.untranslatedLabel.NullOrEmpty() ? trait.label : trait.untranslatedLabel;

    private static IEnumerable<(TraitDef def, TraitDegreeData data)> CommonTraits =>
        DefDatabase<TraitDef>.AllDefs.Where(def => def.GetGenderSpecificCommonality(Gender.Male) > 0 || def.GetGenderSpecificCommonality(Gender.Female) > 0).SelectMany(def => def.degreeDatas.Select(data => (def, data)));

    private static (TraitDef def, TraitDegreeData data) FindTrait(string name, IEnumerable<(TraitDef def, TraitDegreeData data)> pool, out string hint)
    {
        string plain = Text.Plain(name);
        var all = pool.ToList();
        var found = plain == "" ? default : all.Find(trait => ((string[])[NameOf(trait.data), trait.data.label, trait.data.labelMale, trait.data.labelFemale, trait.def.degreeDatas.Count == 1 ? trait.def.defName : ""]).Any(each => Text.IsPlain(each, plain)));
        hint = found.def != null ? "" : "Closest: " + string.Join(", ", all.Select(trait => NameOf(trait.data)).OrderByDescending(each => Text.Likeness(each, name)).Take(5));
        return found;
    }

    private static string ProperName(string name) => Text.Clean(Regex.Replace(Text.Clean(name, 40), @"[^\p{L}\p{M} .'’-]", ""), 40);

    private static void CheckNewcomer(JsonObject step, Check check)
    {
        Words(step, true, check);
        if (check.InChoice && check.WhyNot == "") check.WhyNot = WhyNot; // The player said yes to somebody, so silence would look like a bug.
        if (check.Map.Biome.inVacuum) check.Fail(new Phrase("Unwritten.NoWayHere").English);
        foreach (string field in (string[])["who", "name", "gender", "faction", "skill", "trait"]) if (step.Str(field) == "") step.Remove(field);
        if (!step.Bool("prisoner")) step.Remove("prisoner");
        if (step["who"] != null)
        {
            foreach (string field in (string[])["name", "age", "gender", "faction", "skill", "amount", "trait", "prisoner"]) step.Remove(field);
            if (FindLost(step.Str("who"), check.Tick - check.StartTick, out var lost) is { } problem) check.Fail($"{problem.English}. Only a kidnapped or former colonist who is out in the world can come home");
            else step["who"] = "#" + lost.thingIDNumber;
            return;
        }
        if (!MayGrow) check.Fail(new Phrase("Unwritten.EnoughPeople").English + ", so nobody new may join. Leave this out, and let no text say that somebody comes");
        if (step["name"] != null)
        {
            string name = ProperName(step.Str("name"));
            step["name"] = name;
            if (!name.Any(char.IsLetter)) check.Fail("name must be a person's name");
            else if (Colony.Anyone(name).Find(pawn => pawn.IsColonist || CanComeHome(pawn)) is { } same) check.Fail($"{Colony.Tag(same)} is called that already. If you mean them, use who, otherwise another name");
        }
        if (step.Num("age") == null) step.Remove("age");
        else
        {
            Range(step, check, "age", MinAge, MaxAge, MinAge);
            if (StageAt((float)step.Num("age")).Baby()) foreach (string field in (string[])["skill", "trait"]) step.Remove(field);
        }
        if (step["gender"] != null && step.Str("gender") is not ("male" or "female")) check.Fail("gender must be male or female");
        if (step["faction"] != null)
        {
            var home = Colony.Faction(step.Str("faction"), out var problem);
            if (home == null) check.Fail(problem.English);
            else if (KindFrom(home) == null) check.Fail($"{CleanName(home.Name)} has no people who could join the colony");
            else step["faction"] = home.Name;
        }
        SkillDef skill = null;
        if (step["skill"] == null) step.Remove("amount");
        else
        {
            skill = Colony.Match(step.Str("skill"), DefDatabase<SkillDef>.AllDefs, out _);
            if (skill == null) check.Fail($"\"{Text.Clean(step.Str("skill"), 40)}\" is no skill. Skills: {string.Join(", ", DefDatabase<SkillDef>.AllDefs.Select(def => def.defName))}");
            else if (step.Num("age") is { } age && skill.IsDisabled(WorkTags.None, (ThingDefOf.Human.race.lifeStageWorkSettings ?? []).Where(work => age < work.minAge).Select(work => work.workType))) check.Fail($"nobody can have the skill {skill.defName} at the age of {age}");
            else step["skill"] = skill.defName;
            Range(step, check, "amount", 1, MaxSkill, 8);
        }
        if (step["trait"] == null) return;
        var trait = FindTrait(step.Str("trait"), CommonTraits, out string hint);
        if (trait.def == null) check.Fail($"\"{Text.Clean(step.Str("trait"), 40)}\" is no trait. {hint}");
        else if (step.Num("age") < 13 && Innate(trait.def)) check.Fail($"nobody can be {NameOf(trait.data)} before the age of 13");
        else if (skill?.IsDisabled(trait.def.disabledWorkTags, trait.def.disabledWorkTypes ?? []) == true) check.Fail($"nobody who is {NameOf(trait.data)} can have the skill {skill.defName}");
        else step["trait"] = NameOf(trait.data);
    }

    private static Outcome RunNewcomer(JsonObject step, Scene scene)
    {
        if (scene.Map.Biome.inVacuum) return scene.Fail(new("Unwritten.NoWayHere"));
        bool prisoner = step.Bool("prisoner");
        Faction home = null;
        string who = step.Str("who");
        Pawn pawn;
        if (who != "")
        {
            if (FindLost(who, 0, out pawn) is { } problem) return scene.Fail(problem);
            foreach (var faction in Find.FactionManager.AllFactionsListForReading.Where(faction => faction.kidnapped.KidnappedPawnsListForReading.Contains(pawn))) faction.kidnapped.RemoveKidnappedPawn(pawn);
            PawnDiedOrDownedThoughtsUtility.RemoveLostThoughts(pawn); // The game leaves them once the kidnapped have changed sides.
            Find.WorldPawns.RemovePawn(pawn);
        }
        else
        {
            if (!MayGrow)
            {
                scene.WaitsFor = new("Unwritten.EnoughPeople");
                return Outcome.Later;
            }
            if (step.Str("faction") is { Length: > 0 } from && (home = Colony.Faction(from, out var problem)) == null) return scene.Fail(problem);
            pawn = NewPerson(step, home, prisoner, scene.Map);
            if (pawn == null) return scene.Fail(new("Unwritten.NobodyLikeThat"));
        }
        if (prisoner)
        {
            pawn.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
            HealthUtility.TryAnesthetize(pawn); // As the game's quests do, or they walk away before anyone has locked them up.
        }
        else RecruitUtility.Recruit(pawn, Faction.OfPlayer);
        if (!pawn.Downed && CellFinder.TryFindRandomEdgeCellWith(cell => scene.Map.reachability.CanReachColony(cell) && !cell.Fogged(scene.Map), scene.Map, CellFinder.EdgeRoadChance_Neutral, out var edge)) GenSpawn.Spawn(pawn, edge, scene.Map);
        else TradeUtility.SpawnDropPod(DropCellFinder.TradeDropSpot(scene.Map), scene.Map, pawn);

        if (!Names(step.Str("text"), pawn, evenIfWord: true)) step["text"] = step.Str("text") + "\n\n" + Text.Clean(pawn.Name.ToStringFull, 80);
        Tell(step, pawn, home);
        if (prisoner) scene.Master.Record($"{Colony.Tag(pawn)} became the colony's prisoner", told: true);
        else scene.Master.Milestone(new(who == "" ? "Unwritten.Joined" : "Unwritten.CameHome", Colony.Tag(pawn)));
        return Outcome.Done;
    }

    private static DevelopmentalStage StageAt(float age) => ThingDefOf.Human.race.lifeStageAges.Last(stage => stage.minAge <= Math.Max(0, age)).def.developmentalStage;

    private static Pawn NewPerson(JsonObject step, Faction home, bool prisoner, Map map)
    {
        string skillName = step.Str("skill"), traitName = step.Str("trait");
        var kind = KindFrom(home);
        var skill = DefDatabase<SkillDef>.GetNamedSilentFail(skillName);
        var trait = FindTrait(traitName, CommonTraits, out _);
        if (kind == null || step.Num("age") < MinAge || (skill == null && skillName != "") || (trait.def == null && traitName != "")) return null;
        var rivals = trait.def == null ? null : DefDatabase<TraitDef>.AllDefs.Where(other => other == trait.def || other.ConflictsWith(trait.def)).ToList();
        float? age = step.Num("age") + Rand.Value; // Or everybody would have their birthday on the day they come.
        var stage = age is { } years ? StageAt(years) : DevelopmentalStage.Adult;
        // Not the request's own validators and forced traits: those log errors after many tries, and know only degree 0.
        for (int tries = 0; tries < 30; tries++)
        {
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, home, tile: map.Tile, forceGenerateNewPawn: true, canGeneratePawnRelations: false, forceAddFreeWarmLayerIfNeeded: true, allowAddictions: false,
                prohibitedTraits: rivals, fixedBiologicalAge: age, developmentalStages: stage, allowDowned: stage.Baby(), fixedGender: step.Str("gender") switch { "male" => Gender.Male, "female" => Gender.Female, _ => null }, forbidAnyTitle: true, forcedXenotype: home == null ? XenotypeDefOf.Baseliner : null, forceRecruitable: true, dontGiveWeapon: prisoner, maximumAgeTraits: rivals == null ? -1 : 2));
            if (pawn == null) return null;
            if ((trait.def == null || Gain(pawn, trait.def, trait.data.degree)) && (skill == null || Learn(pawn, skill, (int)(step.Num("amount") ?? 8))))
            {
                Rename(pawn, step.Str("name"));
                return pawn;
            }
            Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
        }
        return null;
    }

    // What PawnGenerator.GenerateTraitsFor asks before it gives a trait.
    private static bool Gain(Pawn pawn, TraitDef def, int degree)
    {
        var traits = pawn.story.traits;
        if (traits.allTraits.Find(trait => trait.def == def) is { } had) return had.Degree == degree && !had.Suppressed;
        if (traits.allTraits.Any(trait => def.ConflictsWith(trait)) || pawn.WorkTagIsDisabled(def.requiredWorkTags) || (def.requiredWorkTypes != null && pawn.OneOfWorkTypesIsDisabled(def.requiredWorkTypes))
            || def.forcedPassions?.Any(skill => pawn.skills.GetSkill(skill).TotallyDisabled) == true
            || ((BackstoryDef[])[pawn.story.Childhood, pawn.story.Adulthood]).Any(past => past?.DisallowsTrait(def, degree) == true)) return false;
        var gained = new Trait(def, degree);
        traits.GainTrait(gained);
        traits.RecalculateSuppression();
        foreach (var skill in pawn.skills.skills)
        {
            if (def.ConflictsWithPassion(skill.def)) skill.passion = Passion.None;
            else if (def.RequiresPassion(skill.def) && skill.passion == Passion.None) skill.passion = Passion.Minor;
        }
        return !gained.Suppressed;
    }

    private static bool Learn(Pawn pawn, SkillDef def, int level)
    {
        var skill = pawn.skills.GetSkill(def);
        if (skill.TotallyDisabled) return false;
        skill.Level = level - skill.Aptitude;
        return true;
    }

    private static void Rename(Pawn pawn, string name)
    {
        if (name == "") return;
        var given = NameTriple.FromString(name);
        string first = given.First.NullOrEmpty() ? given.Nick : given.First, last = given.Last.NullOrEmpty() ? (pawn.Name as NameTriple)?.Last ?? "" : given.Last;
        pawn.Name = new NameTriple(first, given.NickSet ? given.Nick : first, last);
        pawn.story.birthLastName = last;
    }
}
