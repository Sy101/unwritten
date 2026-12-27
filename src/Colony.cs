using System.Text.RegularExpressions;
using RimWorld.Planet;

namespace Unwritten;

internal static class GameTime
{
    public static int Now => Find.TickManager.TicksGame;
}

public static class Colony
{
    public static Map Home =>
        Find.Maps.Where(map => map.IsPlayerHome).OrderByDescending(map => map.mapPawns.FreeColonistsSpawnedCount).FirstOrDefault()
        ?? Find.Maps.Find(Lived);

    public static Map HomeOf(int mapId) => Find.Maps.Find(map => map.uniqueID == mapId && Lived(map)) ?? Home;

    internal static bool Lived(Map map) => map.IsPlayerHome || (!map.IsPocketMap && map.mapPawns.FreeColonistsSpawnedCount > 0);

    public static List<(string key, IIncidentTarget target)> Places(Map home = null)
    {
        home ??= Home;
        var places = new List<(string, IIncidentTarget)>();
        if (home != null) places.Add(("home", home));
        places.AddRange(Find.Maps.Where(map => map != home && !map.IsPocketMap && Lived(map))
            .Take(2).Select(map => ("map" + map.uniqueID, (IIncidentTarget)map)));
        places.AddRange(Find.WorldObjects.Caravans.Where(caravan => caravan.IsPlayerControlled)
            .Take(2).Select(caravan => ("caravan" + caravan.ID, (IIncidentTarget)caravan)));
        places.Add(("world", Find.World));
        return places;
    }

    public static IIncidentTarget Place(string key, Map home) =>
        Find.Maps.Find(map => key == "map" + map.uniqueID && Lived(map)) ?? Places(home).FirstOrDefault(place => place.key == key).target;

    public static List<Pawn> People() =>
        PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_Colonists
            .Concat(PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_PrisonersOfColony.Where(pawn => !pawn.guest.Released)).Where(pawn => pawn.RaceProps.Humanlike).Distinct().ToList();

    public static List<Pawn> Guests() => Find.Maps.SelectMany(map => map.mapPawns.AllPawns)
        .Where(pawn => pawn.RaceProps.Humanlike && !pawn.Dead && pawn.HostFaction == RimWorld.Faction.OfPlayer && !pawn.IsPrisoner && !pawn.IsColonist).ToList();

    // Slaves in a breakdown or on the run, and ghouls. The AI reads about them, but no step may be about them.
    public static IEnumerable<Pawn> NotForSteps() => PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction
        .Where(pawn => pawn.RaceProps.Humanlike && !pawn.IsColonist && (pawn.IsSlave || pawn.IsColonySubhuman && pawn.mutant.Def.canBeDrafted));

    public const string Downed = "downed";

