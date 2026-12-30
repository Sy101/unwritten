using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;

namespace Unwritten;

public sealed record Built(Type Type, List<string> Problems, List<(string Type, string Name)> Names, string Broken = null);

public static class EventBuilder
{
    private delegate (byte[], List<string>, List<(string, string)>) Compiler(string source, string[] references, ISet<string> allowed);

    private static readonly ConcurrentDictionary<string, Task<Built>> Known = [];
    private static readonly Lazy<Compiler> Load = new(() =>
        Assembly.LoadFrom(Path.Combine(CustomEventsMod.Instance.Content.RootDir, "Compiler", "Unwritten.Compiler.dll")).GetType("Unwritten.EventCompiler").GetMethod("Build").CreateDelegate<Compiler>());

    // Never in the save: one from someone else could bring its own code.
    private static string Folder => Path.Combine(GenFilePaths.ConfigFolderPath, "Unwritten", "Events");

    private static readonly string GameFolder = Path.GetDirectoryName(Environment.ProcessPath);
    private static readonly string[] References =
    [
        .. new[] { "System.Private.CoreLib", "System.Runtime", "System.Linq", "System.Collections", "netstandard", "mscorlib", "Assembly-CSharp", "UnityStubs", "Waylith" }
            .Select(name => Path.Combine(GameFolder, name + ".dll")).Where(File.Exists),
        typeof(StoryEvent).Assembly.Location,
    ];

    public static string Fingerprint(string source) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)));

    public static Task<Built> Build(string source) => Known.GetOrAdd(Fingerprint(source), _ => Task.Run(() =>
    {
        try
        {
            var (image, problems, names) = Load.Value(source, References, Allowed.Names);
            if (image == null) return new Built(null, problems, names);
            var library = new AssemblyLoadContext(null).LoadFromStream(new MemoryStream(image));
            return new Built(library.GetType("Event"), problems, names);
        }
        catch (Exception e)
        {
            return new Built(null, [], [], "the compiler did not work: " + Text.Clean(e.GetBaseException().Message, 300));
        }
    }));

    // Game thread only.
    public static List<string> Missing(Built built)
    {
        var missing = new List<string>();
        foreach (var (type, name) in built.Names.Distinct())
        {
            var kind = GenTypes.GetTypeInAnyAssembly(type);
            if (kind == null || GenDefDatabase.GetDefSilentFail(kind, name, specialCaseForSoundDefs: false) != null) continue;
            Colony.Match(name, GenDefDatabase.GetAllDefsInDatabaseForDef(kind), out string hint);
            missing.Add($"there is no {kind.Name} called \"{Text.Clean(name, 60)}\".{hint}");
        }
        return missing;
    }

    public static void Approve(string source)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, Fingerprint(source) + ".cs"), source);
    }

    public static Task<Built> Approved(string fingerprint)
    {
        if (Rehearsal.On && fingerprint != null && Known.TryGetValue(fingerprint, out var trying)) return trying; // What is being rehearsed is not approved yet.
        return ApprovedSource(fingerprint) is { } source ? Build(source) : null;
    }

    private static string ApprovedSource(string fingerprint)
    {
        if (fingerprint?.Length != 64 || !fingerprint.All(char.IsAsciiHexDigit)) return null; // It comes from a save, and becomes part of a path.
        string file = Path.Combine(Folder, fingerprint + ".cs");
        if (!File.Exists(file)) return null;
        string source = File.ReadAllText(file);
        return Fingerprint(source) == fingerprint ? source : null;
    }

    // Without the report on the colony, which is different every hour.
    public static string KeyOf(Draft draft) => Fingerprint(string.Join('\n', typeof(StoryEvent).Module.ModuleVersionId, typeof(GameMaster).Module.ModuleVersionId, VersionControl.CurrentVersionStringWithRev,
        Find.World.ConstantRandSeed, draft.mapId, draft.id, draft.due, draft.title, draft.idea, GameMaster.Current.Personality, GameMaster.Current.ToKnow, Briefing.Language).Replace("\r", "")); // A line break comes back from a save as \r\n.

    public static void Finish(string key, string source, bool threat)
    {
        Approve(source);
        File.WriteAllText(Path.Combine(Folder, key + ".txt"), $"{threat} {Fingerprint(source)}");
    }

    public static (string source, bool threat)? Finished(string key)
    {
        string file = Path.Combine(Folder, key + ".txt");
        return File.Exists(file) && File.ReadAllText(file).Split(' ') is [var threat, var code] && ApprovedSource(code) is { } source ? (source, threat == bool.TrueString) : null;
    }

    public static void Unfinish(string code)
    {
        foreach (string file in Directory.GetFiles(Folder, "*.txt")) if (File.ReadAllText(file).EndsWith(code)) File.Delete(file);
    }
}
