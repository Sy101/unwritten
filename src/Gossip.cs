using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;

namespace Unwritten;

[StaticConstructorOnStartup]
public static class Gossip
{
    private const int MaxLately = 800, MaxEarlier = 400;
    private const int DiscussedTicks = 5000; // For this long RimTalk may still talk about a new letter, and then sends its text itself (TalkRequest.IsExpired).

    public static readonly string Listeners = string.Join(", ", new (string name, string type, Action<Type> link)[]
    {
        ("RimTalk", "RimTalk.API.RimTalkPromptAPI", LinkRimTalk),
        ("EchoColony", "EchoColony.TalesCache", LinkEchoColony),
    }.Where(mod => Link(mod.name, GenTypes.GetTypeInAnyAssembly(mod.type), mod.link)).Select(mod => mod.name));

    internal static bool Link(string mod, Type api, Action<Type> link)
    {
        if (api == null) return false;
        try
        {
            link(api);
            return true;
        }
        catch (Exception e)
        {
            Log.Message($"[Unwritten] This version of {mod} can't be told the story. {e.GetBaseException().Message}");
            return false;
        }
    }

    internal static void LinkRimTalk(Type api)
    {
        // Not InjectEnvironmentSection: RimTalk's own prompt leaves out what that adds to the events (1.4.10).
        var register = api.GetMethod("RegisterEnvironmentHook") ?? throw new MissingMethodException(api.Name, "RegisterEnvironmentHook");
        object events = api.Assembly.GetType("RimTalk.API.ContextCategories+Environment")?.GetField("Events")?.GetValue(null) ?? throw new MissingFieldException("ContextCategories.Environment", "Events");
        register.Invoke(null, ["sy101.unwritten", events, Enum.Parse(register.GetParameters()[2].ParameterType, "Append"), (Func<Map, string, string>)Add, 100]);
    }

    // EchoColony has no interface for other mods. It forbids its AI to mention anything that is not in these lists.
    internal static void LinkEchoColony(Type tales)
    {
        MethodInfo Find(string name, Type returns) => tales.GetMethod(name) is { } method && method.ReturnType == returns ? method : throw new MissingMethodException(tales.Name, name);
        var (chat, conversation) = (Find("GetTalesFor", typeof(List<string>)), Find("GetTalesForPair", typeof((List<string>, List<string>))));
        var harmony = new Harmony("Sy101.Unwritten.Gossip");
        harmony.Patch(chat, postfix: new(typeof(Gossip), nameof(AfterTales)));
        harmony.Patch(conversation, postfix: new(typeof(Gossip), nameof(AfterSharedTales)));
    }

    // A new list, because EchoColony keeps the one it returns.
    private static void AfterTales(ref List<string> __result) => __result = WithStory(__result);

    private static void AfterSharedTales(ref (List<string>, List<string>) __result) => __result.Item1 = WithStory(__result.Item1);

    private static List<string> WithStory(List<string> tales) => Add(null, "") is not "" and var story ? [.. tales, story] : tales;

    // RimTalk calls this several times for each request.
    internal static string Add(Map map, string events) =>
        Settings.Current.gossip && GameMaster.Current is { Active: true } master ? Briefing.Safely("the story for other mods", () => Write(master, events)) ?? events : events;

    private static string Write(GameMaster master, string events)
    {
        var listed = events.Split('\n').Where(line => line != "").ToList();
        var story = Steps.Goals(master).Select(goal => "Still to be managed in time: " + goal).ToList();
        int room = MaxLately;
        // Three days, the least of Settings.recentDays: with more, the chronicle could tell the same again.
        foreach (var line in master.Log.Reverse().TakeWhile(line => Now - line.tick < 3 * GenDate.TicksPerDay).Where(line => line.told && !line.common).DistinctBy(line => line.text))
        {
            int hours = (Now - line.tick) / GenDate.TicksPerHour;
            string age = $" ({(hours < 24 ? $"{Math.Max(1, hours)}h" : $"{hours / 24}d")} ago)"; // As RimTalk writes it, so that another letter with the same title is not taken for this one.
            int same = listed.FindIndex(letter => letter.EndsWith(age) && line.text.StartsWith(Text.Clean(letter[..^age.Length], 80) + ": "));
            if (same >= 0 && Now - line.tick <= DiscussedTicks) continue;
            string text = Retold(line.text);
            if ((room -= text.Length) < 0) break;
            if (same >= 0) listed.RemoveAt(same);
            story.Add(text + age);
        }
        if (master.Chronicle.LastOrDefault(line => !line.lasting) is { text.Length: <= MaxEarlier } earlier) story.Add($"Longer ago (today is {Briefing.Day(Now)}): {Text.ForPlayer(earlier.text)}");
        return story.Count == 0 ? events : string.Join("\n", [.. listed, "The talk of the colony:", .. story]);
    }

    // The log speaks to our AI, which is "you" there.
    private static string Retold(string text)
    {
        text = Regex.Replace(text, @"^Opinion ([+-])\S+ for \S+ hours of (.+) about (.+?): ", found => $"{found.Groups[2]} thinks {(found.Groups[1].Value == "+" ? "better" : "worse")} of {found.Groups[3]} now: ");
        text = Regex.Replace(text, @"^The player(?= answered |'s people )", "The colony");
        text = Regex.Replace(text, @"^You (?=answered: |ignored them$|ended the )", _ => $"The higher being {Prayers.Name} ");
        return Text.ForPlayer(text.Replace(" turned to you (", $" turned to the higher being {Prayers.Name} ("));
    }
}
