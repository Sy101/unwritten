using RimWorld.Planet;

namespace Unwritten;

public static partial class Steps
{
    private const int MaxSettlementsNear = 12;
    private const int MaxCampsNear = 3;
    private const int LeastTiles = 7; // Below 5, the game makes the player pay goodwill for living too close.

    private static Outcome Tell(JsonObject step, LookTargets where = null, Faction about = null)
    {
        SendLetter(step.Str("title"), step.Str("text"), Tone(step), where, about);
        return Outcome.Done;
    }

    // The goodwill that surely brings each relation about, whatever it was before.
    private static readonly Dictionary<string, (FactionRelationKind kind, int goodwill)> Relations = new()
    {
        ["hostile"] = (FactionRelationKind.Hostile, -80), ["neutral"] = (FactionRelationKind.Neutral, 0), ["ally"] = (FactionRelationKind.Ally, 80),
    };

    private static Phrase FindRelation(JsonObject step, bool asItIs, out Faction one, out Faction other)
    {
        other = null;
        one = Colony.Faction(step.Str("name"), out var problem);
        if (one != null) other = Colony.Faction(step.Str("faction"), out problem);
        if (other == null) return problem;
        if (one == other) return "needs two different factions";
        if (!Relations.TryGetValue(step.Str("to"), out var wanted)) return "\"to\" must be hostile, neutral or ally";
        string first = CleanName(one.Name), second = CleanName(other.Name);
        if (!one.CanChangeGoodwillFor(other, wanted.goodwill)) return new("Unwritten.NothingChangesThem", first, second);
        return asItIs && one.RelationKindWith(other) == wanted.kind ? new($"Unwritten.Already.{wanted.kind}", first, second) : null;
    }

    private static void CheckRelations(JsonObject step, Check check)
    {
        Words(step, true, check);
        if (FindRelation(step, !check.WorldMoves, out var one, out var other) is { } problem) check.Fail(problem.English);
        else (step["name"], step["faction"]) = (one.Name, other.Name);
        check.WorldMoves = true;
    }

    private static Outcome RunRelations(JsonObject step, Scene scene)
    {
        if (FindRelation(step, true, out var one, out var other) is { } problem) return scene.Fail(problem);
        var (kind, goodwill) = Relations[step.Str("to")];
        one.TryAffectGoodwillWith(other, goodwill - one.GoodwillWith(other), canSendMessage: false, canSendHostilityLetter: false);
        return one.RelationKindWith(other) == kind ? Tell(step, null, one) : scene.Fail(new("Unwritten.RelationStayed", CleanName(one.Name), CleanName(other.Name)));
    }

    public static bool MovesWorld(string steps) => steps.Contains("\"do\":\"relations\"") || steps.Contains("\"do\":\"settlement\"");

    private const int WorldRests = 5 * GenDate.TicksPerDay;

    public static int? EndOfWorldStory(JsonArray steps, int start) =>
        MovesWorld(steps.ToJsonString()) && Times(steps, start).Last().tick is var end && end - start >= 2 * GenDate.TicksPerDay ? end : null;

    // Only once there is a main plot, so that a plan doesn't have to begin both.
    public static string WorldTurn(GameMaster master)
    {
        if (master.Plans.Any(item => item.id == master.worldStory)) return $"The story among the other factions, {master.worldStory} under ALREADY PLANNED, goes on by itself. If the player has stepped in or a stage of it failed, cancel it and plan how it goes on instead. ";
        bool rests = master.worldStoryEnd >= 0 && Now < master.worldStoryEnd + WorldRests;
        if (master.Plot == null || rests || Colony.Factions.Count(faction => !faction.defeated && !faction.def.permanentEnemy) < 2) return "";
        return "Nothing is going on between the other factions: use one event of this plan to set a story among them in motion, which goes on whether the player acts or not. It is one long event of 3 to 5 stages, with a delay step of 48 to 120 hours before each but the first: news by letter, at least one relations or settlement step, a camp if there is room, and at last something that reaches the colony, such as refugees, traders or a raid. ";
    }

