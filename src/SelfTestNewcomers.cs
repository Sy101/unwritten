#if DEBUG
using RimWorld.Planet;

namespace Unwritten;

public partial class SelfTest
{
    private static IEnumerable WhoStays()
    {
        var teller = Find.Storyteller.def;
        var (byPeople, byDays) = (teller.populationIntentFactorFromPopCurve, teller.populationIntentFactorFromPopAdaptDaysCurve);
        void Room(bool room) => teller.populationIntentFactorFromPopCurve = [new CurvePoint(0, room ? 1 : 0)];
        teller.populationIntentFactorFromPopAdaptDaysCurve = [new CurvePoint(0, 1)];
        Room(true);
        var scan = new Scan();
        while (!scan.Tick()) yield return 0;
        var home = Find.FactionManager.AllFactionsVisible.First(faction => faction.Name == "Southern League");
        var made = new List<Pawn>();
        int Errors() => Log.Messages.Count(message => message.type == LogMessageType.Error);
        int errors = Errors();

        string Person(string more, string title = "A new face") => $$"""{"do":"person","title":"{{title}}","text":"Somebody stands at the gate."{{more}}}""";
        (JsonArray steps, string problems) Checked(string steps, bool inChoice = false)
        {
            var list = Json.Array($"[{steps}]");
            var check = new Check(scan, Map) { At = "test", InChoice = inChoice };
            Steps.CheckList(list, check);
            return (list, string.Join("; ", check.Errors));
        }
        void Refused(string steps, string what, string because) => Check(Checked(steps).problems is var problems && problems.Contains(because), $"{what}: {problems}");
        void Run(JsonArray steps) => Steps.RunList(steps, new Scene(Master, Map, new Planned { title = "Who stays", giveUpTick = NowTick }));
        List<Pawn> Here() => Map.mapPawns.AllPawns.Concat(Map.listerThings.ThingsInGroup(ThingRequestGroup.ThingHolder).OfType<IThingHolder>().SelectMany(holder => ThingOwnerUtility.GetAllThingsRecursively(holder)).OfType<Pawn>()).Distinct().ToList();
        Pawn Comes(string more, string title = "A new face")
        {
            while (Letter(title) is { } old) Find.LetterStack.RemoveLetter(old);
            var here = Here();
            var (steps, problems) = Checked(Person(more, title));
            if (problems != "") Check(false, $"{more} is accepted: {problems}");
            Run(steps);
            var came = Here().Except(here).Where(pawn => pawn.RaceProps.Humanlike).ToList();
            made.AddRange(came);
            Check(came.Count == 1, $"one person comes for {more}: {came.Count}, {Master.Decisions.LastOrDefault()?.text}");
            return came.FirstOrDefault();
        }
        int Told(Pawn pawn, string what) => Master.Log.Count(line => line.told && line.text == $"{Colony.Tag(pawn)} {what}");

        var surgeon = Comes(""","name":"Mara Quill","age":67,"gender":"female","skill":"medicine","amount":11,"trait":"iron-willed","faction":"Southern League" """);
        if (surgeon == null) yield break;
        var letter = Letter("A new face") as ChoiceLetter;
        Check(surgeon.IsFreeColonist && surgeon.Spawned && surgeon.gender == Gender.Female && surgeon.Name.ToStringFull.Contains("Mara") && surgeon.LabelShort == "Mara" && ((NameTriple)surgeon.Name).Last == "Quill", $"she joins under her name: {surgeon.Name.ToStringFull}, {surgeon.Faction}");
        Check(surgeon.skills.GetSkill(SkillDefOf.Medicine).Level == 11 && surgeon.story.traits.allTraits.Any(trait => trait.def.defName == "Nerves" && trait.Degree == 2), $"with the skill and the trait she was given: {surgeon.skills.GetSkill(SkillDefOf.Medicine).Level}, {string.Join(", ", surgeon.story.traits.allTraits.Select(trait => trait.Label))}");
        Check(surgeon.def == ThingDefOf.Human && surgeon.ageTracker.AgeBiologicalYears == 67 && !surgeon.relations.RelatedToAnyoneOrAnyoneRelatedToMe, $"she is a human of her age without relatives here: {surgeon.ageTracker.AgeBiologicalYears}");
        Check(letter != null && letter.lookTargets.PrimaryTarget.Thing == surgeon && letter.relatedFaction == home && letter.Text.Resolve().Contains("Mara Quill"), $"the letter shows who came and says the name if the AI didn't: {letter?.Text.Resolve()}");
        Check(Told(surgeon, "joined the colony") == 1 && Master.Log.Count(line => line.text.Contains(Colony.Tag(surgeon))) == 1, "and it is recorded once");

        var curly = Comes(""","name":"Ka’ra D’Arcy" """, "A curly name");
        Check(curly?.Name is NameTriple { First: "Ka’ra", Last: "D’Arcy" }, $"every apostrophe stays in a name: {curly?.Name.ToStringFull}");

        var captive = Comes(""","prisoner":true,"trait":"abrasive","name":"Bram" """, "A captive");
        Check(captive != null && captive.IsPrisonerOfColony && captive.Downed && captive.guest.Recruitable && captive.equipment.Primary == null && captive.LabelShort == "Bram" && captive.story.traits.HasTrait(TraitDef.Named("Abrasive")) && Told(captive, "became the colony's prisoner") == 1,
            $"somebody is handed over as a prisoner, asleep and unarmed: {captive?.Name.ToStringFull}, {captive?.guest.GuestStatus}");
        for (int i = 0; i < 12; i++)
        {
            string trait = ((string[])["pyromaniac", "volatile", "industrious", "wimp"])[i % 4];
            var any = Comes($$""","skill":"{{((string[])["Shooting", "Cooking", "Intellectual"])[i % 3]}}","amount":12,"trait":"{{trait}}" """, "Another " + i);
            Check(any != null && any.def == ThingDefOf.Human && any.genes?.Xenotype is null or { defName: "Baseliner" } && any.skills.skills.Any(skill => skill.Level == 12) && any.story.traits.allTraits.Any(each => each.CurrentData.untranslatedLabel == trait), $"others fit too: {trait}, {any?.Name}");
        }
        var difficulty = Find.Storyteller.difficulty;
        bool none = difficulty.noBabiesOrChildren;
        difficulty.noBabiesOrChildren = false;
        foreach (int age in (int[])[0, 2, 3, 8, 12, 13, 17, 95])
        {
            if (age < Steps.MinAge) continue;
            string more = age < 3 ? ""","skill":"Medicine","trait":"kind" """ : ""","skill":"Shooting","amount":6,"trait":"kind" """;
            foreach (string from in (string[])["", ""","faction":"Southern League" """, ""","prisoner":true"""])
            {
                var any = Comes($$""","age":"{{age}}"{{more}}{{from}}""", $"Aged {age}{from.Length}");
                Check(any?.ageTracker.AgeBiologicalYears == age && (age < 3 || (any.skills.GetSkill(SkillDefOf.Shooting) is var shooting && shooting.Level == Math.Max(6, shooting.Aptitude) && any.story.traits.HasTrait(TraitDefOf.Kind))), $"every age can come: {age}{from}, {any?.ageTracker.AgeBiologicalYears}, {any?.skills.GetSkill(SkillDefOf.Shooting).Level}, {any?.skills.GetSkill(SkillDefOf.Shooting).Aptitude}, {string.Join(", ", any?.story.traits.allTraits.Select(trait => trait.Label) ?? [])}");
                any?.Destroy();
            }
        }
        if (ModsConfig.BiotechActive) Refused(Person(""","age":8,"skill":"Intellectual" """), "a skill must be possible at that age", "at the age of 8");
        Refused(Person(""","age":-1"""), "nor can an age be below zero", "age must be from");
        if (ModsConfig.BiotechActive) Refused(Person(""","age":8,"trait":"gay" """), "nor is a child given an orientation", "before the age of 13");
        var late8 = Checked(Person(""","age":8"""), inChoice: true).steps;
        difficulty.noBabiesOrChildren = true;
        var nobody = Here();
        Run(late8);
        Check(!Here().Except(nobody).Any(pawn => pawn.RaceProps.Humanlike) && Letter("Who stays") != null, "nor do they if the player decides so while they are on their way, and the player hears it");
        if (Letter("Who stays") is { } told) Find.LetterStack.RemoveLetter(told);
        Refused(Person(""","age":9"""), "children can't come where the player wants none", "age must be from 13 to 100");
        Check(Briefing.Write(Master, scan, Map, out _).Contains("Somebody new may join, aged 13 or more."), "and the report says so");
        difficulty.noBabiesOrChildren = none;
        Check(Errors() == errors, "nobody causes an error: " + string.Join(" | ", Log.Messages.Where(message => message.type == LogMessageType.Error).Skip(errors).Select(message => message.text.Split('\n')[0])));

        Refused("""{"do":"person"}""", "a person needs words", "needs a title and a text");
        Refused(Person(""","skill":"surgery" """), "a skill must exist", "is no skill. Skills: ");
        Refused(Person(""","skill":"Medicine","amount":19"""), "and has a limit", "12");
        Refused(Person(""","trait":"iron willd" """), "so must a trait", "iron-willed");
        var (groups, basic) = (home.def.pawnGroupMakers, home.def.basicMemberKind);
        (home.def.pawnGroupMakers, home.def.basicMemberKind) = (null, PawnKindDefOf.Muffalo);
        Refused(Person(""","faction":"Southern League" """), "a faction without humans can't send one", "has no people");
        (home.def.pawnGroupMakers, home.def.basicMemberKind) = (groups, basic);
        Refused(Person(""","gender":"robot" """), "a gender is male or female", "gender must be");
        Refused(Person(""","name":"Mara Quill" """), "nobody comes twice", "is called that already");
        Refused(Person(""","who":"Mara Quill" """), "who is here can't come home", "can't come home now");
        Refused(Person(""","who":"Nobody Atall" """), "nor who doesn't exist", "nobody is called");
        Refused(Person("") + "," + Person(""), "only one comes", "only one person");
        Refused(Person("") + "," + $$"""{"do":"chance","percent":50,"steps":[{{Person("")}}]}""", "also with luck", "only one person");
        string either = $$"""{"do":"chance","percent":50,"steps":[{{Person("")}}],"otherwise":[{{Person("")}}]}""";
        Check(Checked(either).problems == "", "but each branch may have its own: " + Checked(either).problems);

        var planned = Checked($$"""{"do":"letter","title":"A stranger asks","text":"Take them in?","choices":[{"label":"Yes","if_not":"They went elsewhere.","steps":[{{Person(""","name":"Odo" """, "Odo is here")}}]},{"label":"No","steps":[]}]}""");
        Run(planned.steps);
        var asks = Letter("A stranger asks") as ChoiceLetter_Story;
        Check(planned.problems == "" && asks != null, "somebody can ask to be taken in: " + planned.problems);
        var before = Here();
        asks?.Choices.First().action();
        yield return Ticks(120);
        var odo = Here().Except(before).FirstOrDefault(pawn => pawn.LabelShort == "Odo");
        if (odo != null) made.Add(odo);
        Check(odo?.IsFreeColonist == true && Letter("Odo is here") != null, "and comes when the player says yes");
        var silent = Checked(Person(""), inChoice: true).steps;
        Room(false);
        Refused(Person(""), "nobody new while the colony has enough people", "enough people for now");
        Check(Briefing.Write(Master, scan, Map, out _).Contains("Nobody new may join for now."), "and the report says so");
        before = Here();
        Run(silent);
        Check(Here().Except(before).All(pawn => !pawn.RaceProps.Humanlike) && Letter("Who stays") != null, "nor later, and the player who said yes hears that nobody came");

        var enemy = Find.FactionManager.AllFactionsVisible.First(faction => faction.HostileTo(Faction.OfPlayer) && faction.def.humanlikeFaction);
        Pawn Lost(string name)
        {
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true, canGeneratePawnRelations: false));
            pawn.Name = new NameTriple(name, name, "Vale");
            GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(Map.Center, Map, 8), Map);
            made.Add(pawn);
            return pawn;
        }
        void LongGone(Pawn pawn) => pawn.becameWorldPawnTickAbs -= 4 * GenDate.TicksPerDay;
        Pawn taken = Lost("Tilda"), turned = Lost("Ulric"), left = Lost("Wenna"), gone = Lost("Xaver");
        yield return Ticks(200); // The game only notes now and then who belongs to the colony.
        enemy.kidnapped.Kidnap(taken, null);
        enemy.kidnapped.Kidnap(turned, null);
        turned.SetFaction(enemy);
        left.DeSpawn();
        left.SetFaction(null);
        Find.WorldPawns.PassToWorld(left);
        Refused(Person($$""","who":"#{{taken.thingIDNumber}}" """), "a loss lasts a few days", "has not been gone for 3 days yet");
        Check(Checked("""{"do":"delay","hours":80},""" + Person($$""","who":"#{{taken.thingIDNumber}}" """)).problems == "", "delays count");
        foreach (var pawn in (Pawn[])[taken, turned, left])
        {
            LongGone(pawn);
            string name = pawn.LabelShort;
            var back = Comes($$""","who":"{{name}} Vale","skill":"Medicine","prisoner":true""", name + " returns");
            Check(back == pawn && pawn.IsFreeColonist && !pawn.IsPrisoner && !Find.WorldPawns.Contains(pawn) && !enemy.kidnapped.KidnappedPawnsListForReading.Contains(pawn) && Told(pawn, "came home") == 1 && (Letter(name + " returns") as ChoiceLetter)?.lookTargets.PrimaryTarget.Thing == pawn,
                $"{name} comes home for good, even while nobody new may join: {pawn.Faction}, {Master.Decisions.LastOrDefault()?.text}");
        }
        enemy.kidnapped.Kidnap(gone, null);
        LongGone(gone);
        var late = Checked(Person($$""","who":"#{{gone.thingIDNumber}}" """, "Xaver returns"), inChoice: true);
        gone.Kill(null);
        Run(late.steps);
        Check(late.problems == "" && Letter("Xaver returns") == null && LastDecision.Contains("can't come home now"), $"who died meanwhile doesn't: {late.problems} {LastDecision}");
        Check(Errors() == errors, "no homecoming causes an error either");

        yield return Ticks(60);
        foreach (var pawn in made.Where(pawn => !pawn.Destroyed)) pawn.Destroy();
        (teller.populationIntentFactorFromPopCurve, teller.populationIntentFactorFromPopAdaptDaysCurve) = (byPeople, byDays);
    }
}
#endif
