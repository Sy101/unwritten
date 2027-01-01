#if DEBUG
using HarmonyLib;
using RimWorld.Planet;

namespace Unwritten;

public partial class SelfTest
{
    private static Pawn unlucky;
    private static void Throws() => throw new InvalidOperationException("a broken mod");
    private static void ThrowsForOne(Trait __instance) { if (__instance.pawn == unlucky) Throws(); }

    // Stands in for RimTalk's hidden condition.
    private class Hediff_StandIn<T> : Hediff { public T Personality; public override bool Visible => false; }

    private static IEnumerable WhatTheAiKnows()
    {
        var scan = new Scan();
        while (!scan.Tick()) yield return 0;
        var log = (List<LogLine>)Master.Log;
        string Report() => ReportOf(scan);
        string PartOf(string report, string title) => report.Split("\n--- " + title).ElementAtOrDefault(1)?.Split("\n--- ")[0] ?? "";
        string LineOf(Pawn pawn) => PartOf(Report(), "PEOPLE").Split('\n').FirstOrDefault(line => line.StartsWith(Colony.Tag(pawn) + ":")) ?? "";
        string Look(string query) => Briefing.Lookup(new JsonObject { ["kind"] = "colonist", ["query"] = query }, Master, scan);
        var outside = Find.FactionManager.AllFactionsVisible.First(faction => !faction.IsPlayer && faction.HasName && faction.leader != null && faction.CanEverGiveGoodwillRewards && !faction.HostileTo(Faction.OfPlayer));
        int listed = Set.peopleListed;
        Set.peopleListed = 100;
        var made = new List<Pawn>();
        Pawn New(PawnKindDef kind, Faction faction, Gender gender, float age)
        {
            var pawn = SpawnNear(PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, forceGenerateNewPawn: true, fixedBiologicalAge: age, fixedChronologicalAge: age + 80, fixedGender: gender, canGeneratePawnRelations: false, mustBeCapableOfViolence: kind == PawnKindDefOf.Colonist)), OurPeople.First().Position, 8);
            made.Add(pawn);
            return pawn;
        }
        Pawn Ours(Gender gender, float age) => New(PawnKindDefOf.Colonist, Faction.OfPlayer, gender, age);
        Pawn Pirate() => New(PawnKindDefOf.Pirate, Find.FactionManager.RandomEnemyFaction(), Gender.Male, 28);

        var rich = Ours(Gender.Female, 34);
        Pawn wife = Ours(Gender.Female, 36), son = Ours(Gender.Male, 14), brother = Ours(Gender.Male, 30),
            mother = Ours(Gender.Female, 60), rival = Ours(Gender.Male, 40);
        (rich.Name, rival.Name) = (new NameTriple("Marianne", "Moss", "Okafor"), new NameTriple("Tobias", "Grit", "Hale"));
        rich.relations.AddDirectRelation(PawnRelationDefOf.Spouse, wife);
        son.relations.AddDirectRelation(PawnRelationDefOf.Parent, rich);
        rich.relations.AddDirectRelation(PawnRelationDefOf.Parent, mother);
        brother.relations.AddDirectRelation(PawnRelationDefOf.Parent, mother);
        for (int i = 0; i < 6; i++) rich.needs.mood.thoughts.memories.TryGainMemory(ThoughtDefOf.HadAngeringFight, rival);
        rich.story.traits.allTraits.Clear();
        rich.story.traits.GainTrait(new Trait(TraitDefOf.Kind));
        (rich.story.Childhood, rich.story.Adulthood) = (Able(BackstorySlot.Childhood), Able(BackstorySlot.Adulthood));
        static BackstoryDef Able(BackstorySlot slot) => DefDatabase<BackstoryDef>.AllDefs.First(past => past.slot == slot && past.workDisables == WorkTags.None && past.shuffleable && past.description != null);
        rich.Notify_DisabledWorkTypesChanged();
        foreach (var old in rich.health.hediffSet.hediffs.ToList()) rich.health.RemoveHediff(old);
        rich.skills.GetSkill(SkillDefOf.Medicine).Level = 14;
        rich.skills.GetSkill(SkillDefOf.Medicine).passion = Passion.Major;
        var body = rich.health.hediffSet;
        rich.health.AddHediff(HediffDef.Named("BionicArm"), body.GetNotMissingParts().First(part => part.def == BodyPartDefOf.Shoulder));
        rich.health.AddHediff(HediffDefOf.MissingBodyPart, body.GetNotMissingParts().First(part => part.def.defName == "Toe"));
        rich.health.AddHediff(HediffMaker.MakeHediff(HediffDef.Named("AlcoholAddiction"), rich));
        rich.health.AddHediff(HediffDef.Named("Flu")).Severity = 0.4f;
        if (ModsConfig.RoyaltyActive) rich.ChangePsylinkLevel(2, false);
        if (ModsConfig.BiotechActive)
        {
            var child = (Hediff_Pregnant)rich.health.AddHediff(HediffDefOf.PregnantHuman);
            child.SetParents(null, brother, null);
            child.Severity = 0.5f;
            rich.genes.SetXenotype(DefDatabase<XenotypeDef>.GetNamed("Dirtmole"));
        }
        if (ModsConfig.IdeologyActive && !Find.IdeoManager.classicMode) rich.Ideo.PreceptsListForReading.OfType<Precept_RoleSingle>().FirstOrDefault(role => role.RequirementsMet(rich))?.Assign(rich, false);
        rich.records.AddTo(RecordDefOf.KillsHumanlikes, 3);
        rich.playerSettings.joinTick = NowTick - 3 * GenDate.TicksPerDay;
        Master.Record($"{Colony.Tag(rich)} opened the old vault");
        Hediff StandIn<T>(T personality)
        {
            var hediff = (Hediff_StandIn<T>)HediffMaker.MakeHediff(new HediffDef { defName = "RimTalk_PersonaData", label = "RimTalk Persona", hediffClass = typeof(Hediff_StandIn<T>), isBad = false }, rich);
            hediff.Personality = personality;
            rich.health.AddHediff(hediff);
            return hediff;
        }
        // With the real mod (-WorkshopMods 2009463077,3551203752), RimTalk has already picked a text itself.
        const string Written = "Haughty, <b>proud</b>, and {pompous}.\nSpeaks down to others with effortless superiority.";
        var rimTalk = AccessTools.TypeByName("RimTalk.Data.PersonaService");
        string picked = "";
        Hediff persona = null;
        if (rimTalk == null) persona = StandIn(Written);
        else
        {
            string given = (string)AccessTools.Method(rimTalk, "GetPersonality").Invoke(null, [rich]);
            picked = Look(Colony.Tag(rich));
            Check(!given.NullOrEmpty() && picked.Contains($"\nHow they talk and act: {Text.Clean(given, 300)}\n"), "the personality the real RimTalk gave somebody is in their file: " + given);
            AccessTools.Method(rimTalk, "SetPersonality").Invoke(null, [rich, Written]);
        }

        string line = LineOf(rich);
        string healer = SkillDefOf.Medicine.label;
        string[] wanted = ["female 34", rich.story.Adulthood.TitleFor(Gender.Female), "wife " + wife.LabelShort, "son " + son.LabelShort, "brother " + brother.LabelShort, "rival Grit", "mood ", healer + " 14", "flu"];
        Check(wanted.All(want => line.Contains(want, StringComparison.OrdinalIgnoreCase)), $"one line says who somebody is ({line.Length} characters), missing: {Commas(wanted.Where(want => !line.Contains(want, StringComparison.OrdinalIgnoreCase)))}: {line}");
        if (ModsConfig.BiotechActive) Check(line.Contains("dirtmole", StringComparison.OrdinalIgnoreCase), "with what they are, if it is not a plain human");

        static ulong Dice() => (ulong)AccessTools.PropertyGetter(typeof(Rand), "StateCompressed").Invoke(null, null);
        string Saved() => Scribe.saver.DebugOutputFor(rich);
        Look(Colony.Tag(rich)); // The game works some things out only when somebody asks, such as thoughts.
        string before = Saved();
        ulong dice = Dice();
        string file = Look(Colony.Tag(rich));
        Check(Saved() == before && dice == Dice(), "looking somebody up changes neither them nor the dice");
        SaveText("person.txt", $"{line}\n\n{file}\n\n{Look($"#{rich.thingIDNumber} health")}\n\n{Look($"#{rich.thingIDNumber} relationships and genes")}\n\n{picked}");
        wanted = ["Marianne 'Moss' Okafor", "34 years old (born 114 years ago)", "birthday in", "Now: ", "Childhood: ", "Adulthood: ", "Trait: Kind", "\nHow they talk and act: Haughty, proud, and (pompous). Speaks down to others with effortless superiority.\n", healer + " 14++", "flu", "Missing: ", "bionic arm", "Addicted to: alcohol", "Mood ", "On their mind: ",
            "Wife: " + Colony.Tag(wife), "Son: ", "Brother: ", "Mother: ", "Thinks of them", Colony.Tag(rival), "Wears: ", "In the colony since ", "opened the old vault"];
        Check(wanted.All(file.Contains) && file.Length <= Character.MaxFile + 100, $"the file has everything ({file.Length} characters), missing: {Commas(wanted.Where(want => !file.Contains(want)))}");
        var hidden = rich.health.hediffSet.hediffs.Where(hediff => !hediff.Visible && !hediff.def.isBad).ToList();
        Check(hidden.Count > 0 && !hidden.Any(hediff => file.Contains(hediff.Label)), "and conditions a mod keeps hidden are not named: " + Commas(hidden.Select(hediff => hediff.Label)));
        Check(!line.Contains("Haughty"), "but how somebody talks is not in their line, which costs tokens with every plan");
        if (rimTalk == null)
        {
            rich.health.RemoveHediff(persona);
            string without = Look(Colony.Tag(rich));
            persona = StandIn(7);
            string changed = Look(Colony.Tag(rich));
            rich.health.RemoveHediff(persona);
            Check(new[] { without, changed }.All(each => HasAll(each, "Trait: Kind", "Wears: ") && !each.Contains("How they talk")), "without RimTalk, or with one that keeps something else there, only that line is missing");
        }
        if (ModsConfig.BiotechActive) Check(HasAll(file, "Pregnant: 50", "father " + Colony.Tag(brother)), "a child on its way is in it");
        if (ModsConfig.RoyaltyActive) Check(Look($"#{rich.thingIDNumber} powers").Contains("Psylink level "), "and so are psychic powers");
        string narrow = Look($"#{rich.thingIDNumber} health"), two = Look($"#{rich.thingIDNumber} relationships, genes");
        Check(narrow.Contains("Missing: ") && !narrow.Contains("Childhood") && HasAll(two, "Wife: ", "Genes: ") && !two.Contains("Wears"), "one topic or two can be asked for alone: " + narrow + " / " + two);
        Check(Look("Marianne Okafor").Contains("Trait: Kind") && Look("okafor").Contains("Trait: Kind") && Look("Nobody Atall").Contains("knows nobody"), "any of their names will do");
        for (int i = 0; i < 40; i++) log.Add(new LogLine { tick = NowTick, text = $"{Colony.Tag(rich)} {new string((char)('a' + i % 26), 200)} end" });
        string small = Character.File(Colony.Tag(rich), 2000), history = Look($"#{rich.thingIDNumber} history");
        Check(small.Length <= 2000 && HasAll(small, "No room for everything about: ", $"Look up \"#{rich.thingIDNumber} "), $"what does not fit is named ({small.Length}): {small.Split('\n')[^1]}");
        Check(history.Length <= Character.MaxFile + 100 && history.Split('\n').Where(each => each.Contains("Moss") && each.StartsWith("day")).All(each => each.EndsWith("end") || each.Contains("vault")), "and no line is cut in the middle");
        log.RemoveRange(log.Count - 40, 40);

        var prisoner = Pirate();
        prisoner.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
        var guest = New(PawnKindDefOf.Villager, outside, Gender.Female, 28);
        guest.guest.SetGuestStatus(Faction.OfPlayer);
        var visitor = New(PawnKindDefOf.Villager, outside, Gender.Female, 29);
        string all = PartOf(Report(), "PEOPLE");
        Check(LineOf(prisoner).Contains("prisoner from ") && LineOf(guest).Contains("guest from " + Text.Clean(outside.Name, 40)) && !all.Contains($"#{visitor.thingIDNumber}:"), $"prisoners and guests are marked as such: {LineOf(guest)}");
        Check(Look(Colony.Tag(prisoner)).Contains("As a prisoner: ") && Look("#" + visitor.thingIDNumber).Contains(" of " + Text.Clean(outside.Name, 40)), "a prisoner and a visitor have a file too: " + Look("#" + visitor.thingIDNumber).Split('\n')[1]);
        string leader = Look(outside.leader.Name.ToStringFull);
        Check(HasAll(leader, "leader of " + Text.Clean(outside.Name, 40), "Childhood: ", "somewhere else in the world"), "and so has the leader of a faction: " + string.Join(" / ", leader.Split('\n').Take(4)));
        Check(Briefing.Lookup(new JsonObject { ["kind"] = "faction", ["query"] = outside.Name }, Master, scan).Contains(Colony.Tag(outside.leader)), "whom the faction lookup names with their number");
        var errors = Mistakes(Json.Array($"[{PawnStep("illness", Colony.Tag(guest), "Flu")}]"), new Check(scan, Map));
        Check(errors.Count == 1 && errors[0].Contains("only a letter"), "the AI hears why a step can't be about a guest: " + errors.FirstOrDefault());
        Master.Schedule("Guest story", Json.Array($"[{LetterStep("Guest", $"{Colony.Tag(guest)} sings.")}]"), NowTick + 60_000);
        guest.Kill(null);
        Check(!InPlans("Guest story") && Look("#" + guest.thingIDNumber).Contains("DEAD."), "what was planned about a guest who died is withdrawn, and the dead can still be looked up");
        string ToldAbout(Pawn pawn) => string.Join("; ", log.Where(line => line.text.StartsWith(Colony.Tag(pawn) + " ")).Select(line => line.text.Substring(Colony.Tag(pawn).Length + 1)));
        Pawn starved = Pirate(), taken = Pirate(), escaped = Pirate();
        foreach (var captive in (Pawn[])[starved, taken, escaped]) captive.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
        var (chronicled, nextPlan) = (Master.Chronicle.Count, Master.NextPlanTick);
        HealthUtility.AdjustSeverity(starved, HediffDefOf.Malnutrition, 1);
        Find.FactionManager.AllFactionsVisible.First(faction => faction != taken.Faction && !faction.IsPlayer).kidnapped.Kidnap(taken, null);
        visitor.Kill(null);
        escaped.ExitMap(true, Rot4.North);
        escaped.Kill(null);
        Check((ToldAbout(guest), ToldAbout(starved), ToldAbout(taken), ToldAbout(visitor), ToldAbout(escaped)) == ("died, as a guest", "died of malnutrition, as a prisoner", "was kidnapped, as a prisoner", "", "escaped"),
            $"the AI is told once how a guest or a prisoner was lost, but not of a visitor or of what happens to them far away: {ToldAbout(guest)} / {ToldAbout(starved)} / {ToldAbout(taken)} / {ToldAbout(visitor)} / {ToldAbout(escaped)}");
        Check((Master.Chronicle.Count, Master.NextPlanTick) == (chronicled, nextPlan), "but it is no milestone like the death of a colonist, and brings no new plan");

        int alreadyMade = made.Count;
        Pawn Young(DevelopmentalStage stage)
        {
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowDowned: true, developmentalStages: stage));
            GenSpawn.Spawn(pawn, rich.Position, Map);
            made.Add(pawn);
            return pawn;
        }
        bool WentDown(Pawn pawn) => log.Any(entry => entry.text == Colony.Tag(pawn) + " went down");
        string CanFight() => Defences.Report(Map).First();
        Pawn baby = Young(DevelopmentalStage.Newborn), patient = Ours(Gender.Male, 30), wounded = Ours(Gender.Male, 31);
        HealthUtility.TryAnesthetize(patient);
        HealthUtility.DamageUntilDowned(wounded, false);
        Check(baby.Downed && !WentDown(baby) && !LineOf(baby).Contains("downed", StringComparison.OrdinalIgnoreCase) && CanFight().Contains("still children"), $"a newborn did not collapse: {LineOf(baby)} / {CanFight()}");
        Check(patient.Downed && !WentDown(patient) && LineOf(patient).Contains("; under anaesthetic") && !Look(Colony.Tag(patient)).Contains("downed", StringComparison.OrdinalIgnoreCase) && CanFight().Contains("1 under anaesthetic"), "nor did a patient: " + LineOf(patient));
        Check(WentDown(wounded) && LineOf(wounded).Contains("; downed") && Look(Colony.Tag(wounded)).Contains("Downed.") && System.Text.RegularExpressions.Regex.IsMatch(CanFight(), @"[1-9]\d* downed"), "but somebody wounded did: " + LineOf(wounded));
        var woozy = Ours(Gender.Male, 32);
        woozy.health.AddHediff(HediffDefOf.Anesthetic).Severity = 0.7f;
        HealthUtility.DamageUntilDowned(woozy, false);
        Check(WentDown(woozy) && LineOf(woozy).Contains("; downed"), "also while an anaesthetic wears off: " + LineOf(woozy));
        if (ModsConfig.BiotechActive)
        {
            Pawn Vampire()
            {
                var pawn = Ours(Gender.Female, 33);
                pawn.genes.SetXenotype(XenotypeDefOf.Sanguophage);
                return pawn;
            }
            Pawn resting = Vampire(), slain = Vampire();
            SanguophageUtility.TryStartDeathrest(resting, DeathrestStartReason.PlayerForced);
            slain.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 500, 999, -1, null, slain.RaceProps.body.corePart));
            Check(resting.Downed && !WentDown(resting) && LineOf(resting).Contains("; in deathrest") && CanFight().Contains("1 in deathrest"), "deathrest is no collapse: " + LineOf(resting));
            Check(slain.Deathresting && WentDown(slain) && LineOf(slain).Contains("; downed"), "unless a deadly wound forced it: " + LineOf(slain));
        }

        var worn = Ours(Gender.Male, 70);
        foreach (var hediff in worn.health.hediffSet.hediffs.ToList()) worn.health.RemoveHediff(hediff);
        foreach (string harmless in (string[])["BadBack", "Cataract", "HearingLoss", "Frail"]) worn.health.AddHediff(HediffDef.Named(harmless));
        worn.health.AddHediff(HediffDefOf.MissingBodyPart, worn.health.hediffSet.GetNotMissingParts().First(part => part.def == BodyPartDefOf.Leg));
        worn.health.AddHediff(HediffDefOf.Plague).Severity = 0.85f;
        Check(LineOf(worn).Contains("has " + HediffDefOf.Plague.label) && LineOf(worn).Contains("no left leg"), "the most dangerous illness comes first, and a missing leg still has room: " + LineOf(worn));

        if (ModsConfig.BiotechActive)
        {
            var child = Young(DevelopmentalStage.Child);
            child.ageTracker.AgeBiologicalTicks = 6L * GenDate.TicksPerYear - 2 * GenDate.TicksPerDay;
            var difficulty = Find.Storyteller.difficulty;
            float ageing = difficulty.childAgingRate;
            difficulty.childAgingRate = 4;
            string fast = Look(Colony.Tag(child)).Split('\n')[1];
            difficulty.childAgingRate = 0;
            string never = Look(Colony.Tag(child)).Split('\n')[1];
            difficulty.childAgingRate = ageing;
            Check(fast.Contains("birthday in 0.5 days") && never.Contains("5 years old") && !never.Contains("birthday"), $"a child's birthday comes as fast as children age: {fast} / {never}");
        }

        string Now() => PartOf(Report(), "COLONY NOW");
        double Loose() => double.Parse(System.Text.RegularExpressions.Regex.Match(Now(), @"and ([\d.]+) more lying").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        while (Loose() < 20)
        {
            var meals = ThingMaker.MakeThing(ThingDefOf.MealSimple);
            meals.stackCount = 10;
            GenSpawn.Spawn(meals, DropCellFinder.RandomDropSpot(Map), Map);
            meals.SetForbidden(false, false);
        }
        int eaters = Map.mapPawns.FreeColonistsAndPrisonersCount;
        double lasts = Loose();
        for (int i = 0; i < 4; i++)
        {
            var captive = Pirate();
            captive.inventory.DestroyAll(); // They drop the food they carry, and it would count too.
            captive.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
        }
        Check(Math.Abs(Loose() - lasts * eaters / (eaters + 4)) < 0.2, $"prisoners eat too: {lasts} days for {eaters}, {Loose()} for {eaters + 4}");

        var slave = Pirate();
        slave.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Slave);
        int slaves = Map.mapPawns.SlavesOfColonySpawned.Count;
        Check(Now().Contains($" {Map.mapPawns.FreeColonistsCount - slaves} colonists, ") || Now().Contains($"\n{Map.mapPawns.FreeColonistsCount - slaves} colonists, "), $"slaves are not counted as colonists too, {slaves} of {Map.mapPawns.FreeColonistsCount}: {Now()}");
        slave.mindState.mentalStateHandler.TryStartMentalState(DefDatabase<MentalStateDef>.GetNamed("Wander_Sad"), forced: true);
        Check(slave.InMentalState && LineOf(slave).Contains("; slave; ") && LineOf(slave).Contains("having a breakdown") && !Colony.People().Contains(slave), "a slave in a breakdown is in the report, but no step can be about them: " + LineOf(slave));

        // Anomaly may not be installed, so one of ours gets what makes the game treat them as a ghoul.
        var ghoul = Ours(Gender.Male, 35);
        ghoul.skills.GetSkill(SkillDefOf.Melee).Level = 20;
        var anomaly = AccessTools.Field(typeof(ModsConfig), "anomalyActive");
        bool installed = (bool)anomaly.GetValue(null);
        string asColonist = CanFight();
        ghoul.mutant = new Pawn_MutantTracker(ghoul, new MutantDef { defName = "Ghoul", label = "ghoul", consideredSubhuman = true, canBeDrafted = true }, RotStage.Fresh);
        anomaly.SetValue(null, true);
        try
        {
            Check(!ghoul.IsColonist && LineOf(ghoul).Contains("; ghoul") && Now().Contains(" slaves, 1 ghoul, ") && CanFight() == asColonist && Defences.Lookup(Colony.Tag(ghoul)).Contains("melee 20") && !Colony.People().Contains(ghoul),
                $"so is a ghoul, who also fights: {LineOf(ghoul)} / {asColonist} / {CanFight()} / {Now()}");
        }
        finally
        {
            anomaly.SetValue(null, installed);
            ghoul.mutant = null;
        }

        var flare = GameConditionMaker.MakeCondition(GameConditionDef.Named("SolarFlare"), 60_000);
        Find.World.gameConditionManager.RegisterCondition(flare);
        object was = FieldOf("fireDanger", Map.fireWatcher);
        SetField("fireDanger", Map.fireWatcher, 0f);
        string calm = Now();
        SetField("fireDanger", Map.fireWatcher, 100f);
        string danger = Now();
        SetField("fireDanger", Map.fireWatcher, was);
        flare.End();
        Check(HasAll(danger, flare.LabelCap, "a large fire.") && !calm.Contains("a large fire"), "what goes on in the whole world is in the report, and so is a large fire: " + danger);
        foreach (var pawn in made.Skip(alreadyMade)) if (pawn.Spawned) pawn.Destroy();
        made.RemoveRange(alreadyMade, made.Count - alreadyMade);

        var bare = Ours(Gender.Male, 50);
        bare.health.AddHediff(HediffMaker.MakeHediff(HediffDef.Named("AlcoholAddiction"), bare)); // With this and without needs, the game can't tell what they are able to do.
        var (story, skills, needs, genes) = (bare.story, bare.skills, bare.needs, bare.genes);
        (bare.story, bare.skills, bare.needs, bare.genes) = (null, null, null, null);
        (string bareLine, string bareFile) = (LineOf(bare), Look(Colony.Tag(bare)));
        (bare.story, bare.skills, bare.needs, bare.genes) = (story, skills, needs, genes);
        Check(bareLine.Contains("male 50") && HasAll(bareFile, "50 years old", "Wears: "), "somebody without a past, skills, needs and genes: " + bareLine);

        var harmony = new Harmony("Sy101.Unwritten.Broken");
        var label = AccessTools.PropertyGetter(typeof(Trait), nameof(Trait.LabelCap));
        harmony.Patch(label, new(ThrowsForOne));
        unlucky = rich;
        (string brokenLine, string brokenFile) = (LineOf(rich), Look(Colony.Tag(rich)));
        harmony.Unpatch(label, HarmonyPatchType.Prefix, harmony.Id);
        Check(HasAll(brokenLine, "wife ", healer + " 14") && !brokenLine.Contains("kind") && brokenFile.Contains("Wife: ") && !brokenFile.Contains("Trait: "), "a broken trait costs only the traits of that person: " + brokenLine);
        var parts = (System.Reflection.MethodInfo[])[AccessTools.Method(typeof(Briefing), "Among"), AccessTools.Method(typeof(Briefing), "Stores"), AccessTools.Method(typeof(Briefing), "YourTurn")];
        foreach (var part in parts) harmony.Patch(part, new(Throws));
        string hurt = Report();
        foreach (var part in parts) harmony.Unpatch(part, HarmonyPatchType.Prefix, harmony.Id);
        string whole = Report();
        Check(PartOf(hurt, "FACTIONS AMONG THEMSELVES").Contains("nothing") && hurt.Contains("Danger on the map") && !hurt.Contains("Medicine:") && hurt.Contains("=== YOUR TURN ===") && PartOf(hurt, "PEOPLE").Contains(Colony.Tag(rich))
            && whole.Contains("Medicine:") && Log.Messages.Count(message => message.type == LogMessageType.Warning && message.text.Contains("because it broke: FACTIONS AMONG THEMSELVES")) == 1, "a broken part costs only that part, and the log has one warning");

        var free = scan.Events.Select(option => option.def).First(def => !Catalog.IsBigThreat(def));
        log.RemoveAll(line => line.text.StartsWith($"[{free.defName}"));
        int lines = log.Count;
        log.AddRange(scan.Events.Where(option => option.def != free).Select((option, i) => new LogLine { tick = Find.TickManager.TicksGame, text = $"[{option.def.defName}{(i % 2 == 0 ? " by Somebody" : "")}, started by you]" }));
        string service = Set.service;
        bool others = Report().Contains("--- DICE");
        Set.service = "local";
        string[] drawn = PartOf(Report(), "DICE").Split('\n');
        Set.unusualEvents = false;
        bool off = !Report().Contains("--- DICE");
        (Set.unusualEvents, Set.service) = (true, service);
        log.RemoveRange(lines, log.Count - lines);
        Check(!others && off && drawn.Where(line => line.StartsWith("event ")).SequenceEqual(["event " + free.defName]) && drawn.Count(line => line.StartsWith("step ")) == 2 && drawn.Any(line => line.StartsWith("somebody: ")), "only a local model gets dice, unless the player switched them off, and they leave out big threats and what came lately: " + string.Join(" | ", drawn));

        string Missing() => Report().Split("in the same choice. ")[1].Split("ALREADY TOLD is")[0].Split("The player's language")[0];
        int today = NowTick;
        var (pastThreats, oldLog, offered) = ((List<PastThreat>)Master.Threats, log.ToList(), Find.QuestManager.QuestsListForReading.Where(quest => !quest.hidden).ToList());
        var oldThreats = pastThreats.ToList();
        void Sent(string what, int days) => log.Add(new LogLine { tick = NowTick - days * GenDate.TicksPerDay, text = $"[{what}, started by you]" });
        foreach (var quest in offered) quest.hidden = true;
        Find.TickManager.DebugSetTicksGame(today + 100 * GenDate.TicksPerDay);
        log.Clear();
        pastThreats.Clear();
        log.Add(new LogLine { tick = today, text = "The first day" });
        for (int i = 0; i < 4; i++)
        {
            Sent("TraderCaravanArrival by Somebody", 5 - i);
            pastThreats.Add(new PastThreat { tick = NowTick - (40 - i * 8) * GenDate.TicksPerDay, what = "RaidEnemy by Somebody " + i, by = PastThreat.ByAi });
        }
        string nudge = Missing();
        bool otherThreats = scan.Events.Any(option => Catalog.IsBigThreat(option.def) && option.def != IncidentDefOf.RaidEnemy);
        Check(HasAll(nudge, "quests (none offered for ", "illness (nobody fell ill for ", "Sent often: TraderCaravanArrival, 4 times in the last 20 days, the last 2 days ago.") && nudge.Contains("big threats other than RaidEnemy (the last 4 were all that)") == otherThreats, $"the AI hears what has been missing for long (other threats possible: {otherThreats}): {nudge}");
        Set.service = "local";
        string toLocal = Missing();
        (Set.service, Set.unusualEvents) = (service, false);
        string unasked = Missing();
        Set.unusualEvents = true;
        Check(toLocal + unasked == "", "but not a local model, which gets dice, nor if the player switched it off: " + toLocal + unasked);
        var disease = Catalog.HumanDiseases.First();
        bool IllAfter(string line)
        {
            log.Add(new LogLine { tick = NowTick - GenDate.TicksPerDay, text = line });
            bool named = Missing().Contains("illness (");
            log.RemoveAt(log.Count - 1);
            return named;
        }
        bool titled = IllAfter($"[{disease.defName}, started by you]"), bracketed = IllAfter($"Disease ({disease.diseaseIncident.label}): Somebody is ill."), other = IllAfter("A song: Nobody is ill.");
        var ill = Master.Schedule("Ill", Json.Array($$"""[{"do":"event","name":"{{disease.defName}}"}]"""), NowTick + 60_000);
        bool whilePlanned = Missing().Contains("illness (");
        PlanList.Remove(ill);
        var chosen = Find.Storyteller.difficulty;
        float interval = chosen.diseaseIntervalFactor;
        chosen.diseaseIntervalFactor = 100;
        bool healthy = Missing().Contains("illness (");
        chosen.diseaseIntervalFactor = interval;
        Check(other && !titled && !bracketed && !whilePlanned && !healthy, $"illness is not missing after an event whose letter has another title ({titled}), after a letter in another language ({bracketed}), while one is planned ({whilePlanned}), or if the difficulty has none ({healthy}), but after any other letter ({other})");
        var soon = Master.Schedule("Soon", Json.Array($$"""[{"do":"quest","name":"{{scan.Quests[0].defName}}"}]"""), NowTick + 60_000);
        string planning = Missing();
        PlanList.Remove(soon);
        log.Add(new LogLine { tick = NowTick - GenDate.TicksPerDay, text = $"Somebody: {Catalog.Illnesses.Keys.First().LabelCap}: Somebody is ill." });
        pastThreats.Add(new PastThreat { tick = NowTick - 8 * GenDate.TicksPerDay, what = "ManhunterPack", by = PastThreat.ByAi });
        for (int i = 0; i < 9; i++) Sent("Event" + i, 1);
        string stillOften = Missing();
        Find.TickManager.DebugSetTicksGame(NowTick + 5 * GenDate.TicksPerDay);
        string rested = Missing();
        Find.TickManager.DebugSetTicksGame(NowTick - 5 * GenDate.TicksPerDay);
        log.RemoveAll(line => line.text.StartsWith("[TraderCaravanArrival"));
        string rest = Missing();
        Check(!planning.Contains("quests (") && HasAll(planning, "illness (") && rest.StartsWith("Missing for long: quests (") && !rest.Contains("illness") && !rest.Contains("threats") && !rest.Contains("often:") && stillOften.Contains("often:") && !rested.Contains("often:"), $"each part goes once it is planned or has come: {planning} | {stillOften} | {rested} | {rest}");
        var fresh = Quest.MakeRaw();
        (fresh.name, fresh.root, fresh.appearanceTick) = ("Fresh", scan.Quests[0], NowTick - 5 * GenDate.TicksPerDay);
        Find.QuestManager.Add(fresh);
        string nothing = Missing();
        Find.QuestManager.Remove(fresh);
        Check(nothing == "", "and nothing is left to say after a new quest: " + nothing);
        Find.TickManager.DebugSetTicksGame(today);
        AccessTools.Field(typeof(DangerWatcher), "lastUpdateTick").SetValue(Map.dangerWatcher, -10000);
        Map.wealthWatcher.ForceRecount();
        foreach (var quest in offered) quest.hidden = false;
        log.Clear();
        log.AddRange(oldLog);
        pastThreats.Clear();
        pastThreats.AddRange(oldThreats);

        static void Due(string title, string why, params string[] steps) => Master.Schedule(title, Json.Array($"[{string.Join(",", steps)}]"), NowTick).why = why;
        Due("Salt and silk", "They bring medicine.", EventStep("TraderCaravanArrival", $",\"target\":\"home\",\"faction\":\"{PermanentEnemy().Name}\""));
        Due("The pale rider", "He returns the ring.", DelayStep(10), LetterStep("The pale rider", "He is here."));
        Due("Old friends", "They keep their word.", DelayStep(10), LetterStep("Old friends", "They are back."));
        var content = OurPeople.First();
        Mood(content, 0.9f);
        Due("Dark thoughts", "The long winter weighs on them.", $$"""{"do":"mental_break","who":"#{{content.thingIDNumber}}","name":"Wander_Sad"}""");
        yield return Ticks(120);
        Check(!InPlans("Salt and silk") && !InPlans("Dark thoughts") && !content.InMentalState && InPlans("The pale rider") && InPlans("Old friends"), "two events have failed, and two wait: " + LastDecision);
        PlanList.Remove(PlanTitled("The pale rider"));
        PlanTitled("Old friends").tick = NowTick;
        yield return Ticks(120);
        string came = PartOf(Report(), "ALREADY TOLD");
        Check(came.Contains(": Old friends: They keep their word.") && !came.Contains("Salt and silk") && !came.Contains("Dark thoughts") && !came.Contains("The pale rider"), $"an event is told once something of it came, not when it failed or was cancelled while it waited: {came}");

        int decided = Master.Decisions.Count;
        Master.Decide(new("Unwritten.TitleAndWhy", "The knot", "She came back."));
        Master.Decide(new("Unwritten.TitleAndWhy", (string)Find.Storyteller.def.LabelCap, "A quiet day."));
        Master.Decide(new("Unwritten.TitleAndWhy", (string)DefDatabase<StorytellerDef>.AllDefs.First(def => Catalog.IsOurs(def) && def != Find.Storyteller.def).LabelCap, "A loud day."));
        Master.Decide(new("Unwritten.TitleAndWhy", "Sonnet", "No answer."), problem: true);
        Master.Decide(new("Unwritten.TitleAndWhy", "The letter", "It is still on its way."));
        var delayed = Master.Schedule("The letter", Json.Array("""[{"do":"party"}]"""), NowTick + 60_000);
        string retold = PartOf(Report(), "ALREADY TOLD");
        PlanList.Remove(delayed);
        Set.service = "local";
        bool localTold = Report().Contains("ALREADY TOLD");
        Set.service = service;
        ((List<LogLine>)Master.Decisions).RemoveRange(decided, 5);
        Check(retold.Contains(": The knot: She came back.") && !retold.Contains("A quiet day.") && !retold.Contains("A loud day.") && !retold.Contains("No answer.") && !retold.Contains("still on its way") && !localTold, $"the AI sees the events it already told, without remarks, problems and what is still to come, and a local model doesn't: {retold}");

        const string Deal = """[{"do":"delay","hours":5},{"do":"letter","title":"A deal","text":"They want silver.","choices":[{"label":"Pay","if_not":"No.","steps":[{"do":"take_items","name":"Silver","amount":50},{"do":"chance","percent":60,"steps":[{"do":"event","name":"TraderCaravanArrival","strength":1}],"otherwise":[{"do":"goodwill","name":"Them","amount":-5}]}]},{"label":"Refuse","if_not":"","steps":[]}]}]""";
        var planned = Master.Schedule("The deal", Json.Array(Deal), NowTick + 60_000);
        string plans = PartOf(Report(), "ALREADY PLANNED");
        Check(plans.Contains("""The deal: 5h later, letter "A deal" with choices: "Pay" [take_items Silver x50, 60% chance [event TraderCaravanArrival] otherwise [goodwill Them -5]]; "Refuse" [nothing]"""), "a planned event says what is still to come: " + plans.Trim());
        var deep = Json.Array(Deal);
        for (int i = 0; i < 4; i++) deep = [new JsonObject { ["do"] = "chance", ["percent"] = 50, ["steps"] = deep.DeepClone(), ["otherwise"] = deep.DeepClone() }];
        Check(Steps.Summary(deep).Length <= 450 && Steps.Summary(deep).StartsWith("50% chance ["), "however much there is: " + Steps.Summary(deep));
        var scene = SceneUntil("Test");
        Steps.RunList([Json.Array(Deal)[1].DeepClone()], scene);
        string open = PartOf(Report(), "LETTERS THE PLAYER HAS NOT ANSWERED YET");
        Check(HasAll(open, "A deal (24h left)", "\"Pay\" [take_items Silver x50"), "and so does a letter that waits for an answer: " + open.Trim());
        Find.LetterStack.RemoveLetter(Letter("A deal"));

        yield return QuietPlan();
        var after = log.Count;
        foreach (var pawn in made.Where(pawn => !pawn.Dead)) Recover(pawn);
        WakeAll();
        int goodwill = outside.PlayerGoodwill;
        string rain = Rolls.PossibleWeather(Map).First(def => def != Map.weatherManager.curWeather).defName;
        Steps.RunList(JsonNode.Parse($$"""
            [{"do":"items","name":"Steel","amount":100},{"do":"take_items","name":"Steel","amount":1},{"do":"goodwill","name":"{{outside.Name}}","amount":-4},{"do":"mood","who":"#{{rich.thingIDNumber}}","amount":4,"hours":12,"text":"a good song"},
            {"do":"mood","who":"all","amount":-2,"hours":5,"text":"bad soup"},{"do":"weather","name":"{{rain}}","hours":6},{"do":"social_fight","who":"#{{wife.thingIDNumber}}","with":"#{{rival.thingIDNumber}}"}]
            """).AsArray(), scene);
        string told = string.Join(" / ", log.Skip(after).Select(entry => entry.text));
        Check(HasAll(told, "100 steel fell from the sky", "The colony paid ", $"went from {goodwill} to {outside.PlayerGoodwill}") && outside.PlayerGoodwill != goodwill && HasAll(told, $"Mood +4 for 12 hours for {Colony.Tag(rich)}: a good song", "Mood -2 for 5 hours for all ", $"The weather turned to {rain}", "came to blows"), "the log says what the steps did: " + told);
        Recover(wife);
        Recover(rival);
        Master.Hold("party", "test", new JsonObject { ["do"] = "party" }, "a party at home");
        after = log.Count;
        var decision = Answer("[]", $$""","cancel":[{{planned.id}}]""");
        decision["rolls"] = new JsonArray(new JsonObject { ["id"] = Master.Held.First(roll => roll.key == "test").id, ["action"] = "drop", ["why"] = "No time for it." });
        Say(decision);
        yield return PlanRound();
        told = string.Join(" / ", log.Skip(after).Select(entry => entry.text));
        Check(HasAll(told, "You cancelled \"The deal\"", "Prevented: a party at home. No time for it."), "and what became of its plans and of held rolls: " + told);

        var home = Map;
        var away = SecondColony();
        yield return 0;
        brother.DeSpawn();
        GenSpawn.Spawn(brother, away.Center, away);
        mother.DeSpawn();
        if (prisoner.Spawned) prisoner.DeSpawn(); // They may have escaped meanwhile.
        var infant = Young(DevelopmentalStage.Newborn);
        infant.DeSpawn();
        List<Pawn> travellers = [mother, prisoner, infant];
        if (ModsConfig.BiotechActive) travellers.Add(PawnGenerator.GeneratePawn(PawnKindDef.Named("Mech_Militor"), Faction.OfPlayer));
        var caravan = CaravanMaker.MakeCaravan(travellers, Faction.OfPlayer, Find.WorldGrid.Surface.GetClosestTile_NewTemp(home.Tile), true);
        var silver = ThingMaker.MakeThing(ThingDefOf.Silver);
        silver.stackCount = 77;
        CaravanInventoryUtility.GiveThing(caravan, silver);
        string places = PartOf(Report(), "OTHER PLACES WHERE THE PLAYER HAS PEOPLE");
        Check(HasAll(places, $"map{away.uniqueID}: ", "a colony. 1 colonists", $"caravan{caravan.ID}: ", Colony.Tag(mother), "Silver: 77", "Food for "), "every place with the player's people has its own line: " + places.Trim());
        Check(LineOf(brother).Contains($"at map{away.uniqueID}") && LineOf(mother).Contains($"with caravan{caravan.ID}") && !LineOf(wife).Contains("at home"), $"and the report says who is away: {LineOf(mother)}");
        Check(HasAll(places, Colony.Tag(prisoner) + " (prisoner)", ", 0 animals" + (ModsConfig.BiotechActive ? ", 1 mechs." : ".")) && !places.Contains("can't walk"), "with who is a prisoner and what is no animal, and a baby is not hurt: " + places.Trim());
        Check(LineOf(prisoner).Contains($"with caravan{caravan.ID}") && Colony.Person("#" + prisoner.thingIDNumber) == prisoner, "a prisoner in a caravan is still one of the player's people: " + LineOf(prisoner));
        Check(Look(Colony.Tag(mother)).Contains("Daughter: " + Colony.Tag(rich)), "somebody in a caravan can be looked up");
        if (ModsConfig.OdysseyActive)
        {
            var engine = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.GravEngine), away.Center + new IntVec3(12, 0, 0), away, WipeMode.Vanish);
            engine.SetFaction(Faction.OfPlayer);
            yield return Ticks(2); // The game remembers for one tick that there is none.
            Check(PartOf(Report(), "OTHER PLACES").Contains("A gravship is here: fuel 0 of "), "a gravship with its fuel: " + PartOf(Report(), "OTHER PLACES").Trim());
        }
        caravan.Destroy();
        foreach (var pawn in travellers) Find.WorldPawns.RemoveAndDiscardPawnViaGC(pawn); // The game sometimes fails on a pawn left alive without a caravan.
        foreach (var pawn in made)
        {
            if (pawn.Corpse != null) pawn.Corpse.Destroy();
            else if (pawn.Spawned) pawn.Destroy();
        }
        RemovePlace(away);
        Current.Game.CurrentMap = home;
        Set.peopleListed = listed;
        Check(Map == home && PartOf(Report(), "OTHER PLACES") == "", "one colony has no such list");
    }
}
#endif
