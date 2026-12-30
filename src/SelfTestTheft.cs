#if DEBUG
using RimWorld.Planet;

namespace Unwritten;

public partial class SelfTest
{
    private static IEnumerable Theft()
    {
        GameDataSaveLoader.SaveGame("before theft"); // Loaded at the end, so the next tests get the same stores back.
        foreach (var site in Find.WorldObjects.Sites.ToList()) site.Destroy();
        foreach (var letter in LetterList.ToList()) Find.LetterStack.RemoveLetter(letter);
        var knives = Colony.Faction("Red Knives");
        var knife = ThingDef.Named("MeleeWeapon_Knife");
        var center = OurPeople.First().Position;
        var scan = new Scan();
        while (!scan.Tick()) yield return 0;

        void Empty(Predicate<ThingDef> which) { foreach (var thing in Map.listerThings.AllThings.Where(thing => thing.def.category == ThingCategory.Item && which(thing.def)).ToList()) thing.Destroy(); }
        int Count(ThingDef def) => Colony.Stock(Map, def).Sum(thing => thing.stackCount);
        Thing Put(ThingDef def, int count = 1)
        {
            var thing = PlaceNear(def, count, center, Map);
            thing.SetForbidden(false, false);
            return thing;
        }
        Thing Forge(QualityCategory quality, int hitPoints)
        {
            var thing = ThingMaker.MakeThing(knife, ThingDefOf.Plasteel);
            thing.TryGetComp<CompQuality>().SetQuality(quality, ArtGenerationContext.Colony);
            thing.HitPoints = hitPoints;
            GenPlace.TryPlaceThing(thing, center, Map, ThingPlaceMode.Near);
            thing.SetForbidden(false, false);
            return thing;
        }
        JsonObject Steal(ThingDef def, int amount, int hours = 200) => new() { ["do"] = "theft", ["name"] = def.defName, ["amount"] = amount, ["faction"] = "Red Knives", ["hours"] = hours, ["title"] = "Block theft", ["text"] = "Tracks lead east." };
        string Problems(JsonObject step, bool later = false)
        {
            var check = new Check(scan, Map) { At = "test", InChoice = later };
            JsonArray steps = [step];
            Steps.CheckList(steps, check);
            steps.Clear();
            return string.Join("; ", check.Errors);
        }
        void Refused(JsonObject step, string because, string what) => Check(Problems(step) is var problems && problems.Contains(because), $"{what}: {problems}");
        void Run(JsonObject step) => Steps.RunList([step.DeepClone()], new Scene(Master, Map, new Planned { title = "Thieves", giveUpTick = NowTick }));
        Site Hideout() => Find.WorldObjects.Sites.FirstOrDefault(site => site.ID == Master.hideout);
        List<Thing> Inside(Site site) => site.parts.SelectMany(part => part.things ?? (IEnumerable<Thing>)[]).ToList();
        string Look(Thing thing) => $"{thing.thingIDNumber} {thing.LabelNoCount} {thing.Stuff?.defName} {thing.HitPoints} {thing.stackCount} {thing.TryGetComp<CompQuality>()?.Quality} {thing.TryGetComp<CompArt>()?.Title}";

        Empty(def => def == knife);
        var fine = Forge(QualityCategory.Excellent, 41);
        Refused(Steal(knife, 1), "too few", "the only one of its kind is not stolen");
        Check(Problems(Steal(knife, 1), later: true) == "", "but who knows what the colony has later");
        var bearer = OurPeople.First(pawn => pawn.equipment != null);
        bearer.equipment.DestroyAllEquipment();
        var worn = ThingMaker.MakeThing(knife, ThingDefOf.Plasteel);
        bearer.equipment.AddEquipment((ThingWithComps)worn);
        Check(Problems(Steal(knife, 1)) == "", "what somebody carries counts as what the colony has: " + Problems(Steal(knife, 1)));
        Refused(Steal(knife, 2), "at most 1 ", "no more than half may go");
        Master.StartTruce(knives, NowTick + GenDate.TicksPerDay);
        Check(knives.HostileTo(Faction.OfPlayer), "the thieves are enemies");
        Refused(Steal(knife, 1), "there is a truce with Red Knives", "nobody steals during their own truce");
        Master.Truces.Clear();
        fine.questTags = ["test"];
        Refused(Steal(knife, 1), "can be stolen", "what a quest watches stays, and so does what somebody carries");
        fine.questTags = null;
        var wanted = Quest.MakeRaw();
        wanted.AddPart(new QuestPart_BegForItems { thingDef = knife });
        Find.QuestManager.Add(wanted);
        Refused(Steal(knife, 1), "a quest needs", "so does what a quest asks for");
        Find.QuestManager.Remove(wanted);
        if (ModsConfig.IdeologyActive && Faction.OfPlayer.ideos?.PrimaryIdeo is { } ideo && fine.TryGetComp<CompStyleable>() is { } style)
        {
            var relic = (Precept_Relic)PreceptMaker.MakePrecept(DefDatabase<PreceptDef>.AllDefs.First(def => typeof(Precept_Relic).IsAssignableFrom(def.preceptClass)));
            relic.ideo = ideo;
            style.SourcePrecept = relic;
            Check(fine.IsRelic(), "the test has a relic");
            Refused(Steal(knife, 1), "can be stolen", "and a relic");
            style.SourcePrecept = null;
        }
        Refused(new JsonObject { ["do"] = "theft", ["name"] = knife.defName, ["title"] = "t", ["text"] = "t" }, "faction", "a theft needs a thief");
        var brief = Steal(knife, 1, hours: 5);
        Refused(brief, "hours must be", "the player gets time to come");

        Put(ThingDefOf.Plasteel, 100);
        string steal = Steal(knife, 1).ToJsonString(), stealMore = Steal(ThingDefOf.Plasteel, 5).ToJsonString();
        yield return OnlyOnePlanned(steal, stealMore, "another planned event already is a theft");
        Check(Mistakes(Json.Array($"[{steal},{stealMore}]"), new Check(scan, Map)).Any(problem => problem.Contains("only one theft")), "nor are there two in one event");
        Check(Mistakes(Json.Array($"[{ChanceStep(50, steal, stealMore)}]"), new Check(scan, Map)).Count == 0, "but either of two may happen");

        int people = Colony.People().Count;
        Empty(def => def.IsMedicine);
        Put(ThingDefOf.MedicineHerbal, 2 * people + 3);
        Refused(Steal(ThingDefOf.MedicineHerbal, 60), "at most 3 ", "enough medicine for everybody stays");
        Empty(def => def.IsNutritionGivingIngestible && def.ingestible.HumanEdible);
        Put(ThingDefOf.MealSimple, 10);
        Map.resourceCounter.UpdateResourceCounts();
        Refused(Steal(ThingDefOf.MealSimple, 1), "can be stolen", "the last food stays");

        Put(ThingDefOf.Gold, 400);
        float limit = Steps.GiftLimit(Map);
        var rich = Steal(ThingDefOf.Gold, 200);
        int most = Math.Min(Count(ThingDefOf.Gold) / 2, (int)(limit / ThingDefOf.Gold.BaseMarketValue));
        Check(most >= 200 || Problems(rich).Contains($"at most {most} "), $"nothing worth more than a gift: {most} for {limit:0}, {Problems(rich)}");

        var nowhere = Steal(knife, 1);
        nowhere["if_not"] = "They were caught.";
        knives.defeated = true;
        Run(nowhere);
        knives.defeated = false;
        Check(fine.Spawned && Master.hideout == -1 && Letter("Block theft") == null && Letter("Thieves") is ChoiceLetter { Text: var excuse } && excuse.Resolve() == "They were caught.", "without a hideout nothing is taken, and the player reads why: " + LastDecision);

        string before = Look(fine);
        var step = Steal(knife, 3);
        step.Remove("tone");
        Problems(step);
        Run(step);
        var hideout = Hideout();
        Check(hideout != null && !fine.Spawned && Inside(hideout).SequenceEqual([fine]) && Look(fine) == before && bearer.equipment.Primary == worn, $"the best one goes into the hideout as it is, and less than planned if there is less: {before}");
        Check(hideout.Faction == knives && hideout.ActualThreatPoints > 0 && hideout.GetComponent<TimeoutComp>().TicksLeft == Steps.Hours(200) && hideout.GetInspectString() is var shown && shown.Contains("8.3 days"), "it has guards, and shows how long it stays: " + hideout.LabelCap + " / " + hideout.GetInspectString().Replace("\n", " / "));
        Check(Letter("Block theft") is ChoiceLetter letter2 && letter2.lookTargets.PrimaryTarget.WorldObject == hideout && letter2.def == LetterDefOf.NegativeEvent && letter2.Text.Resolve() is var told && told.StartsWith("Tracks lead east.") && told.Contains(fine.LabelNoCount, StringComparison.OrdinalIgnoreCase) && told.Contains("8.3 days"), "the letter says what is gone and how long there is time: " + ((ChoiceLetter)Letter("Block theft"))?.Text.Resolve().Replace("\n", " / "));
        Check(Master.Log.Any(line => line.told && line.text.StartsWith("Red Knives stole ") && line.text.Contains(fine.LabelNoCount, StringComparison.OrdinalIgnoreCase)), "the log has it: " + Master.Log.LastOrDefault(line => line.text.Contains(" stole "))?.text);
        Check(Briefing.Write(Master, scan, Map, out _).Contains("ideout with stolen goods"), "the AI reads in its report where it lies");
        Put(ThingDefOf.Steel, 75);
        Refused(Steal(ThingDefOf.Steel, 5), "already is a hideout", "one theft at a time");
        int steel = Count(ThingDefOf.Steel);
        Run(Steal(ThingDefOf.Steel, 5));
        Check(Count(ThingDefOf.Steel) == steel && Find.WorldObjects.Sites.Count == 1, "also when it happens");

        yield return Ticks(60); // Animals that were eating what is gone have to notice, or their jobs break when they are loaded.
        GameDataSaveLoader.SaveGame("unwritten-theft");
        yield return Load("unwritten-theft");
        hideout = Hideout();
        Check(hideout != null && Inside(hideout) is [var kept] && Look(kept) == before, "after loading it is still there: " + string.Join("; ", hideout == null ? [] : Inside(hideout).Select(Look)));

        Map Visit(Site site)
        {
            var map = GetOrGenerateMapUtility.GetOrGenerateMap(site.Tile, site.PreferredMapSize, null);
            var scout = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
            GenSpawn.Spawn(scout, CellFinder.RandomEdgeCell(map), map);
            return map;
        }
        void Leave(Site site)
        {
            foreach (var pawn in site.Map.mapPawns.FreeColonistsSpawned.ToList()) pawn.Destroy();
            site.CheckRemoveMapNow();
        }
        string There(Map map, Func<Thing, bool> which) => string.Join("; ", map.listerThings.AllThings.Where(which).Select(Look));
        int id = int.Parse(before.Split(' ')[0]);
        var field = Visit(hideout);
        int guards = field.mapPawns.AllPawnsSpawned.Count(pawn => pawn.Faction?.Name == "Red Knives");
        Check(There(field, thing => thing.thingIDNumber == id) == before && Inside(hideout).Count == 0 && guards > 0, $"on its map the same thing lies there once, with {guards} guards: {There(field, thing => thing.thingIDNumber == id)}");
        GameDataSaveLoader.SaveGame("unwritten-theft");
        yield return Load("unwritten-theft");
        hideout = Hideout();
        Check(hideout?.Map != null && There(hideout.Map, thing => thing.thingIDNumber == id) == before && Inside(hideout).Count == 0, "and after loading there");
        Leave(hideout);
        Check(hideout.Destroyed && Master.hideout == -1 && Letter("stolen goods are gone") == null && Master.Log[^1].text.Contains("were at the hideout"), "once somebody was there, nothing is reported as lost: " + Master.Log[^1].text);

        center = OurPeople.First().Position;
        knife = ThingDef.Named("MeleeWeapon_Knife");
        for (int i = 0; i < 44; i++)
        {
            var poor = Forge(QualityCategory.Awful, 5);
            poor.SetStuffDirect(ThingDefOf.WoodLog);
        }
        Run(Steal(knife, 30));
        hideout = Hideout();
        var many = hideout == null ? [] : Inside(hideout).Select(thing => thing.thingIDNumber).ToHashSet();
        if (hideout != null)
        {
            field = Visit(hideout);
            int found = field.listerThings.AllThings.Count(thing => many.Contains(thing.thingIDNumber));
            Check(many.Count == 20 && found == many.Count, $"no more is stolen than the hideout has room for: {many.Count} stolen, {found} there");
            Leave(hideout);
        }
        else Check(false, "many small things can be stolen: " + LastDecision);

        Put(ThingDefOf.Steel, 75);
        steel = Count(ThingDefOf.Steel);
        Run(Steal(ThingDefOf.Steel, 5, 120));
        hideout = Hideout();
        Check(Count(ThingDefOf.Steel) == steel - 5 && Inside(hideout).Sum(thing => thing.stackCount) == 5, $"part of a stack can be stolen: {steel} to {Count(ThingDefOf.Steel)}");
        var lost = Inside(hideout);
        hideout.GetComponent<TimeoutComp>().StartTimeout(5);
        yield return Ticks(100);
        Check(hideout.Destroyed && lost.All(thing => thing.Destroyed) && Master.hideout == -1 && Letter("stolen goods are gone") is ChoiceLetter { Text: var gone } && gone.Resolve().Contains("Steel x5") && gone.Resolve().Contains("Red Knives"), "when the time is up it is gone for good, and the player hears of it: " + (Letter("stolen goods are gone") as ChoiceLetter)?.Text.Resolve().Replace("\n", " / "));
        yield return Load("before theft");
    }
}
#endif