    // The game also counts babies as downed, and those in deathrest or under anaesthetic.
    public static string WhyDown(Pawn pawn) =>
        !pawn.Downed || pawn.DevelopmentalStage.Baby() ? null
        : pawn.Deathresting && !SanguophageUtility.ShouldBeDeathrestingOrInComaInsteadOfDead(pawn) ? "in deathrest"
        : pawn.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.Anesthetic) is { } drug && drug.CurStageIndex == drug.def.stages.Count - 1 ? "under anaesthetic" // The stages before leave people awake.
        : Downed;

    public static bool IsOurs(Pawn pawn) =>
        pawn != null && pawn.Spawned && !pawn.Dead && pawn.RaceProps.Humanlike && (pawn.IsColonist || pawn.IsPrisonerOfColony);

    public static string Tag(Pawn pawn) => $"{Text.Clean(pawn.LabelShort, 30)} #{pawn.thingIDNumber}";

    public static string ForPlayer(string text) => Regex.Replace(text, @" ?(?:[(（]#(?<id>\d+)[)）]|#(?<id>\d+))", match =>
    {
        string tag = "#" + match.Groups["id"].Value, before = text[..match.Index];
        List<Pawn> people = [.. People(), .. Guests(), .. NotForSteps()];
        var pawn = people.Concat(AllKnown).FirstOrDefault(pawn => pawn != null && "#" + pawn.thingIDNumber == tag);
        string name = pawn == null ? "" : Text.Clean(pawn.LabelShort, 30);
        // Those in a grave are not in the game's lists, but the history has them.
        var names = pawn != null ? Regex.Split(pawn.Name?.ToStringFull ?? "", @"\W+").Append(name)
            : GameMaster.Current?.History.Where(line => line.lasting && line.text.Contains(tag)).SelectMany(line => Regex.Matches(line.text, $@"\w+(?= {tag}(?!\d))")).Select(found => found.Value) ?? [];
        if (names.Any(each => Text.EndsWithName(before, each))) return "";
        // Only our own people, because somebody far away may have a low number, such as the one of "room #5".
        return !people.Contains(pawn) ? match.Value : match.Value[0] == ' ' ? " " + name : name;
    });

    public static string ForPlayer(Phrase phrase) => phrase.Saved == "" ? ForPlayer(phrase.English) : phrase.Shown;

    private static IEnumerable<Pawn> AllKnown => PawnsFinder.All_AliveOrDead
        .Concat(Find.Maps.SelectMany(map => map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse)).OfType<Corpse>().Select(corpse => corpse.InnerPawn));

    public static List<Pawn> Anyone(string who)
    {
        if (Regex.Match(who, @"#(\d+)\s*$") is { Success: true } match)
            return People().Concat(AllKnown).Where(pawn => pawn != null && pawn.thingIDNumber.ToString() == match.Groups[1].Value).Take(1).ToList();
        string plain = Text.Plain(who);
        if (plain == "") return [];
        IEnumerable<Pawn>[] circles =
        [
            People(), Find.Maps.SelectMany(map => map.mapPawns.AllPawns), Find.FactionManager.AllFactionsVisible.Select(faction => faction.leader),
            AllKnown.Where(pawn => pawn?.relations?.RelatedToAnyoneOrAnyoneRelatedToMe == true), AllKnown,
        ];
        return circles.Select(circle => circle.Where(pawn => pawn != null && IsCalled(pawn, plain)).Distinct().ToList()).FirstOrDefault(found => found.Count > 0) ?? [];
    }

    private static bool IsCalled(Pawn pawn, string plain) => Text.IsPlain(pawn.LabelShort, plain) || (pawn.Name != null && Text.IsPlain(pawn.Name.ToStringFull, plain))
        || (pawn.Name is NameTriple name && (Text.IsPlain(name.First, plain) || Text.IsPlain(name.Last, plain) || Text.IsPlain(name.First + name.Last, plain)));

    public static Pawn Person(string who)
    {
        var people = People();
        int hash = who.LastIndexOf('#');
        if (hash >= 0 && int.TryParse(who[(hash + 1)..].Trim(), out int id)) return people.Find(pawn => pawn.thingIDNumber == id);
        var named = people.Where(pawn => Text.Plain(pawn.LabelShort) == Text.Plain(who)).ToList();
        return named.Count == 1 ? named[0] : null;
    }

    public static IEnumerable<Faction> Factions => Find.FactionManager.AllFactionsVisible.Where(faction => !faction.IsPlayer && faction.HasName);

    public static Faction Faction(string name) => name == "" ? null :
        Factions.OrderByDescending(faction => Text.Likeness(faction.Name, name)).FirstOrDefault(faction => Text.Likeness(faction.Name, name) >= 0.8f);

    public static Faction Faction(string name, out Phrase problem)
    {
        var found = Faction(name);
        problem = found != null ? null
            : Text.Likeness(RimWorld.Faction.OfPlayer.Name, name) >= 0.8f ? "that is the player's own faction. What others think of the player only changes with goodwill"
            : Alike(new("Unwritten.NoSuchFaction", Text.Clean(name, 40)), name, Factions.Select(faction => faction.Name));
        return found;
    }

    private static Phrase Alike(Phrase problem, string name, IEnumerable<string> names)
    {
        string found = names.OrderByDescending(each => Text.Likeness(each, name) is var like && like > 0.3f ? like : 0).Take(5).Select(each => Text.Clean(each, 40)).Listed();
        return found == "" ? problem : new("Unwritten.NextSentence", problem, new Phrase("Unwritten.DidYouMean", found));
    }

    public const int NearTiles = 27; // As far as the game itself puts places for the player to visit.

    public static PlanetTile Ground(Map home) => Find.WorldGrid.Surface.GetClosestTile_NewTemp(home.Tile);

    public static List<(T place, float tiles)> Nearest<T>(Map home, IEnumerable<T> places) where T : WorldObject
    {
        var ground = Ground(home);
        return !ground.Valid ? [] : places.Where(place => place.Tile.Valid && place.Tile.Layer == ground.Layer)
            .Select(place => (place, tiles: Find.WorldGrid.ApproxDistanceInTiles(ground, place.Tile))).OrderBy(near => near.tiles).ToList();
    }

    public static List<Settlement> Settlements => Find.WorldObjects.Settlements
        .Where(place => place.Faction is { IsPlayer: false, Hidden: false, temporary: false, HasName: true } && place.HasName && place.Tile.Layer == Find.WorldGrid.Surface).ToList();

    public static Settlement Settlement(string name, Map home, out Phrase problem)
    {
        var all = Settlements;
        float best = all.Select(place => Text.Likeness(place.Name, name)).Append(0.8f).Max();
        var found = all.Where(place => Text.Likeness(place.Name, name) >= best).ToList();
        problem = found.Count == 1 ? null : Alike(new(found.Count > 1 ? "Unwritten.SeveralSettlements" : "Unwritten.NoSuchSettlement", Text.Clean(name, 40)), name, Nearest(home, all).Select(near => near.place.Name));
        return found.Count == 1 ? found[0] : null;
    }

    public static MentalBreakIntensity MoodAllows(Pawn pawn)
    {
        var breaker = pawn.mindState?.mentalBreaker;
        if (breaker == null || pawn.needs?.mood == null) return MentalBreakIntensity.None;
        return breaker.CurMood < breaker.BreakThresholdExtreme ? MentalBreakIntensity.Extreme
            : breaker.CurMood < breaker.BreakThresholdMajor ? MentalBreakIntensity.Major
            : breaker.CurMood < breaker.BreakThresholdMinor ? MentalBreakIntensity.Minor : MentalBreakIntensity.None;
    }

    public static string NameOf(Def def, Def related = null) =>
        Text.Clean(!def.label.NullOrEmpty() ? def.label : !(related?.label).NullOrEmpty() ? related.label : GenText.SplitCamelCase(def.defName), 40);

    public static IEnumerable<Thing> Stock(Map map, ThingDef def) =>
        map.listerThings.ThingsOfDef(def).Where(thing => thing.Spawned && !thing.IsForbidden(RimWorld.Faction.OfPlayer) && !thing.Position.Fogged(map));

    public static IEnumerable<Thing> Stock(Map map, ThingRequestGroup group) =>
        map.listerThings.ThingsInGroup(group).Where(thing => !thing.IsForbidden(RimWorld.Faction.OfPlayer) && !thing.Fogged());

    internal static int Pieces(this IEnumerable<Thing> things) => things.Sum(thing => thing.stackCount);

    public static int Medicine(Map map) => Stock(map, ThingRequestGroup.Medicine).Pieces();

    internal static int Take(Map map, ThingDef def, int amount)
    {
        foreach (var thing in Stock(map, def).OrderBy(thing => thing.MarketValue).ToList())
        {
            if (amount <= 0) break;
            int part = Math.Min(amount, thing.stackCount);
            amount -= part;
            thing.SplitOff(part).Destroy();
        }
        return amount;
    }

    public static T Match<T>(string name, IEnumerable<T> pool, out string hint) where T : Def
    {
        hint = "";
        var all = pool.ToList();
        string plain = Text.Plain(name);
        var found = plain == "" ? null : all.Find(def => Text.IsPlain(def.defName, plain)) ?? all.Find(def => Text.IsPlain(def.label, plain));
        if (found != null) return found;
        var near = all.Select(def => (def, like: System.Math.Max(Text.Likeness(def.defName, name), Text.Likeness(def.label, name))))
            .Where(pair => pair.like > 0.3f).OrderByDescending(pair => pair.like).Take(5).Select(pair => pair.def.defName).ToList();
        hint = near.Count > 0 ? $" Did you mean: {near.Listed()}?" : "";
        return null;
    }
}
