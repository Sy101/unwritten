#if DEBUG
using RimWorld.Planet;

namespace Unwritten;

public partial class SelfTest
{
    private static void LetterLinks()
    {
        Pawn New(PawnKindDef kind, Faction faction)
        {
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, forceGenerateNewPawn: true, canGeneratePawnRelations: false));
            GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(OurPeople.First().Position, Map, 8), Map);
            return pawn;
        }
        ChoiceLetter Send(string text, string title = "Link test", bool choices = false)
        {
            if (Letter("Link test") is { } old) Find.LetterStack.RemoveLetter(old);
            var step = new JsonObject { ["do"] = "letter", ["title"] = title, ["text"] = text };
            if (choices) step["choices"] = Json.Array("""[{"label":"Yes","steps":[{"do":"take_items","name":"Steel","amount":5000}]},{"label":"No","steps":[]}]""");
            Steps.RunList([step], new Scene(Master, Map, new Planned { title = "Links" }));
            return (ChoiceLetter)Letter("Link test");
        }
        Thing Target(ChoiceLetter letter) => letter.lookTargets.TryGetPrimaryTarget().Thing;
        string[] Shown(ChoiceLetter letter) => [.. letter.Choices.Select(option => OptionText(option))];
        string jump = "JumpToLocation".Translate(), postpone = "PostponeLetter".Translate();

        var (one, other) = (New(PawnKindDefOf.Colonist, Faction.OfPlayer), New(PawnKindDefOf.Colonist, Faction.OfPlayer));
        var away = Find.WorldPawns.AllPawnsAlive.First(pawn => pawn.RaceProps.Humanlike && pawn.Name != null);
        string both = $"{Colony.Tag(other)} looks at {Colony.Tag(one)}.";

        Check(Target(Send(both)) == other && Shown(Send(both)).Contains(jump), "a letter leads to the first person it names");
        Check(Target(Send(both, $"Link test for {Colony.Tag(one)}")) == one, "the title comes first");
        Check(Target(Send($"{Colony.Tag(away)} is out there.")) == null, "nobody learns where someone far away is");
        Check(Target(Send($"{Colony.Tag(away)} writes to {Colony.Tag(one)}.")) == one, "but who is here can still be found");
        Check(Target(Send($"{one.LabelShort} smiles in room #99999999.")) == null && Send("Rain.") is { relatedFaction: null } plain && !Shown(plain).Contains(jump), "without a number there is no link");

        var spot = other.Position;
        if (one.Position == spot) one.Position = CellFinder.RandomClosewalkCellNear(spot, Map, 5, cell => cell != spot);
        Map.fogGrid.Refog(CellRect.SingleCell(spot));
        bool hidden = other.Fogged();
        var dark = Target(Send(both));
        Map.fogGrid.Unfog(spot);
        Check(hidden && dark == one, $"nor where someone in an undiscovered room is: {hidden}, {dark?.LabelShort}");

        var knives = Find.FactionManager.AllFactionsVisible.First(faction => faction.Name == "Red Knives");
        var league = Find.FactionManager.AllFactionsVisible.First(faction => faction.Name == "Southern League");
        Check(Send($"The Southern League fears the Red Knives. {both}") is { } about && about.relatedFaction == league && Target(about) == other, "a letter shows the first faction it names, and still leads to the person");
        Check(Send("They carry red knives.").relatedFaction == null && Send("Nobody likes the Red Knives, not even here.").relatedFaction == knives, "words that only look like a faction are none");
        knives.Name = "The Red Knives";
        Check(Send("Smoke over the camp of the Red Knives.").relatedFaction == knives, "a faction is found within a sentence too");
        knives.Name = "Red Knives";

        var ask = Send($"The Red Knives want {Colony.Tag(one)}.", choices: true);
        Check(ask.relatedFaction == knives && Shown(ask) is [_, "No", var third, var fourth] && third == jump && fourth == postpone, "a letter with choices offers the way there too: " + string.Join(", ", Shown(ask)));
        ask.Choices.First(option => OptionText(option) == jump).action();
        Check(LetterList.Contains(ask) && Find.Selector.IsSelected(one), "and stays after the jump");
        one.DeSpawn();
        Check(!Shown(ask).Contains(jump), "the way is gone once they are out of sight");
        GenSpawn.Spawn(one, spot, Map);
        ask.StartTimeout(1);
        var last = ask.Choices.ToList();
        Check(last.Count == 3 && OptionText(last[^1]) == postpone && last[^1].disabled, "when time is up it can only be answered: " + string.Join(", ", Shown(ask)));
        ((ChoiceLetter_Story)ask).choices = """[{"label":"Yes","steps":[{"do":"take_items","name":"Steel","amount":5000}]}]""";
        Check(Shown(ask)[^1] == "Close".Translate(), "and closed if nothing in it is possible: " + string.Join(", ", Shown(ask)));
        ask.Choices.Last().action();

        Find.Selector.ClearSelection();
        one.Destroy();
        other.Destroy();
    }
}
#endif
