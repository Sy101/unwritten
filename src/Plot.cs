namespace Unwritten;

public class Plot : IExposable
{
    private const int MaxText = 400, MaxStages = 5;
    private const float RestDays = 5;

    internal string goal = "", driver = "";
    internal List<string> stages = [];
    internal int now, since;

    private bool Over => now > stages.Count;

    public static Plot Read(JsonObject answer, Plot old)
    {
        if (answer["plot"] is not JsonObject said || said.Num("now") is not { } stage) return null;
        var plot = new Plot
        {
            goal = said.Said("goal", MaxText), driver = said.Said("driver", MaxText), since = Now,
            stages = (said["stages"] as JsonArray ?? []).Select(node => node is JsonValue value && value.TryGetValue(out string text) ? Text.Clean(text, MaxText) : "").ToList(),
        };
        if (plot.goal == "" || plot.driver == "" || plot.stages.Count is < 2 or > MaxStages || plot.stages.Contains("")) return null;
        plot.now = (int)Math.Clamp(stage, 1, plot.stages.Count + 1);
        if (old?.now == plot.now && old.Over == plot.Over) plot.since = old.since;
        return plot;
    }

    public static IEnumerable<string> Lines(Plot plot)
    {
        if (plot == null) yield break;
        yield return "goal: " + plot.goal;
        yield return "driver: " + plot.driver;
        for (int i = 1; i <= plot.stages.Count; i++) yield return $"stage {i}{(i < plot.now ? " (done)" : i == plot.now ? " (NOW)" : "")}: {plot.stages[i - 1]}";
    }

    public static string Turn(Plot plot)
    {
        if (plot == null) return "You have no main plot yet: begin one in this plan, out of people, factions and debts that are already there. ";
        float days = (Now - plot.since) / (float)GenDate.TicksPerDay;
        if (!plot.Over) return $"Stage {plot.now} of {plot.stages.Count} of your main plot began {days:0.#} days ago. A stage usually takes 3 to 8 days. ";
        return $"Your main plot ended {days:0.#} days ago. " + (days < RestDays ? "Let it rest, and begin no new one yet. " : "Begin a new one in this plan, out of what it left behind. ");
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref goal, "goal", "");
        Scribe_Values.Look(ref driver, "driver", "");
        Scribe_Collections.Look(ref stages, "stages", LookMode.Value);
        Scribe_Values.Look(ref now, "now");
        Scribe_Values.Look(ref since, "since");
        if (Scribe.mode == LoadSaveMode.PostLoadInit) stages ??= [];
    }
}
