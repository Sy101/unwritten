#if DEBUG
using RimWorld.Planet;

namespace Unwritten;

public partial class SelfTest
{
    private static IEnumerable EndingConditions()
    {
        var (here, world) = (Map.gameConditionManager, Find.World.gameConditionManager);
        foreach (var old in here.ActiveConditions.Concat(world.ActiveConditions).ToList()) old.End();
        var scan = new Scan();
        while (!scan.Tick()) yield return 0;
        GameCondition Start(GameConditionDef def, GameConditionManager where, bool permanent = false)
        {
            var condition = GameConditionMaker.MakeCondition(def, 2 * GenDate.TicksPerDay);
            condition.Permanent = permanent;
            where.RegisterCondition(condition);
            return condition;
        }
        string End(string name) => $$"""{"do":"end_condition","name":"{{name}}"}""";
        JsonArray Checked(string steps, out string problems)
        {
            var list = Json.Array($"[{steps}]");
            var check = new Check(scan, Map) { At = "test" };
            Steps.CheckList(list, check);
            problems = string.Join("; ", check.Errors);
            return list;
        }
        string Problems(string name)
        {
            Checked(End(name), out string problems);
            return problems;
        }
        void Run(string title, string name) => Steps.RunList([new JsonObject { ["do"] = "end_condition", ["name"] = name, ["if_not"] = "It stayed." }], new Scene(Master, Map, new Planned { title = title }));
        string Report() => Briefing.Write(Master, scan, Map, out _).Split("\n--- CONDITIONS YOU CAN END ---\n")[1].Split("\n--- ")[0].Trim();

        Check(Problems("toxic fallout").Contains("not going on now. What can be ended: nothing") && Problems("").Contains("not going on") && Report() == "nothing", $"only what goes on can be ended: {Problems("toxic fallout")} / {Report()}");
        var (fallout, eclipse) = (Start(GameConditionDefOf.ToxicFallout, here), Start(GameConditionDefOf.Eclipse, world));
        Check(Report().Contains("ToxicFallout (toxic fallout), over by itself in 48 hours") && Report().Contains("Eclipse"), "the AI reads what it can end, also what covers the whole world: " + Report());
        string named = Json.Str((JsonObject)Checked(End("Toxic fallout"), out string wrong)[0], "name");
        Check(named == "ToxicFallout" && wrong == "" && Problems("Eclipse") == "" && Problems("Volcanic winter").Contains("ToxicFallout, Eclipse"), $"it is found by its name in the game too: {named} {wrong} / {Problems("Volcanic winter")}");
        const string Free = """{"label":"No","steps":[]}""";
        var deal = Checked($$"""{"do":"letter","title":"The shaman","text":"Pay?","choices":[{"label":"Yes","steps":[{"do":"take_items","name":"Steel","amount":5},{"do":"delay","hours":6},{{End("ToxicFallout")}}]},{{Free}}]}""", out wrong);
        Check(wrong == "" && deal.ToJsonString().Contains("Something must have happened"), "a paid shaman has a reason ready in case it doesn't work: " + wrong);
        Run("Clear air", "ToxicFallout");
        Run("Sunrise", "Eclipse");
        Check(!here.ActiveConditions.Contains(fallout) && !world.ActiveConditions.Contains(eclipse) && Letter("Clear air") == null && Master.Log.Any(line => line.told && line.text == "You ended the toxic fallout"), $"both end when the step runs, and the history knows: {Letter("Clear air")?.Label}, {string.Join(" / ", Master.Log.TakeLast(2).Select(line => line.text))}");
        Run("Too late", "ToxicFallout");
        Check(Letter("Too late") == null && Master.Log[^1].text.Contains("was over before"), "if it is over by then, nobody gets an excuse: " + Master.Log[^1].text);

        void Stays(GameCondition condition, string title)
        {
            string problems = Problems(condition.def.defName);
            Run(title, condition.def.defName);
            Check(problems.Contains("can't be ended") && Report() == "nothing" && condition.gameConditionManager.ActiveConditions.Contains(condition) && Letter(title) != null, $"{title} stays, and the player reads why nothing came of it: {problems}");
            condition.gameConditionManager.ActiveConditions.Remove(condition);
        }
        Stays(Start(GameConditionDefOf.ToxicFallout, here, permanent: true), "A permanent one");
        var ofQuest = Start(GameConditionDefOf.ToxicFallout, here);
        ofQuest.quest = Quest.MakeRaw();
        Stays(ofQuest, "One of a quest");
        var caused = Start(GameConditionDefOf.PsychicDrone, here);
        caused.conditionCauser = Map.listerThings.AllThings.First();
        Stays(caused, "One with a machine behind it");
        var kept = Start(GameConditionDefOf.PsychicDrone, here);
        kept.suppressEndMessage = true;
        Stays(kept, "One a machine took over");
        Stays(Start(DefDatabase<GameConditionDef>.GetNamed("Planetkiller"), world), "The end of the world");

        var rare = DefDatabase<WeatherDef>.AllDefs.First(def => def.canOccurAsRandomForcedEvent && !Rolls.PossibleWeather(Map).Contains(def));
        var storm = new GameConditionDef { defName = "UnwrittenTest_Storm", label = "test storm", conditionClass = typeof(GameCondition_ForceWeather), weatherDef = rare };
        DefDatabase<GameConditionDef>.Add(storm);
        Start(storm, here);
        Map.weatherManager.TransitionTo(rare);
        string later = Rolls.PossibleWeather(Map)[0].defName;
        string Sky(string name) => $$"""{"do":"weather","name":"{{name}}","hours":5}""";
        Checked(Sky(later), out string tooSoon);
        Checked("""{"do":"delay","hours":30},""" + Sky(later), out string inTime);
        Check(tooSoon.Contains("something forces the weather") && inTime == "", $"no step can promise other weather while something forces it, only later: {tooSoon} / {inTime}");
        Master.Sky.Clear();
        NoLetterDue();
        int asked = Asked;
        Say(Answer("[]", $$""","weather":[{"name":"{{rare.defName}}","hours":60},{"name":"{{later}}","hours":5}]"""));
        yield return PlanRound();
        Check(Asked == asked + 1 && Master.Sky.Count == 1 && Master.Sky[0].weather == later, $"a plan made meanwhile can't make the forced weather last, and other weather waits: {Commas(Master.Sky.Select(entry => entry.weather))} {Master.Problem}");
        Run("Clear sky", storm.defName);
        Check(Map.weatherManager.curWeather != rare && here.ActiveConditions.Count == 0, $"its weather goes with it: {rare.defName}, then {Map.weatherManager.curWeather.defName}");
        yield return 0;
    }
}
#endif
