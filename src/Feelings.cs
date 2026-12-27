namespace Unwritten;

public static partial class Steps
{
    private const int MostOpinions = 3;

    private static void CheckFeeling(JsonObject step, Check check)
    {
        // The game keeps no opinions of babies, nor about them.
        var one = CheckPerson(step, check, pawn => pawn.IsColonist && !pawn.DevelopmentalStage.Baby(), "a colonist who is old enough to think something of others");
        var other = CheckPerson(step, check, pawn => !pawn.DevelopmentalStage.Baby(), "old enough for others to think something of them", "with");
        if (one == null || other == null || one == other) check.Fail("who and with must be two different people, each by name, not \"random\" or \"all\"");
    }

    private static Outcome RunFeeling(JsonObject step, Scene scene)
    {
        var one = Someone(step, pawn => pawn.IsColonist && pawn.needs?.mood != null);
        var other = Someone(step, pawn => pawn != one, "with");
        bool here = one != null && other != null;
        float amount = step.Num("amount") ?? 0, hours = step.Num("hours") ?? 24;
        scene.Master.Record($"Opinion {amount:+0.#;-0.#} for {hours:0} hours {(here ? $"of {Colony.Tag(one)} about {Colony.Tag(other)}" : "for nobody, because one of the two is gone")}: {step.Str("text")}", told: here);
        if (!here) return Outcome.Done;
        var thought = (Thought_StoryOpinion)ThoughtMaker.MakeThought(DefDatabase<ThoughtDef>.GetNamed("Unwritten_StoryOpinion"));
        (thought.reason, thought.opinionOffset, thought.durationTicksOverride) = (Colony.ForPlayer(step.Str("text")), amount, Hours(hours));
        var memories = one.needs.mood.thoughts.memories;
        memories.TryGainMemory(thought, other);
        // The game's own limit counts each reason on its own.
        foreach (var old in memories.Memories.OfType<Thought_StoryOpinion>().Where(each => each.otherPawn == other).SkipLast(MostOpinions).ToList()) memories.RemoveMemory(old);
        return Outcome.Done;
    }
}

public class Thought_StoryOpinion : Thought_MemorySocial
{
    public string reason = "";

    public override string LabelCap => reason.CapitalizeFirst();
    public override bool GroupsWith(Thought other) => base.GroupsWith(other) && LabelCap == other.LabelCap;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref reason, "reason", "");
    }
}
