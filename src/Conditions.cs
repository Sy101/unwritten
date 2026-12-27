namespace Unwritten;

public static partial class Steps
{
    private static List<GameCondition> Conditions(Map map)
    {
        var all = new List<GameCondition>();
        map.gameConditionManager.GetAllGameConditionsAffectingMap(map, all);
        return all;
    }

    private static bool CanEnd(GameCondition condition) => !condition.Permanent && condition.quest == null && condition.def.displayOnUI
        && condition.conditionCauser == null && !condition.suppressEndMessage // A machine that keeps up a condition it didn't start shows only by the message it turns off.
        && condition is not GameCondition_Planetkiller // Its end is the end of the game.
        && !Find.Scenario.AllParts.Any(part => part.def.gameCondition == condition.def);

    public static IEnumerable<string> ConditionsToEnd(Map map) => Conditions(map).Where(CanEnd)
        .Select(condition => $"{condition.def.defName} ({Text.Clean(condition.Label, 40)}), over by itself in {Conversation.Hours(condition.TicksLeft)} hours");

    private static void CheckEndCondition(JsonObject step, Check check)
    {
        string name = step.Str("name"), plain = Text.Plain(name);
        var going = Conditions(check.Map);
        var def = going.Find(condition => Text.IsPlain(condition.Label, plain))?.def ?? Colony.Match(name, going.Select(condition => condition.def), out _);
        if (def != null && going.Any(condition => condition.def == def && CanEnd(condition))) { step["name"] = def.defName; return; }
        var others = going.Where(CanEnd).Select(condition => condition.def.defName).Distinct().ToList();
        check.Fail($"{(def == null ? $"\"{Text.Clean(name, 40)}\" is not going on now" : new Phrase("Unwritten.ConditionStays", Colony.NameOf(def)).English)}. What can be ended: {(others.Count > 0 ? string.Join(", ", others) : "nothing")}");
    }

    private static Outcome RunEndCondition(JsonObject step, Scene scene)
    {
        var def = Def<GameConditionDef>(step);
        string name = Colony.NameOf(def);
        var going = Conditions(scene.Map).Where(condition => condition.def == def).ToList();
        if (going.Count == 0)
        {
            scene.Master.Record($"The {name} was over before you could end it");
            return Outcome.Done;
        }
        if (!going.Any(CanEnd)) return scene.Fail(new("Unwritten.ConditionStays", name));
        foreach (var condition in going.Where(CanEnd))
        {
            var (weather, maps) = (condition.ForcedWeather(), condition.AffectedMaps.ToList());
            condition.End();
            if (weather == null) continue;
            foreach (var map in maps.Where(map => map.weatherManager.curWeather == weather && map.weatherDecider.ForcedWeather == null)) map.weatherDecider.StartNextWeather();
        }
        scene.Master.Record($"You ended the {name}", told: true);
        return Outcome.Done;
    }
}
