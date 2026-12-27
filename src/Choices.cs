using System.Text.RegularExpressions;
using Verse.AI;

namespace Unwritten;

public static partial class Steps
{
    private const float CaptiveWorth = 300; // Far less than a slaver pays, or every captured raider would buy a fortune.

    private static IEnumerable<JsonObject> Captives(JsonObject choice) => choice.List("steps").Where(step => Kind(step) == "hand_over");

    public static string NamesOfCaptives(JsonObject choice) =>
        string.Join(", ", Captives(choice).SelectMany(step => Colony.Anyone(step.Str("who"))).Select(pawn => Text.Clean(pawn.LabelShort, 30)));

    private static bool IsFree(JsonObject choice) => !Costs(choice).Any() && choice.Str("needs") == "";

    // Asked before the steps are checked, so the names are still as the AI wrote them.
    private static float PriceWorth(JsonObject choice, Map map) =>
        Costs(choice).Except(Captives(choice)).Sum(step => Colony.Match(step.Str("name"), Items, out _) is { } item ? SaleValue(item, step.Num("amount") ?? 1, map) : 0)
        + CaptiveWorth * Captives(choice).Select(step => Colony.Person(step.Str("who"))).Where(pawn => pawn != null).Distinct().Count();

    // Weapons count for a fifth, as with the game's traders, or a pile of looted rifles would buy a fortune. The cheapest are taken first.
    private static float SaleValue(ThingDef def, float amount, Map map)
    {
        float value = 0;
        foreach (var thing in Colony.Stock(map, def).OrderBy(thing => thing.MarketValue))
        {
            float count = Math.Min(amount, thing.stackCount);
            value += count * thing.MarketValue;
            amount -= count;
        }
        return (value + amount * Worth(def)) * def.GetStatValueAbstract(StatDefOf.SellPriceFactor);
    }

    public static Phrase CantPick(JsonObject choice, Map map)
    {
        if (!Price(choice, map).canPay) return new("Unwritten.NotEnough");
        if (!Captives(choice).All(step => CanHandOver(Colony.Person(step.Str("who"))))) return new("Unwritten.CantHandOver");
        string needs = choice.Str("needs");
        if (needs == "") return null;
        var (skill, level) = Need(needs);
        return skill != null && Colony.People().Any(pawn => pawn.IsColonist && pawn.Spawned && pawn.Map == map && !pawn.Downed && pawn.skills?.GetSkill(skill) is { TotallyDisabled: false } record && record.Level >= level)
            ? null : new("Unwritten.NeedsSkill", skill == null ? needs : $"{skill.LabelCap} {level}");
    }

    private static (SkillDef skill, int level) Need(string needs) =>
        Regex.Match(needs, @"^(\D+)(\d{1,2})\D*$") is { Success: true } parts && Colony.Match(parts.Groups[1].Value, DefDatabase<SkillDef>.AllDefs, out _) is { } skill
            ? (skill, int.Parse(parts.Groups[2].Value)) : (null, 0);

    private static void CheckNeeds(JsonObject choice, Check check)
    {
        string needs = choice["needs"]?.ToString() ?? "";
        if (needs == "") { choice.Remove("needs"); return; }
        var (skill, level) = Need(needs);
        if (skill == null || level is < 1 or > SkillRecord.MaxLevel)
            check.Fail($"needs must be a skill and a level from 1 to {SkillRecord.MaxLevel}, for example \"Medicine 8\", or left out. Skills: {string.Join(", ", DefDatabase<SkillDef>.AllDefs.Select(def => def.defName))}");
        else choice["needs"] = $"{skill.defName} {level}";
    }

    // The game lets wild people and the player's own go free on the map instead of sending them away.
    private static bool IsForeignPrisoner(Pawn pawn) => pawn.IsPrisonerOfColony && !pawn.IsWildMan() && (pawn.SlaveFaction ?? pawn.HomeFaction) != Faction.OfPlayer
        && !Find.QuestManager.QuestsListForReading.Any(quest => !quest.Historical && (quest.QuestReserves(pawn) || pawn.questTags?.Any(tag => tag.StartsWith($"Quest{quest.id}.")) == true));

    private static bool CanHandOver(Pawn pawn) => pawn is { Spawned: true, Downed: false, InMentalState: false } && IsForeignPrisoner(pawn) && pawn.guest.PrisonerIsSecure
        && pawn.Map.CanEverExit && pawn.Map.reachability.CanReachMapEdge(pawn.Position, TraverseParms.For(TraverseMode.PassDoors));

    private static void CheckHandOver(JsonObject step, Check check)
    {
        CheckPrice(check);
        if (Text.Plain(step.Str("who")) is "random" or "") check.Fail("who must be a prisoner by name or #number, because the player has to see the price");
        else CheckPerson(step, check, IsForeignPrisoner, "a prisoner who would leave if set free, or a quest is about them");
    }

    private static Outcome RunHandOver(JsonObject step, Scene scene)
    {
        var pawn = Colony.Person(step.Str("who"));
        if (!CanHandOver(pawn)) return scene.Fail(new("Unwritten.CantHandOver"));
        // The same calls as in the game's JobDriver_ReleasePrisoner. Asked first, because who stands at the edge leaves the map at once.
        bool leftToDie = PawnBanishUtility.WouldBeLeftToDie(pawn, pawn.Map.Tile);
        GenGuest.PrisonerRelease(pawn);
        if (!leftToDie) GenGuest.AddHealthyPrisonerReleasedThoughts(pawn);
        QuestUtility.SendQuestTargetSignals(pawn.questTags, "Released", pawn.Named("SUBJECT"));
        return Outcome.Done;
    }
}