    private static Phrase FindSettlement(JsonObject step, bool asItIs, Map map, out Settlement place, out Faction owner, out PlanetTile tile)
    {
        (place, owner, tile) = (null, null, PlanetTile.Invalid);
        string action = step.Str("action");
        Phrase problem;
        if (action is not ("destroy" or "take" or "found")) return "action must be destroy, take or found";
        if (action != "found")
        {
            place = Colony.Settlement(step.Str("name"), map, out problem);
            if (place == null) return problem;
            if (WhyKeep(place) is { } why) return new("Unwritten.HasToStay", CleanName(place.Name), why);
            tile = place.Tile;
        }
        if (action == "destroy") return null;
        owner = Colony.Faction(step.Str("faction"), out problem);
        if (owner == null) return problem;
        if (asItIs && owner == place?.Faction) return new("Unwritten.AlreadyBelongs", CleanName(place.Name), CleanName(owner.Name));
        if (owner.defeated || owner.temporary || !Settles(owner.def)) return new("Unwritten.NotOnTheGround", CleanName(owner.Name));
        if (action == "take") return null;
        string name = Text.Plain(step.Str("name"));
        if (name != "" && Find.WorldObjects.Settlements.Any(other => Text.Plain(other.Name) == name)) return new("Unwritten.NameTaken", CleanName(step.Str("name")));
        if (Colony.Nearest(map, Colony.Settlements).Count(near => near.tiles <= Colony.NearTiles) >= MaxSettlementsNear) return new("Unwritten.EnoughSettlements");
        return FreeTile(map, out tile) ? null : new("Unwritten.NoFreePlace");
    }

    private static Phrase WhyKeep(Settlement place) =>
        place.HasMap ? new("Unwritten.Keep.Busy")
        : place.GetComponent<TradeRequestComp>() is { ActiveRequest: true } ? new("Unwritten.Keep.Waiting")
        : Find.QuestManager.QuestsListForReading.Any(quest => !quest.Historical && quest.QuestLookTargets.Any(target => target.Tile == place.Tile)) ? new("Unwritten.Keep.Quest")
        : Find.WorldObjects.TravellingTransporters.Any(pods => pods.destinationTile == place.Tile) ? new("Unwritten.Keep.Pods")
        : Find.WorldObjects.Caravans.Any(caravan => caravan.IsPlayerControlled && caravan.pather.Moving && caravan.pather.Destination == place.Tile) ? new("Unwritten.Keep.Caravan")
        : !Find.WorldObjects.Settlements.Any(other => other != place && other.Faction == place.Faction) ? new("Unwritten.Keep.Last") : null;

    // The game's own rule when it makes a world. Some factions live only in orbit.
    private static bool Settles(FactionDef def) => def.settlementGenerationWeight > 0
        && !def.layerBlacklist.NotNullAndContains(Find.WorldGrid.Surface.Def) && (def.layerWhitelist.NullOrEmpty() || def.layerWhitelist.Contains(Find.WorldGrid.Surface.Def));

    private static bool FreeTile(Map map, out PlanetTile tile)
    {
        tile = PlanetTile.Invalid;
        var ground = Colony.Ground(map);
        if (!ground.Valid) return false;
        var homes = Find.WorldObjects.Settlements.Where(place => place.Faction == Faction.OfPlayer && place.Tile.Layer == ground.Layer).Select(place => place.Tile).Append(ground).ToList();
        return TileFinder.TryFindNewSiteTile(out tile, ground, LeastTiles, Colony.NearTiles, selectLandmarkChance: 0, validator: free => !Find.WorldObjects.AnyWorldObjectAt(free)
            && TileFinder.IsValidTileForNewSettlement(free) && homes.All(home => Find.WorldGrid.ApproxDistanceInTiles(home, free) >= LeastTiles));
    }

    private static void CheckSettlement(JsonObject step, Check check)
    {
        Words(step, true, check);
        bool asItIs = !check.WorldMoves;
        check.WorldMoves = true;
        if (FindSettlement(step, asItIs, check.Map, out var place, out var owner, out _) is { } problem) { check.Fail(problem.English); return; }
        step["name"] = place?.Name ?? CleanName(step.Str("name"));
        if (owner != null) step["faction"] = owner.Name;
        CheckRare(check, Rare.Settlement);
    }

