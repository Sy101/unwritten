using HarmonyLib;
using RimWorld.Planet;

namespace Unwritten;

public static partial class Steps
{
    private const int MaxStolenStacks = 20; // The game's stash room has 25 cells, some of them taken, and it destroys what finds no cell.
    private const int MedicineLeft = 2; // For each person.
    private const int DaysOfFoodLeft = 4;

    private static bool HideoutStands => Find.WorldObjects.Sites.Any(site => site.ID == GameMaster.Current.hideout);

    private static Phrase FindLoot(ThingDef def, int amount, Map map, out List<(Thing thing, int count)> loot)
    {
        loot = [];
        string name = Text.Clean(def.label, 40);
        var quests = Find.QuestManager.QuestsListForReading.Where(quest => !quest.Historical).ToList();
        // Quest parts, also those of mods, name what they ask for in a field.
        if (quests.SelectMany(quest => quest.PartsListForReading).Any(part => part.GetType().GetFields().Any(field => field.FieldType == typeof(ThingDef) && field.GetValue(part) == def)))
            return new("Unwritten.QuestNeedsItem", name);
        var needed = quests.SelectMany(quest => quest.QuestLookTargets).Select(target => target.Thing).ToHashSet();
        var stock = Colony.Stock(map, def).ToList();
        int carried = map.mapPawns.FreeColonistsSpawned.SelectMany(pawn => pawn.EquippedWornOrInventoryThings).Where(thing => thing.def == def).Sum(thing => thing.stackCount);
        int left = Math.Min(amount, (stock.Sum(thing => thing.stackCount) + carried) / 2);
        if (def.IsMedicine) left = Math.Min(left, Colony.Medicine(map) - MedicineLeft * Colony.People().Count);
        if (def.IsNutritionGivingIngestible && def.ingestible.HumanEdible)
            left = Math.Min(left, (int)((Briefing.DaysOfFood(map) - DaysOfFoodLeft) * Briefing.Eaten(map) / def.GetStatValueAbstract(StatDefOf.Nutrition)));
        float silver = GiftLimit(map);
        foreach (var thing in stock.Where(thing => !thing.IsRelic() && thing.questTags.NullOrEmpty() && !needed.Contains(thing)).OrderByDescending(thing => thing.MarketValue))
        {
            if (loot.Count == MaxStolenStacks) break;
            int count = Math.Min(Math.Min(left, thing.stackCount), (int)(silver / Math.Max(0.01f, thing.MarketValue)));
            if (count <= 0) continue;
            loot.Add((thing, count));
            left -= count;
            silver -= count * thing.MarketValue;
        }
        return loot.Count > 0 ? null : new("Unwritten.NothingToSteal", name);
    }

    // Winning the goods back is an attack on the thieves, which would break a truce.
    private static Phrase FindHideout(JsonObject step, Map map, int when, out Faction thief, out SitePartDef guards, out PlanetTile tile) =>
        FindCamp(new JsonObject { ["faction"] = step.Str("faction"), ["kind"] = "outpost" }, map, out thief, out guards, out tile)
        ?? (Truce.Running is { } truce && truce.faction == thief && when < truce.end ? TruceHolds(truce) : null);

    private static void CheckTheft(JsonObject step, Check check)
    {
        Words(step, true, check);
        Strength(step);
        Range(step, check, "hours", 120, 480, 240);
        Range(step, check, "amount", 1, 5000, 1);
        if (step.Str("tone") == "") step["tone"] = "bad";
        var item = Name(step, check, Items, "not an item");
        if (FindHideout(step, check.Map, check.Tick, out var thief, out _, out _) is { } problem) check.Fail(problem.English);
        else step["faction"] = thief.Name;
        if (check.Claimed.Contains("theft")) check.Fail("another planned event already is a theft, and there can be only one hideout with stolen goods at a time. Keep only one of the two");
        if (!check.Soon) return;
        if (HideoutStands) check.Fail(new Phrase("Unwritten.OneHideout").English);
        if (item == null) return;
        int amount = (int)(step.Num("amount") ?? 1);
        if (FindLoot(item, amount, check.Map, out var loot) is { } nothing) check.Fail(nothing.English);
        else if (loot.Sum(each => each.count) is var most && most < amount) check.Fail($"at most {most} {item.label} can be stolen now");
    }

    private static Outcome RunTheft(JsonObject step, Scene scene)
    {
        var stash = DefDatabase<SitePartDef>.GetNamed("ItemStash");
        if (HideoutStands) return scene.Fail(new("Unwritten.OneHideout"));
        if (FindLoot(Def<ThingDef>(step), (int)(step.Num("amount") ?? 1), scene.Map, out var loot) is { } nothing) return scene.Fail(nothing);
        if (FindHideout(step, scene.Map, Now, out var thief, out var guards, out var tile) is { } problem) return scene.Fail(problem);
        // The first part gives the place its look and the thieves' colour.
        var site = SiteMaker.MakeSite([guards, stash], tile, thief, threatPoints: Points(StorytellerUtility.DefaultSiteThreatPointsNow(), step, guards.minThreatPoints));
        site.customLabel = Phrase.Say("Unwritten.Hideout");
        int time = Hours(step.Num("hours") ?? 240);
        site.GetComponent<TimeoutComp>().StartTimeout(time);
        Find.WorldObjects.Add(site);
        scene.Master.hideout = site.ID;
        var part = site.parts.Find(part => part.def == stash);
        part.things = new ThingOwner<Thing>(part, oneStackOnly: false) { dontTickContents = true };
        foreach (var (thing, count) in loot) part.things.TryAdd(thing.SplitOff(count), canMergeWithExistingStacks: false);

        string what = Listed(part.things);
        scene.Master.Record($"{CleanName(thief.Name)} stole {Text.Clean(what, 120)} from {Text.Clean(scene.Map.Parent?.LabelCap ?? "the colony", 40)}. It is in their hideout nearby for {time / GenDate.TicksPerHour} hours", told: true);
        SendLetter(step.Str("title"), new Phrase("Unwritten.StolenLetter", Colony.ForPlayer(step.Str("text")), what, time.ToStringTicksToPeriod()), Tone(step), site, thief);
        return Outcome.Done;
    }

    private static string Listed(IList<Thing> things) => string.Join(", ", GenLabel.ThingsLabel(things, "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    [HarmonyPatch(typeof(Site), nameof(Site.Destroy))]
    private static class HideoutHook
    {
        // Before the game destroys what is still inside. Once somebody has been there, nothing is.
        private static void Prefix(Site __instance)
        {
            if (GameMaster.Current is not { } master || master.hideout != __instance.ID) return;
            master.hideout = -1;
            var lost = __instance.parts.Where(part => part.things != null).SelectMany(part => part.things).ToList();
            if (lost.Count == 0) master.Record("The player's people were at the hideout with the stolen goods. It is gone now", told: true);
            else SendLetter(new Phrase("Unwritten.GoodsGone.Title"), new Phrase("Unwritten.GoodsGone.Text", CleanName(__instance.Faction?.Name), Listed(lost)), LetterDefOf.NegativeEvent, about: __instance.Faction);
        }
    }
}
