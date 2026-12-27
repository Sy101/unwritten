using System.Text.RegularExpressions;

namespace Unwritten;

public static partial class Steps
{
    // Anybody else would give away where the kidnapped, the hidden or those in undiscovered rooms are.
    public static bool InSight(Pawn pawn) => pawn.Spawned && Colony.Lived(pawn.Map) && !pawn.Fogged() && !pawn.IsHiddenFromPlayer();

    private static Pawn WhoIsNamed(string words)
    {
        var people = Find.Maps.SelectMany(map => map.mapPawns.AllPawnsSpawned).Where(pawn => pawn.RaceProps.Humanlike && InSight(pawn)).ToList();
        return Regex.Matches(words, @"#(\d+)").Select(number => people.Find(pawn => pawn.thingIDNumber.ToString() == number.Groups[1].Value)).FirstOrDefault(pawn => pawn != null);
    }

    private static Faction FactionNamed(string words) => Colony.Factions
        .SelectMany(faction => Spellings(CleanName(faction.Name)).Where(name => Text.Mentions(words, name)).Select(name => (faction, name, at: words.IndexOf(name, StringComparison.Ordinal))))
        .OrderBy(found => found.at).ThenByDescending(found => found.name.Length).FirstOrDefault().faction;

    // "The Red Knives" are "the Red Knives" within a sentence. A name of one word could be any word then.
    private static string[] Spellings(string name) => name.Contains(' ') ? [name, char.ToLowerInvariant(name[0]) + name[1..]] : [name];
}