    private static Outcome RunSettlement(JsonObject step, Scene scene)
    {
        if (FindSettlement(step, true, scene.Map, out var place, out var owner, out var tile) is { } problem) return scene.Fail(problem);
        // Names are matched loosely, so one with a similar name could take its place.
        if (place != null && place.Name != step.Str("name")) return scene.Fail(new("Unwritten.NoLongerThere", CleanName(step.Str("name"))));
        scene.Master.lastSettlementTick = Now;
        place?.Destroy();
        if (owner == null)
        {
            var ruins = WorldObjectMaker.MakeWorldObject(tile.LayerDef.DestroyedSettlementWorldObjectDef);
            ruins.Tile = tile;
            ruins.SetFaction(place.Faction);
            Find.WorldObjects.Add(ruins);
            return Tell(step, ruins, place.Faction);
        }
        // With only the owner changed, the old icon and the old trader's goods would stay.
        var home = SettleUtility.AddNewHome(tile, owner);
        string name = step.Str("name");
        if (name != "") home.Name = name;
        return Tell(step, home, owner);
    }

    private static string CampKind(SitePartDef def) =>
        def.defName == "BanditCamp" ? "bandit camp" : def.defName == "Outpost" ? "outpost" : typeof(SitePartWorker_WorkSite).IsAssignableFrom(def.workerClass) ? "work site" : null;

    private static Phrase Camp(string kind) => new("Unwritten.Camp." + kind.Replace(" ", ""));

    private static Phrase FindCamp(JsonObject step, Map map, out Faction owner, out SitePartDef part, out PlanetTile tile)
    {
        (part, tile) = (null, PlanetTile.Invalid);
        string kind = step.Str("kind");
        // The rules ask for "faction". CheckCamp moves it to "name", where saved plans have it.
        owner = Colony.Faction(step.Str("faction") is { Length: > 0 } named ? named : step.Str("name"), out var problem);
        if (owner == null) return problem;
        if (kind is not ("bandit camp" or "outpost" or "work site")) return "kind must be bandit camp, outpost or work site";
        var faction = owner;
        // Without people for a settlement, the camp would be empty.
        bool sendsPeople = faction.def.canGenerateQuestSites && !faction.temporary && faction.def.pawnGroupMakers?.Any(maker => maker.kindDef == PawnGroupKindDefOf.Settlement) == true;
        var possible = DefDatabase<SitePartDef>.AllDefs.Where(def => sendsPeople && CampKind(def) != null && def.FactionCanOwn(faction)).ToList();
        var parts = possible.Where(def => CampKind(def) == kind).ToList();
        if (parts.Count == 0)
        {
            Phrase name = CleanName(owner.Name), problems = possible.Count == 0 ? new("Unwritten.NoCamps", name, Camp(kind))
                : new("Unwritten.OtherCamps", name, Camp(kind), possible.Select(CampKind).Distinct().Select(Camp).Aggregate((some, more) => new("Unwritten.List", some, more)));
            return DefDatabase<SitePartDef>.AllDefs.Any(def => CampKind(def) == kind) ? problems : new("Unwritten.WithReason", problems, new Phrase("Unwritten.NoSuchCamps", Camp(kind)));
        }
        if (Colony.Nearest(map, Find.WorldObjects.Sites).Count(near => near.tiles <= Colony.NearTiles && near.place.parts.Any(each => CampKind(each.def) != null)) >= MaxCampsNear)
            return new("Unwritten.EnoughCamps", $"{MaxCampsNear}");
        for (int i = 0; i < 20 && part == null; i++)
        {
            if (!FreeTile(map, out var free)) return new("Unwritten.NoFreePlace");
            tile = free;
            part = parts.Where(def => def.Worker is not SitePartWorker_WorkSite work || work.CanSpawnOn(free)).RandomElementWithFallback();
        }
        return part == null ? new("Unwritten.LandUnsuited", Camp(kind)) : null;
    }

    private static void CheckCamp(JsonObject step, Check check)
    {
        Words(step, true, check);
        Strength(step);
        Range(step, check, "hours", 72, 720, 360);
        if (FindCamp(step, check.Map, out var owner, out _, out _) is { } problem) { check.Fail(problem.English); return; }
        step["name"] = owner.Name;
        step.Remove("faction"); // Or the report would name the owner twice.
    }

    private static Outcome RunCamp(JsonObject step, Scene scene)
    {
        if (FindCamp(step, scene.Map, out var owner, out var part, out var tile) is { } problem) return scene.Fail(problem);
        var site = SiteMaker.MakeSite(part, tile, owner, threatPoints: Points(StorytellerUtility.DefaultSiteThreatPointsNow(), step, part.minThreatPoints));
        site.GetComponent<TimeoutComp>().StartTimeout(Hours(step, 360));
        Find.WorldObjects.Add(site);
        return Tell(step, site, owner);
    }
}
