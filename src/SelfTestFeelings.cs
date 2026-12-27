#if DEBUG
namespace Unwritten;

public partial class SelfTest
{
    private static string Feeling(string who, string with, string more = "\"amount\":-15,\"hours\":72", string text = "hid the food") =>
        $$"""{"do":"mood","who":"{{who}}","with":"{{with}}","text":"{{text}}",{{more}}}""";

    private static void Feel(string step) => Steps.RunList(Json.Array($"[{step}]"), new Scene(Master, Map, new Planned { title = "Feelings" }));

    private static string FeelingsIn(Map map) => string.Join(", ", map.mapPawns.FreeColonistsSpawned.SelectMany(pawn => pawn.needs.mood?.thoughts.memories.Memories.OfType<Thought_StoryOpinion>() ?? [])
        .Select(thought => $"{thought.pawn.thingIDNumber} about {thought.otherPawn?.thingIDNumber}: {thought.LabelCap} {thought.opinionOffset:0} for {thought.DurationTicks}"));

    private static string FeelBeforeSaving(Map map)
    {
        var people = map.mapPawns.FreeColonistsSpawned.Where(pawn => !pawn.DevelopmentalStage.Baby()).Take(2).Select(pawn => "#" + pawn.thingIDNumber).ToList();
        Feel(Feeling(people[0], people[1]));
        return FeelingsIn(map);
    }

    private static void Feelings()
    {
        Pawn New(PawnKindDef kind, Faction faction, DevelopmentalStage stage = DevelopmentalStage.Adult)
        {
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, forceGenerateNewPawn: true, allowDowned: stage != DevelopmentalStage.Adult, canGeneratePawnRelations: false, developmentalStages: stage));
            GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(OurPeople.First().Position, Map, 8), Map);
            return pawn;
        }
        var (one, other, prisoner) = (New(PawnKindDefOf.Colonist, Faction.OfPlayer), New(PawnKindDefOf.Colonist, Faction.OfPlayer), New(PawnKindDefOf.Pirate, Find.FactionManager.RandomEnemyFaction()));
        prisoner.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
        string Id(Pawn pawn) => "#" + pawn.thingIDNumber;
        string Problems(string step)
        {
            var check = new Check(null, Map) { At = "test" };
            Steps.CheckList(Json.Array($"[{step}]"), check);
            return string.Join("; ", check.Errors);
        }
        void Refused(string step, string because, string what) => Check(Problems(step).Contains(because), $"{what}: {Problems(step)}");

        Check(Problems(Feeling(Id(one), Id(other))) == "" && Problems(Feeling(Id(one), Id(prisoner))) == "", $"a colonist can think something of another one or of a prisoner: {Problems(Feeling(Id(one), Id(other)))} {Problems(Feeling(Id(one), Id(prisoner)))}");
        Check(Problems(Feeling(Id(one), Id(other), "\"amount\":20,\"hours\":360")) == "" && Problems(Feeling(Id(one), "", "\"amount\":12,\"hours\":120")) == "", "each kind of mood step has its own limits");
        Refused(Feeling(Id(one), Id(other), "\"amount\":21"), "amount must be from -20 to 20", "too strong an opinion is refused");
        Refused(Feeling(Id(one), Id(other), "\"hours\":361"), "hours must be from 1 to 360", "so is one that lasts too long");
        Refused(Feeling(Id(one), "", "\"amount\":-15"), "amount must be from -12 to 12", "a mood stays as weak as before");
        Refused(Feeling(Id(one), Id(one)), "two different people", "nobody resents themselves");
        foreach (string vague in (string[])["all", "random"])
        {
            Refused(Feeling(vague, Id(other)), "two different people", $"an opinion needs one person, not {vague}");
            Refused(Feeling(Id(one), vague), "two different people", $"and it is about one person, not {vague}");
        }
        Refused(Feeling(Id(prisoner), Id(one)), "is not a colonist", "what prisoners think is not for the AI, as with moods");
        if (ModsConfig.BiotechActive)
        {
            var baby = New(PawnKindDefOf.Colonist, Faction.OfPlayer, DevelopmentalStage.Newborn);
            Refused(Feeling(Id(one), Id(baby)), "is not old enough", "the game keeps no opinions about babies");
            baby.Destroy();
        }

        var thoughts = one.needs.mood.thoughts;
        int opinion = thoughts.TotalOpinionOffset(other), back = other.needs.mood.thoughts.TotalOpinionOffset(one);
        float mood = thoughts.TotalMoodOffset();
        Feel(Feeling(Id(one), Id(other), text: $"{Colony.Tag(other)} hid the food"));
        string shown = one.relations.OpinionExplanation(other), reason = $"{Text.Clean(other.LabelShort, 30)} hid the food".CapitalizeFirst();
        Check(thoughts.TotalOpinionOffset(other) == opinion - 15 && other.needs.mood.thoughts.TotalOpinionOffset(one) == back && thoughts.TotalMoodOffset() == mood, $"an opinion changes one way, and no mood: {opinion} to {thoughts.TotalOpinionOffset(other)}");
        Check(shown.Contains($" - {reason}: -15"), "the social tab gives the AI's reason: " + shown);
        var line = Master.Log[^1];
        Check(line.told && line.text.StartsWith($"Opinion -15 for 72 hours of {Colony.Tag(one)} about {Colony.Tag(other)}: "), "the log has it, for the AI and the player: " + line.text);

        for (int i = 1; i <= 8; i++) Feel(Feeling(Id(one), Id(other), "\"amount\":-20,\"hours\":72", "reason " + i));
        Check(thoughts.TotalOpinionOffset(other) == opinion - 60 && one.relations.OpinionExplanation(other).Contains("Reason 8: -20") && !one.relations.OpinionExplanation(other).Contains(reason), $"only the last three count: {opinion} to {thoughts.TotalOpinionOffset(other)}");
        Feel(Feeling(Id(one), Id(prisoner)));
        Check(thoughts.TotalOpinionOffset(other) == opinion - 60, "what they think of somebody else doesn't push them out");

        foreach (var gone in (Pawn[])[one, other])
        {
            var steps = Json.Array($$"""[{{Feeling(Id(one), Id(other))}},{{Feeling(Id(one), "")}},{"do":"party"}]""");
            Check(Steps.Strip(steps, gone) && steps.Count == (gone == one ? 1 : 2), $"an opinion goes when {(gone == one ? "who has it" : "whom it is about")} dies: {steps.ToJsonString()}");
        }
        other.Destroy();
        int before = thoughts.memories.Memories.Count;
        Feel(Feeling(Id(one), Id(other)));
        Check(thoughts.memories.Memories.Count == before && Master.Log[^1] is { told: false } unfelt && unfelt.text.Contains("one of the two is gone"), "nobody gets an opinion about someone who is gone by then: " + Master.Log[^1].text);
        one.Destroy();
        prisoner.Destroy();
    }
}
#endif
