using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using Unwritten;

if (args is ["--setting-sources", "", "auth", "status"] or ["auth", "status"] or ["login", "status" or "--status"]) return FakeSignIn(args[^1] == "--status" ? "antigravity" : args[0] == "login" ? "codex" : "claude");
if (args is ["app-server", ..] || args.Contains("--verbose") && !args.Contains("--json-schema")) return FakeLimits(args[0] == "app-server", args);
if (args.Length > 0 && args[0] is "--setting-sources" or "-p" or "exec" or "--input-format") return FakeProgram(args);
if (args.Length == 5 && args[0] is "ask" or "ask-custom") return await AskReal(args[1], args[2], args[3], args[4], args[0] == "ask-custom");
if (args is ["models", var listedAt]) { await WebAi.Models(listedAt, ""); return 0; }
return await Checks();

static async Task<int> AskReal(string id, string model, string effort, string report, bool custom)
{
    var clock = Stopwatch.StartNew();
    var service = Service.Get(id);
    string address = service.Local ? Environment.GetEnvironmentVariable("UNWRITTEN_ADDRESS") ?? Service.LocalAddress : service.Url;
    string text = File.ReadAllText(report);
    bool written = text.Contains("\nThe player writes to you: «"), prayed = !written && text.Contains("\n=== SPOKEN TO YOU ===\n");
    string rules = Protocol.RulesFor(Environment.GetEnvironmentVariable("UNWRITTEN_PERSONALITY") is { Length: > 0 } name ? Personalities()[name] : Protocol.Balanced) + (custom ? EventProtocol.CustomRules : "") + (text.Contains(Protocol.ToKnowTitle) ? Protocol.ToKnowRules : "") + (prayed || written ? Protocol.AnswerRulesFor(prayed, written) : "");
    string schema = custom ? EventProtocol.WithCustom(Protocol.Schema) : Protocol.Schema;
    if (prayed || written) schema = Protocol.WithAnswer(schema);
    string[] talk = Regex.Split(text, @"(?=\n\n=== (?:YOU ASKED|YOUR PLAN))");
    var reply = service.Program != null
        ? await Programs.Ask(service, Programs.Find(service.Program, ""), model, effort, rules, schema, talk, TimeSpan.FromSeconds(600), default)
        : await WebAi.Ask(service, address, Environment.GetEnvironmentVariable("UNWRITTEN_KEY") ?? "", model, effort, rules, schema, talk, TimeSpan.FromSeconds(600), default);
    Console.OutputEncoding = new UTF8Encoding(false);
    Console.WriteLine($"{clock.Elapsed.TotalSeconds:0} s\n{reply.Error}{reply.Answer}");
    return reply.Error == null ? 0 : 1;
}

static Dictionary<string, string> Personalities()
{
    var defs = new XmlDocument();
    defs.Load(Path.Combine(Mod, "Defs", "Storyteller.xml"));
    return defs.SelectNodes("//StorytellerDef[modExtensions/li/text]").Cast<XmlNode>().ToDictionary(def => def["defName"].InnerText, def => def.SelectSingleNode("modExtensions/li/text").InnerText.Trim());
}

static int FakeSignIn(string id)
{
    string login = Environment.GetEnvironmentVariable("UNWRITTEN_LOGIN") ?? (id == "claude" && Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY") != null ? "api_key" : "claude.ai");
    if (login == "crash") { Console.Error.WriteLine("Fake crash"); return 3; }
    if (id == "claude") Console.Write(new JsonObject { ["loggedIn"] = login != "none", ["authMethod"] = login }.ToJsonString());
    if (id == "codex") Console.Error.WriteLine(login switch { "none" => "Not logged in", "api_key" => "API key configured - sk-fake-***67890", _ => "Logged in using ChatGPT" });
    return login == "none" ? 1 : 0;
}

// Like the real Codex, it waits for more after answering.
static int FakeLimits(bool codex, string[] args)
{
    string asked = Console.ReadLine() + (codex ? Console.ReadLine() + Console.ReadLine() : "");
    bool signedOut = Environment.GetEnvironmentVariable("UNWRITTEN_LOGIN") == "none" || codex && !new[] { "model_provider=\"openai\"", "chatgpt_base_url=\"https://chatgpt.com/backend-api/\"", "openai_base_url=\"https://chatgpt.com/backend-api/codex\"", "features.plugins=false" }.All(args.Contains);
    if (codex && asked.Contains("account/rateLimits/read")) Console.WriteLine("""{"id":1,"result":{}}""" + "\n" + (signedOut ? """{"error":{"code":-32600,"message":"authentication required"},"id":2}"""
        : """{"id":2,"result":{"rateLimits":{"primary":{"usedPercent":0,"windowDurationMins":300,"resetsAt":1798223397},"secondary":{"usedPercent":100,"windowDurationMins":10080,"resetsAt":null}}}}"""));
    if (!codex && asked.Contains("get_usage")) Console.WriteLine("""{"type":"control_response","response":{"subtype":"success","request_id":"1","response":{"rate_limits":""" + (signedOut ? "null" : """
        {"limits":[{"kind":"session","percent":42,"resets_at":"2026-12-25T15:10:00+00:00","scope":null},{"kind":"weekly_all","percent":87,"resets_at":"2026-12-27T10:00:00+00:00","scope":null},{"kind":"weekly_scoped","percent":12,"resets_at":null,"scope":{"model":{"display_name":"Fable"}}},{"kind":"weekly_all","percent":null},{"kind":"new"}]}
        """.Trim()) + "}}}");
    Thread.Sleep(100_000);
    return 0;
}

static int FakeProgram(string[] args)
{
    string folder = Environment.GetEnvironmentVariable("UNWRITTEN_FAKE") ?? throw new Exception("UNWRITTEN_FAKE is not set");
    Console.OutputEncoding = new UTF8Encoding(false);
    string prompt = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8).ReadToEnd();
    bool claude = args[0] is "--setting-sources" or "-p";
    var parts = claude ? JsonNode.Parse(prompt)["message"]["content"].AsArray().Select(part => (string)part["text"]).ToList() : [];
    if (claude)
    {
        prompt = string.Concat(parts);
        Console.Write("""{"type":"system","subtype":"init","tools":["StructuredOutput"]}""" + "\n");
    }
    int number = Directory.GetFiles(folder, "prompt-*.txt").Length + 1;
    File.WriteAllText(Path.Combine(folder, $"prompt-{number:000}.txt"), prompt);
    File.WriteAllText(Path.Combine(folder, $"parts-{number:000}.txt"), parts.Count.ToString());
    File.WriteAllLines(Path.Combine(folder, $"args-{number:000}.txt"), args);
    File.WriteAllLines(Path.Combine(folder, $"env-{number:000}.txt"), Environment.GetEnvironmentVariables().Keys.Cast<string>().Append("TTL=" + Environment.GetEnvironmentVariable("CLAUDE_CODE_PROMPT_CACHE_TTL")));

    string next = Directory.GetFiles(folder, "answer-*.json").Order().FirstOrDefault();
    var script = next == null ? [] : Object(File.ReadAllText(next));
    if (next != null) File.Delete(next);
    switch ((string)script["mode"])
    {
        case "hang": Thread.Sleep(100_000); return 0;
        case "refuse": Console.Error.WriteLine("warning: x\nERROR: No such model.\nERROR: No such model."); return 1;
        case "failed": Console.Write("""{"event":"result","result":{"status":"ERROR","response":"","error":"Quota used up"}}"""); return 1;
        case "old": Console.Error.WriteLine($"Error: unknown configuration field `{script["answer"]}` for -c/--config. Use a dedicated flag or set the key in config.toml."); return 1;
        case "quote": Console.Error.WriteLine("unknown configuration field `skills.include_instructions`"); break;
        case "crash": Console.Error.WriteLine("Fake crash"); return 3;
        case "garbage": Console.Write("Sure! Here is <b>your</b> plan: {\"events\": [oops"); return 0;
        case "limit": Console.Write("""{"type":"result","is_error":true,"result":"Usage limit reached"}"""); return 1;
        case "wrong": Console.Write("""{"type":"result","is_error":false,"structured_output":{"lookups":5,"events":[7,{"title":{},"steps":"x"},{"in_hours":"soon","steps":[null,{"do":"event","name":12},{"do":"rm -rf"}]}],"rolls":"all","weather":[{"name":null}],"notes":[],"reason":3}}"""); return 0;
    }
    var answer = script["answer"]?.DeepClone() ?? JsonNode.Parse("""{"lookups":[],"events":[],"rolls":[],"notes":"","reason":"A quiet day."}""");
    Console.Write(args[0] switch
    {
        "exec" => answer.ToJsonString() + "\n",
        "--input-format" => "{\"event\":\"init\",\"init\":{}}\n" + new JsonObject { ["event"] = "result", ["result"] = new JsonObject { ["status"] = "SUCCESS", ["response"] = $"```json\n{answer.ToJsonString()}\n```" } }.ToJsonString() + "\n",
        _ => new JsonObject { ["type"] = "result", ["is_error"] = false, ["structured_output"] = answer, ["modelUsage"] = script["modelUsage"]?.DeepClone() ?? JsonNode.Parse("""{"claude-sonnet-5-6":{"inputTokens":2000,"outputTokens":800,"cacheReadInputTokens":9000,"cacheCreationInputTokens":1000,"costUSD":0.032,"costBasis":"list"}}""") }.ToJsonString(),
    });
    return 0;
}

static async Task<int> Checks()
{
    var english = Entries(Path.Combine(Mod, "Languages", "English", "Keyed", "Unwritten.xml")).ToDictionary(entry => entry.Key, entry => entry.Value.text);
    Translations(english);
    Phrase.EnglishOf = key => english.TryGetValue(key, out string text) ? text.Replace("\\n", "\n") : key;
    Check(new Phrase("Unwritten.TimedOut", "Testco", "9").English == "Testco did not answer within 9 seconds." && new Phrase("Unwritten.List", "a {1} $1", null).English == "a {1} $1, ", "words are filled in as they are");
    Phrase nested = new("Unwritten.NoNewPlan", new Phrase("Unwritten.ServiceSaid", "Testco", "\"no\""));
    Check(Phrase.Load(nested.Saved, "").English == nested.English && ((Phrase)"plain").Saved == "" && Phrase.Load("", "plain").English == "plain" && Phrase.Load("""["Unwritten.NoNewPlan",["Unwritten.Gone"]]""", "old").English == "old" && Phrase.Load("[[", null).English == "", "a saved text can still be translated, and a damaged one doesn't matter");

    Check(Text.Clean("<color=red>Bob</color> {0} (*Name)x(/Name)\0\u0007\uFFFF", 100) == "Bob (0) x", "tags, braces and control characters are removed");
    Check(Text.Clean("HP <50 and mood >20, <min and mood > max", 100) is var compared && compared.Contains("50 and mood") && compared.Contains("min and mood"), "text between < and > stays: " + compared);
    Check(Text.Clean("<size=20><b>a</b></size><color=#ff0000ff>b</color><#ff0000>c</color><font color=\"red\" size=3>d</font>e<br />f</B>", 100) == "abcdef", "but no tag does");
    Check(Text.Clean("a\ud83d", 10) == "a" && Text.Clean("\ud83d\ude00", 10) == "\ud83d\ude00", "half an emoji is dropped, a whole one stays");
    Check(Text.Clean("a\n\n\n\nb  c", 50, lines: true) == "a\n\nb c" && Text.Clean("abcdef", 3) == "abc" && Text.Clean(null, 5) == "", "line breaks, length and null");
    Check(Text.Likeness("MedicineHerbal", "herbal medicine") > Text.Likeness("MedicineHerbal", "steel"), "likeness");
    Check(Text.Likeness("Tranca", "tranca!") == 1 && Text.Likeness("Green Tranca", "Tranca") == 0.9f && Text.Likeness("a", "b") == 0, "the same name is more alike than one it is a part of");
    Check(Text.Likeness("abab-x", "ABA c") == 2f * 2 / 7 && Text.Likeness("Steel!", "st eel") == 1 && Text.Likeness(null, "?") == 1 && Text.Likeness("a", "ab") == 0 && Text.Likeness(new string('a', 300) + "b", "abc") == 2f * 1 / 302,
        "a repeated pair of letters counts once, but its length counts in full");
    Check(Text.IsPlain("Herbal-Medicine", "herbalmedicine") && Text.IsPlain(null, "") && !Text.IsPlain("herbal", "herbalmedicine") && !Text.IsPlain("herbal medicines", "herbalmedicine"), "names are compared by their letters and digits only");
    Check(Text.Mentions("For Rose.", "Rose") && Text.Mentions("x #12, y", "#12") && !Text.Mentions("the sun rose, Rosemary, #123", "Rose") && !Text.Mentions("#123", "#12") && !Text.Mentions("a", ""), "names are found as whole words");
    Check(Text.Mentions("昨晚Rose死了", "Rose") && Text.Mentions("小明死了", "小明") && Text.Mentions("로즈가 죽었다", "로즈") && Text.Mentions("Rose#12死了", "#12") && Text.Mentions("Rose #12s Bett", "#12") && !Text.Mentions("#123死了", "#12"), "also next to letters of a language without spaces");
    Check(Text.ForPlayer("Rose #12は眠る。#7さん, Rose #12s Bett") == "Roseは眠る。さん, Roses Bett", "and so are the numbers of people");
    Check(Text.EndsWithName("昨晚Rose", "Rose") && Text.EndsWithName("昨晚小明", "小明") && Text.EndsWithName("кровать Розы", "Роза") && Text.EndsWithName("Das Bett Roses", "Rose") && !Text.EndsWithName("a primrose", "Rose") && !Text.EndsWithName("Rose und", "Rose") && Text.EndsWithName("ask rose", "Rose") && !Text.EndsWithName("A meal for", "Ford") && !Text.EndsWithName("Sie spricht mit", "Mita") && !Text.EndsWithName("Dann", "Dan") && !Text.EndsWithName("x", ""), "a name before a number is known with another ending too");
    var odd = Object("""{"a":"x","b":3,"c":[1,{"d":true}]}""");
    Check(odd.Str("b") == "" && odd.Num("a") == null && odd.Num("b") == 3 && odd.List("c").Count() == 1 && !odd.List("a").Any(), "wrong JSON types never throw");
    // The game's own way to write and read a text in a save, on Windows.
    static string SaveAndLoad(string text)
    {
        var file = new MemoryStream();
        using (var writer = XmlWriter.Create(file, new XmlWriterSettings { Indent = true, NewLineChars = "\r\n" })) writer.WriteElementString("steps", text);
        file.Position = 0;
        var document = new XmlDocument();
        document.Load(new XmlTextReader(new StreamReader(file)));
        return document.DocumentElement.InnerText.Replace("\\n", "\n");
    }
    var saved = new JsonArray("a\nb", "c\\name");
    string loaded = saved.ToJsonString();
    for (int round = 1; round <= 3; round++)
    {
        loaded = SaveAndLoad(loaded);
        Check(Json.Array(loaded).ToJsonString() == saved.ToJsonString(), $"line breaks survive saving and loading, round {round}");
    }
    var ours = new JsonObject { ["f"] = 2.5f, ["i"] = 7 };
    Check(ours.Num("f") == 2.5f && ours.Num("i") == 7 && Json.Num(Object("""{"n":1e999}"""), "n") == null, "numbers we wrote ourselves can be read back");
    var written = Object("""{"a":"24","b":" -5.5 ","c":"24 hours","d":"1,5","e":"","f":"NaN","g":true,"h":[7]}""");
    Check(written.Num("a") == 24 && written.Num("b") == -5.5f && "cdefghi".All(key => written.Num(key.ToString()) == null), "a number written as text is read, but nothing that only looks like one");
    var personalities = Personalities();
    Check(personalities.Count == 5 && personalities.Values.All(text => text.Length is > 300 and <= 1500 && Protocol.RulesFor(text) is var rules && rules.Contains(text) && !rules.Contains("[PERSONALITY]")),
        "five storytellers have a personality, and it is in the rules");
    string whole = Protocol.WithAnswer(EventProtocol.WithCustom(Protocol.Schema));
    // Windows allows 32,767. Each quote gets a backslash there, and the program and its other arguments need room too.
    string longest = Protocol.RulesFor(new string('x', 1500), quests: true) + EventProtocol.CustomRules + Protocol.ToKnowRules + Protocol.AnswerRulesFor(true, true) + whole;
    int length = longest.Length + longest.Count(c => c == '"');
    Check(JsonNode.Parse(Protocol.Schema) is JsonObject && JsonNode.Parse(Protocol.ChapterSchema) is JsonObject && JsonNode.Parse(Protocol.CheckSchema) is JsonObject && JsonNode.Parse(Protocol.LetterCheckSchema) is JsonObject && Protocol.ChapterRules.Contains("[PERSONALITY]") && JsonNode.Parse(whole)["properties"] is JsonObject parts && parts["answer"] != null && parts["custom"] != null && length < 31_000 && EventProtocol.WriterRules.Length + Protocol.ToKnowRules.Length + string.Join(" ", Allowed.GameTypes).Length < 28_000, $"the schema is valid and fits on a Windows command line: {length}, {longest.Length}");

    Check(Protocol.RulesFor("") is var unusual && Protocol.RulesFor("", unusual: false) is var ordinary && unusual.Contains(" Your first idea is") && !ordinary.Contains("first idea") && ordinary.Contains("Do not repeat an event you used recently.") && ordinary.Contains("- Let real events"), "the player can switch off the search for unusual events");
    string[] skyless = [Protocol.RulesFor("I like the weather.", weather: false), EventProtocol.WithCustom(Protocol.WithAnswer(Protocol.SchemaFor(false)))];
    Check(skyless[0].Split('\n').Where(line => line.Contains("weather", StringComparison.OrdinalIgnoreCase)).Select(line => line.Trim()).SequenceEqual(["I like the weather."]) && !skyless[1].Contains("weather") && JsonNode.Parse(skyless[1])["properties"]["rolls"] != null, "weather that is left to the game is in no rule and not in the schema");

    string[] slips = ["{\"when\":\"hurt\",\"when\":\"sick\"}}", "[{\"when\":\"hurt\",\"text\":\"So \"brave\".\"}]}", "[{\"when\":\"hu"];
    Check(slips.All(slip => Json.Inside("Here: {\"events\":[{\"title\":\"A\"}],\"reason\":\"x\",\n \"remarks\": " + slip) is { Count: 2 } kept && kept.Str("reason") == "x") && Json.Inside("{\"remarks\":[{],\"reason\":\"x\"}") == null, "a slip in the remarks doesn't cost the plan");
    Check(Json.Inside("{\"feeling\":{\"change\": +12,\"because\":\"You \\\"gave\\\" +5.\"}}")?["feeling"] is JsonObject felt && felt.Num("change") == 12 && felt.Str("because") == "You \"gave\" +5." && Json.Inside("{\"change\":10+5}") == null, "a number with a plus doesn't either");
    Check(Protocol.RulesFor("", quests: true) is var reminds && Protocol.RulesFor("") is var quiet && reminds.Contains("ACTIVE QUESTS") && !quiet.Contains("ACTIVE QUESTS") && quiet.Contains("through events.") && quiet.Contains("- Be sparing with gifts."), "the reminders about quests can be switched off, and nothing else goes with them");
    string silent = Protocol.RulesFor("", remarks: false) + Protocol.SchemaFor(weather: true, remarks: false);
    Check(!silent.Contains("remark", StringComparison.OrdinalIgnoreCase) && silent.Contains("In why and reason you speak") && JsonNode.Parse(Protocol.SchemaFor(weather: false, remarks: false))["properties"]["reason"] != null && Protocol.SchemaFor(weather: true) == Protocol.Schema, "nor are remarks that are switched off");

    const string Private = "sk-live-abcdef123456", Plain = "Zq8/x+Yw=0pLm";
    string Hide(string text) => Text.WithoutPrivate(text, [Private, Plain, "", "x", null], ["Jörg O'Neil", "jo", "", null]);
    foreach (string leak in (string[])[
        @"Could not find C:\Users\Jörg O'Neil\AppData\x.exe", @"{""path"":""C:\\Users\\Jörg O'Neil\\x""}", new JsonObject { ["path"] = @"C:\Users\Jörg O'Neil\x", ["who"] = "'Jörg O'Neil'" }.ToJsonString(), "file:///C:/Users/J%C3%B6rg%20O%27Neil/x",
        @"D:\profiles\JÖRG O'NEIL\x", "/home/Jörg O'Neil", "hi Jörg O'Neil!", @"projects\C--Users-Jörg-O-Neil-x", @"Program: D:\Acme GmbH\new tools\codex.exe", @"{""note"":""a\nD:\\Acme GmbH\\x""}", "D:/Acme GmbH/x", @"文件D:\Acme GmbH\x", @"\u0027D:\\Acme GmbH\\x", @"C:\Users\Jörg O'Neil\OneDrive - Acme GmbH\x", "/mnt/Acme GmbH/x", @"a\nJörg O'Neil\n", @"C:\Users\JRGO'N~1\Temp", @"C:\Users\someone else", "/Users/someone/else", "mail someone.else@example.com now", "someone@почта.рф", "someone@xn--p1ai.xn--p1ai",
        "key " + Private, "KEY:" + Plain, new JsonObject { ["k"] = Plain }.ToJsonString(), "?key=" + Uri.EscapeDataString(Plain), "wrong key sk-old-***wxyz", "Authorization: Bearer 0a1b2c3d4e5f", @"token\neyJhbGciOi.eyJzdWIi.abc", "http://me:hunter2@localhost:11434/v1"])
        Check(Hide(leak) is var hidden && !Regex.IsMatch(hidden, @"rg\W*(O|%20O|\\)|neil|JRGO'N~1|someone|sk-|abcdef|Zq8|0pLm|wxyz|0a1b2c|eyJ|hunter2|Acme|new tools", RegexOptions.IgnoreCase) && (hidden.Contains("(user)") || hidden.Contains("(folder)") || hidden.Contains("(key)") || hidden.Contains("(mail)")), $"private: {leak} -> {hidden}");
    const string Harmless = "- #12 Jo, 34, at home: task-oriented, Bearer authentication required. x https://example.com/a?b=1 {\"do\":\"event\",\"target\":\"home\"}";
    Check(Hide(Harmless) == Harmless, "the rest of a report stays as it is: " + Hide(Harmless));
    Check(Text.WithoutPrivate("昨晚小明死了, 昨晚Rose死了, Rosemary", [], ["小明", "Rose"]) == "昨晚(user)死了, 昨晚(user)死了, Rosemary", "private: a user name in a language without spaces");
    Check(Text.WithoutPrivate("пират Ира", [], ["Ира"]) == "пират (user)", "private: a user name is not looked for inside other words");
    Check(Text.WithoutPrivate(@"C:\Users\Felix Smith\a C:\Users\felix.ACME\b C:\Users\Felix Old\c, no C:\Users\Felix here, Felix Smith", [], ["Felix", "Felix Smith"]) == @"(folder)\a (folder)\b (folder)\c, no (folder)\(user) here, (user)", "private: a folder that is called more than the user");
    string tokens = Text.WithoutPrivate("abcdef-123456 AIzaSyA1b2C3 ya29.a0Ab12 AQ.Ab8RN6 org-ZyXwVuTs12345678 user_2xyzDEFghiJKLmnoPQRstuVWX \\norg_2xyzDEFghiJKLmnoPQRstuVWX user_id claude-code@2.1.0", ["abcdef", "abcdef-123456"], []);
    Check(tokens == "(key) (key) (key) (key) (key) (key) \\n(key) user_id claude-code@2.1.0", "private: the longest key first, Google's keys and accounts, but no version numbers: " + tokens);
    var quick = Stopwatch.StartNew();
    foreach (char c in " x\\/.@") Hide(new string(c, 200_000));
    Check(quick.Elapsed.TotalSeconds < 5, $"even 200,000 times the same character is quick: {quick.ElapsedMilliseconds} ms");

    string me = Environment.ProcessPath, folder = Path.Combine(AppContext.BaseDirectory, "offline");
    if (Directory.Exists(folder)) Directory.Delete(folder, true);
    Directory.CreateDirectory(folder);
    Environment.SetEnvironmentVariable("UNWRITTEN_FAKE", folder);
    int count = 0;
    int Running() => Process.GetProcessesByName("FakeClaude").Count(each =>
    {
        try { return each.MainModule.FileName == me; }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    });
    void Next(string mode = "answer", string answer = """{"reason":"x"}""", string more = "") => File.WriteAllText(Path.Combine(folder, $"answer-{++count:00}.json"), $$"""{"mode":"{{mode}}","answer":{{answer}}{{more}}}""");
    int Asked() => Directory.GetFiles(folder, "prompt-*.txt").Length;
    string Sent(string what) => File.ReadAllText(Directory.GetFiles(folder, what + "-*.txt").Order().Last());
    string Arguments() => Sent("args").ReplaceLineEndings("\n");
    string[] Variables() => Sent("env").ReplaceLineEndings("\n").Split('\n');
    void Login(string state) => Environment.SetEnvironmentVariable("UNWRITTEN_LOGIN", state);
    string[] talk = ["Héllo \"wörld\"\n", "\n\ud83d\ude00\nline 2"];
    string heard = null;
    Task<AiReply> Ask(double seconds = 20, CancellationToken cancel = default) => AskAs("claude", "claude-haiku-5-5", "max", seconds, cancel);
    Task<AiReply> AskAs(string id, string model = "x", string effort = "low", double seconds = 20, CancellationToken cancel = default) => Programs.Ask(Service.Get(id), me, model, effort, Protocol.Rules, Protocol.Schema, talk, TimeSpan.FromSeconds(seconds), cancel, text => heard = text);

    Next("answer", """{"reason":"é😀"}""");
    var reply = await Ask();
    Check(reply.Error == null && (string)reply.Answer["reason"] == "é😀", "an answer arrives, accents and emoji intact");
    Check(Sent("prompt") == "Héllo \"wörld\"\n\ud83d\ude00\nline 2", "the report arrives, without the line break at the end of a part");
    Check(Sent("parts") == "2", "what was added to it later is a part of its own, so that Claude reads the rest from its cache");
    string sent = Arguments();
    Check(sent.Contains("--model\nclaude-haiku-5-5\n--effort\nmax\n"), "the model and reasoning level are passed on");
    Check(sent.Contains("--tools\n\n") && sent.Contains(Protocol.Schema.ReplaceLineEndings("\n")), "tools are off and the schema survives quoting");
    Next("crash");
    Check((await Ask()).Error?.English is { } crash && crash.Contains("code 3") && crash.Contains("Fake crash"), "a crash is reported");
    Next("garbage");
    Check((await Ask()).Error?.English is { } garbage && !garbage.Contains('<') && !garbage.Contains('{'), "garbage is reported, cleaned");
    Check(heard.Contains("Here is <b>your</b> plan: {\"events\": [oops"), "and kept word for word for a problem report");
    Next("limit");
    Check((await Ask()).Error?.English == "Claude Code said: Usage limit reached", "Claude's own error is passed on");
    Next("hang");
    var clock = Stopwatch.StartNew();
    Check((await Ask(2)).Error.English.Contains("did not answer") && clock.Elapsed.TotalSeconds < 6, "a hang ends at the time limit");
    Next("hang");
    using var stop = new CancellationTokenSource(500);
    Check((await Ask(20, stop.Token)).Error?.English == "Cancelled.", "a talk can be cancelled");
    await Task.Delay(300);
    Check(Running() <= 1, "no process is left running");
    Check((await Programs.Ask(Service.All[0], Path.Combine(folder, "nothing.exe"), "haiku", "low", "", "", [], TimeSpan.FromSeconds(2), default)).Error.English.StartsWith("Could not run"), "a missing program is reported");
    Check(Programs.Find("claude", @"C:\Windows\System32\cmd.exe") != null && Programs.Find("claude", Path.Combine(folder, "x.cmd")) == null, "scripts are refused");

    Next("answer", """{"reason":"é😀"}""");
    reply = await AskAs("codex", "gpt-6.2-sol", "max");
    sent = Arguments();
    Check((string)reply.Answer?["reason"] == "é😀" && Sent("prompt") == string.Concat(talk), "Codex: report and answer arrive intact " + reply.Error);
    Check(sent.Contains("--model\ngpt-6.2-sol\n") && sent.Contains("model_reasoning_effort=\"max\"") && sent.Contains("features.shell_tool=false") && sent.EndsWith("-\n"), "Codex: model, reasoning level and no tools");
    Check(File.ReadAllText(JsonSerializer.Deserialize<string>(Regex.Match(sent, "model_instructions_file=(\".*\")").Groups[1].Value)) is { } file && file.Contains(Protocol.Rules) && file.Contains(Protocol.Schema) && file.Contains("AGENTS.md"), "Codex: rules and schema are in the file it is told to read");
    string[] nameless = ["skills.include_instructions", "include_environment_context"];
    Check(nameless.All(each => sent.Contains($"\n--config={each}=false\n")), "Codex: the player's skills and the folder are not sent");
    foreach (string[] unknown in (string[][])[[nameless[0]], [nameless[1]], nameless, [nameless[1], nameless[0]]])
    {
        foreach (string each in unknown) Next("old", $"\"{each}\"");
        Next();
        Check((await AskAs("codex")).Error == null && nameless.All(each => Arguments().Contains(each) != unknown.Contains(each)), "Codex: a version that doesn't know this is asked without it, and only without it: " + string.Join(", ", unknown));
    }
    int requests = Asked();
    Next("quote");
    Check((await AskAs("codex")).Error == null && Asked() == requests + 1, "Codex: a request that worked is never sent twice");
    Next("refuse");
    Check((await AskAs("codex")).Error?.English == "Codex said: No such model.", "Codex: its own error is passed on");
    Next("crash");
    Check((await AskAs("codex")).Error?.English is { } stopped && stopped.Contains("code 3") && stopped.Contains("Fake crash"), "Codex: a crash is reported");
    Next("answer", """{"reason":"é😀"}""");
    reply = await AskAs("antigravity", "gemini-helium", "max");
    Check((string)reply.Answer?["reason"] == "é😀" && Arguments().Contains("gemini-helium-high"), "Antigravity: the answer arrives, and the level goes into the model name " + reply.Error);
    Check(Sent("prompt").TrimEnd() is { } line && !line.Contains('\n') && (string)JsonNode.Parse(line)["message"]["content"] is { } told && told.StartsWith(Protocol.Rules) && told.EndsWith(string.Concat(talk)), "Antigravity: rules and report are one line");
    Next();
    Check((await AskAs("antigravity", "gemini-4-neon-low", "low")).Error == null && Arguments().Contains("\ngemini-4-neon-low\n"), "Antigravity: an exact model name stays as it is");
    Next("failed");
    Check((await AskAs("antigravity")).Error?.English == "Antigravity said: Quota used up", "Antigravity: its own error is passed on");

    string[] costly = ["ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN", "ANTHROPIC_BASE_URL", "CLAUDE_CODE_USE_BEDROCK", "CLAUDE_CODE_USE_VERTEX", "CODEX_API_KEY", "OPENAI_API_KEY", "OPENAI_BASE_URL"], plan = ["CLAUDE_CODE_OAUTH_TOKEN", "CODEX_ACCESS_TOKEN"];
    foreach (string name in (string[])[.. costly, .. plan]) Environment.SetEnvironmentVariable(name, "x");
    foreach (var (id, starts) in new[] { ("claude", new[] { "ANTHROPIC_", "CLAUDE_CODE_USE_" }), ("codex", ["OPENAI_", "CODEX_API_KEY"]) })
    {
        Next();
        reply = await AskAs(id);
        var passed = Variables();
        Check(reply.Error == null && !passed.Any(name => starts.Any(name.StartsWith)) && plan.All(passed.Contains), $"{id}: keys, cloud services and other addresses are not passed on, plan logins are {reply.Error}");
        Check(passed.Contains("CLAUDE_CODE_ENTRYPOINT") && passed.Contains("CODEX_INTERNAL_ORIGINATOR_OVERRIDE"), $"{id}: is told who asks");
        Check(passed.Contains("CLAUDE_CODE_DISABLE_ENVIRONMENT_INFO"), $"{id}: Claude Code is told to leave out the folder it runs in");
        Check(passed.Contains("CLAUDE_CODE_DISABLE_TERMINAL_TITLE") && passed.Contains("TTL=5m"), $"{id}: is told not to name the session, and how long to keep the report");
    }
    Next();
    reply = await AskAs("claude-key");
    Check(reply.Error == null && costly.All(Variables().Contains) && !Arguments().Contains("--setting-sources"), "Claude Code with a key: keys, cloud services and its settings files count " + reply.Error);
    Next(more: ""","modelUsage":{"claude-sonnet-5-6":{"inputTokens":10,"outputTokens":7,"costUSD":0.02,"costBasis":"list"}}""");
    Check((await AskAs("claude-key", "sonnet", "low")).Used is { Read: 10, Written: 7, Dollars: > 0.0199 and < 0.0201 }, "Claude Code with a key: what a request cost arrives");
    Check(Programs.ReadClaude("x", """{"is_error":true,"result":"no","modelUsage":{"a":{"inputTokens":10,"outputTokens":7,"costUSD":0.5,"costBasis":"list"}}}""", "", 1) is { Error.English: "x said: no", Used.Dollars: 0.5 }, "and also when the answer is an error");
    async Task<bool> Refused(string id, string login, string because = "is not signed in with a ")
    {
        int prompts = Asked();
        Login(login);
        var refusal = await AskAs(id);
        Login(null);
        return refusal.Unsent && refusal.Error.English.Contains(because) && Asked() == prompts;
    }
    foreach (string login in (string[])["none", "api_key", "api_key_helper", "third_party", "something_new"]) Check(await Refused("claude", login), $"Claude Code: with the login \"{login}\" nothing is asked and the player is told");
    Login("oauth_token");
    Check(await Programs.SignInProblem(Service.Get("claude"), me, default) == null, "Claude Code: a plan token is fine");
    Check(await Refused("claude-key", "claude.ai") && await Refused("claude-key", "oauth_token") && await Refused("claude-key", "none") && await Refused("claude-key", "", ""), "Claude Code with a key: on a plan, signed out or with an unreadable answer, nothing is asked");
    foreach (string name in (string[])[.. costly, .. plan]) Environment.SetEnvironmentVariable(name, null);
    Check(await Refused("claude", "oauth_token"), "Claude Code: a token from somewhere else is not");
    Check(await Refused("claude-key", "oauth_token"), "Claude Code with a key: a token from its settings files is no key either");
    Environment.SetEnvironmentVariable("ANTHROPIC_AUTH_TOKEN", "x");
    Login("oauth_token");
    Check(await Programs.SignInProblem(Service.Get("claude-key"), me, default) == null && await Programs.SignInProblem(Service.Get("claude"), me, default) != null, "Claude Code with a key: the token of a gateway is fine, but never on the plan");
    Environment.SetEnvironmentVariable("ANTHROPIC_AUTH_TOKEN", null);
    Login(null);
    Check(await Refused("codex", "none") && await Refused("codex", "api_key") && await Refused("antigravity", "none"), "Codex and Antigravity: signed out or with a key, nothing is asked");
    Login("none");
    Check(Service.All.Where(each => each.Program != null).All(each => Programs.SignInProblem(each, me, default).Result?.English == Programs.NotSignedIn(each).English), "signed out is told apart from every other problem, so the settings can show how to sign in");
    Login(null);
    if (OperatingSystem.IsWindows())
    {
        string strange = Directory.CreateDirectory(Path.Combine(folder, "O'Brien $x (1)")).FullName;
        File.WriteAllText(Path.Combine(strange, "say.cmd"), "@echo said %*");
        using var shell = Process.Start(new ProcessStartInfo("powershell", ["-NoProfile", "-Command", Programs.SignInCommand(Service.Get("claude-key"), Path.Combine(strange, "say.cmd"))]) { RedirectStandardOutput = true });
        string said = shell.StandardOutput.ReadToEnd().Trim();
        Check(said == "said auth login --console", "the command to sign in works in PowerShell, whatever the folder is called: " + said);
    }
    Check(await Refused("claude", "crash", "Fake crash") && await Refused("codex", "crash", "Fake crash"), "a crash of the sign-in check is reported as one");
    Check(Service.All.Where(each => each.Program != null && each.Id != "claude-key").All(each => Programs.SignInProblem(each, me, default).Result == null), "signed in with the plan, nothing is wrong");

    int before = Asked();
    var limits = await Programs.PlanLimits(Service.Get("claude"), me);
    Check(limits is [{ Name.English: "Five-hour limit", Percent: 42, Model: null, Resets: { } reset }, { Name.English: "Weekly limit", Percent: 87 }, { Percent: 12, Model: "Fable", Resets: null }] && reset.ToUnixTimeSeconds() == 1798211400, "Claude Code: the limits of the plan are read");
    limits = await Programs.PlanLimits(Service.Get("codex"), me);
    Check(limits is [{ Name.English: "Five-hour limit", Percent: 0, Resets: { } next }, { Name.English: "Weekly limit", Percent: 100, Resets: null }] && next.ToUnixTimeSeconds() == 1798223397, "Codex: the limits of the plan are read");
    Login("none");
    clock.Restart();
    Check(await Programs.PlanLimits(Service.Get("claude"), me) == null && await Programs.PlanLimits(Service.Get("codex"), me) == null && await Programs.PlanLimits(Service.Get("claude"), Path.Combine(folder, "nothing.exe")) == null && clock.Elapsed.TotalSeconds < 15, "signed out or missing, there are none, and that is known at once");
    Login(null);
    Check(Asked() == before && Running() <= 1, "reading them asks nothing and leaves no process running");

    const string Key = "sk-secret-0123456789";
    using var server = new HttpListener();
    int port;
    using (var any = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0)) { any.Start(); port = ((IPEndPoint)any.LocalEndpoint).Port; }
    string address = $"http://localhost:{port}/v1", asks = "local", chosen = "some/model:1";
    string[] spoken = ["Héllo"];
    server.Prefixes.Add(address + "/");
    server.Start();
    async Task<(AiReply reply, JsonObject[] sent, string auth)> Web(string effort, string key, double seconds, params (int code, string body)[] answers)
    {
        var asking = WebAi.Ask(Service.Get(asks) with { Name = "Testco" }, address + "/", key, chosen, effort, "RULES", """{"type":"object"}""", spoken, TimeSpan.FromSeconds(seconds), default, text => heard = text);
        var sent = new JsonObject[answers.Length];
        string auth = null;
        for (int i = 0; i < answers.Length; i++)
        {
            var context = await server.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(10));
            auth = context.Request.Url.AbsolutePath + " " + context.Request.Headers["Authorization"];
            sent[i] = Object(await new StreamReader(context.Request.InputStream, Encoding.UTF8).ReadToEndAsync());
            if (answers[i].code == 0) { await asking; context.Response.Abort(); continue; }
            context.Response.StatusCode = answers[i].code;
            context.Response.Close(Encoding.UTF8.GetBytes(answers[i].body), false);
        }
        return (await asking, sent, auth);
    }
    async Task<AiReply> WebReply(int code, string body) => (await Web("low", Key, 20, (code, body))).reply;
    string Says(JsonNode content) => new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["content"] = content } }) }.ToJsonString();

    var web = await Web("low", Key, 20, (200, Says("""{"reason":"é😀"}""")));
    Check((string)web.reply.Answer?["reason"] == "é😀" && web.auth == "/v1/chat/completions Bearer " + Key, "a web service is asked with the key, and its answer arrives");
    Check((string)web.sent[0]["model"] == "some/model:1" && (string)web.sent[0]["reasoning_effort"] == "low" && web.sent[0]["response_format"].ToJsonString() == """{"type":"json_schema","json_schema":{"name":"answer","strict":true,"schema":{"type":"object"}}}"""
        && (string)web.sent[0]["messages"][0]["content"] is { } system && system.StartsWith("RULES") && system.Contains("""{"type":"object"}""") && (string)web.sent[0]["messages"][1]["content"] == "Héllo", "model, reasoning level, rules, schema and report are sent");
    const string Refusal = """{"error":{"message":"unsupported"}}""";
    web = await Web("max", "", 20, (400, Refusal), (422, Refusal), (400, Refusal), (400, Refusal), (400, Refusal), (400, Refusal), (200, Says("<think>{hm}</think>Sure:\n```json\n{\"reason\":\"ok\"}\n```")));
    Check((string)web.reply.Answer?["reason"] == "ok" && web.sent.Select(each => (string)each["reasoning_effort"]).SequenceEqual(["max", "high", null, "max", null, "max", null]) && web.sent.Select(each => (string)each["response_format"]?["type"]).SequenceEqual(["json_schema", "json_schema", "json_schema", "json_object", "json_object", null, null]) && web.auth.EndsWith("completions "), "settings the model refuses are left out, step by step, and no key means none is sent");
    web = await Web("low", "", 20, (500, Refusal), (200, Says("{}")));
    Check(web.reply.Answer != null && (string)web.sent[1]["response_format"]["type"] == "json_object", "a program that breaks on the schema is asked without it");
    Check((await Web("low", "", 20, (500, Refusal), (500, Refusal))).reply.Error?.English.StartsWith("Testco said (500): unsupported") == true, "but not again after any other breakdown");
    reply = await WebReply(200, Says(JsonNode.Parse("""[{"type":"thinking","thinking":[{"type":"text","text":"{no}"}]},{"type":"text","text":"{\"reason\":\"parts\"}"}]""")));
    Check((string)reply.Answer?["reason"] == "parts", "an answer in parts is put together, without the thoughts");
    reply = await WebReply(401, """{"error":{"message":"Wrong \"key\" KEY","code":1}}""".Replace("KEY", Key));
    Check(reply.Error?.English == "Testco said (401): Wrong \"key\" (key)", "an error is passed on once, without the key: " + reply.Error);
    Check(heard.StartsWith("(401) {") && heard.Contains("(key)") && !heard.Contains(Key), "what the service sent is kept for a problem report, without the key: " + heard);
    string[] shapes = ["""[{"error":{"code":400,"message":"why"}}]""", """{"detail":"why"}""", """{"code":"x","error":"why"}"""];
    foreach (string shape in shapes) Check((await WebReply(429, shape)).Error?.English == "Testco said (429): why", "error text is found in " + shape);
    foreach (string bad in (string[])["<html>", "[]", "{}", Says("no plan today"), Says("{oops}"), Says(null), Says("[1]"), Says("""{"a":1,"a":2}""")])
        Check((await WebReply(200, bad)) is { Answer: null, Error.English: { } none } && none.StartsWith("Testco gave no usable answer.") && none.Contains("context length"), "no usable answer: " + bad);
    Check((await WebReply(404, "404 page not found")).Error?.English == "Testco said (404): Not Found", "an error without a text still says something");
    Check((await WebReply(200, """{"error":"Unexpected endpoint"}""")).Error?.English == "Testco gave no usable answer. Unexpected endpoint", "the context length is not blamed for other errors");
    Check((await Web("low", Key, 1, (0, ""))).reply.Error?.English == "Testco did not answer within 1 seconds.", "a silent service ends at the time limit");
    reply = await WebReply(200, """{"usage":{"prompt_tokens":3},"choices":[{"message":{"content":"{}"}}]}""");
    Check(reply.Error.English.Contains("only part of the report"), "a report that was cut off is noticed");
    Check(reply.Used is { Read: 3, Dollars: null }, "and it still counts");
    web = await Web("low", Key, 20, (400, Refusal), (200, """{"usage":{"prompt_tokens":30,"completion_tokens":4,"cost":0.5},"choices":[]}"""));
    Check(web.reply is { Answer: null, Used: { Read: 30, Written: 4, Dollars: 0.5 } }, "an answer that is no good still costs, one that was refused doesn't");
    async Task<JsonObject> SentTo(string service, string model)
    {
        (asks, chosen, spoken) = (service, model, ["Héllo\n", "\n\nmore"]);
        var request = (await Web("low", Key, 20, (200, Says("{}")))).sent[0];
        (asks, chosen, spoken) = ("local", "some/model:1", ["Héllo"]);
        return request;
    }
    static string Shape(JsonObject sent) => string.Join(" ", ((JsonArray)sent["messages"]).Select(each => each["content"] is JsonArray marked
        ? $"{each["role"]}:{string.Join(",", ((JsonObject)marked.Single()).Where(field => field.Key is not ("type" or "text")).Select(field => field.Key + field.Value.ToJsonString()))}" : $"{each["role"]}"));
    var local = await SentTo("local", "qwen3:8b");
    Check(Shape(local) == "system user" && (string)local["messages"][1]["content"] == "Héllo\n\n\nmore" && local.Count == 4, "a local model gets one text, however long the talk is");
    foreach (var (service, model) in new[] { ("openai", "gpt-6.2-sol"), ("openrouter", "~openai/gpt-sol-latest") })
        Check(await SentTo(service, model) is { } gpt && Shape(gpt) == "system user user" && (string)gpt["messages"][1]["content"] == "Héllo" && (string)gpt["messages"][2]["content"] == "\n\nmore", $"GPT gets what was added as its own message, so that it can reuse the report: {service}");
    Check((string)(await SentTo("mistral", "mistral-large-4-0"))["prompt_cache_key"] == "unwritten", "Mistral reuses more with a key");
    Check(await SentTo("openrouter", "~anthropic/claude-sonnet-latest") is { } claude && (string)claude["session_id"] == "unwritten" && Shape(claude) == """system:cache_control{"type":"ephemeral","ttl":"1h"} user user:cache_control{"type":"ephemeral"}""", "Claude is told what to keep");
    Check(Shape(await SentTo("openrouter", "~google/gemini-helium-latest")) == "system user", "but not other models");
    async Task<(JsonObject sent, string asked)> FreeWith(string listed)
    {
        var asking = WebAi.Ask(Service.Get("openrouter"), address, Key, Service.FreeModels, "low", "RULES", "{}", ["Hi"], TimeSpan.FromSeconds(20), default);
        var list = await server.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(10));
        string about = list.Request.Url.PathAndQuery + " " + list.Request.Headers["Authorization"];
        if (listed == null) list.Response.StatusCode = 500;
        list.Response.Close(Encoding.UTF8.GetBytes(listed ?? ""), false);
        var context = await server.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(10));
        var sent = Object(await new StreamReader(context.Request.InputStream).ReadToEndAsync());
        context.Response.Close(Encoding.UTF8.GetBytes(Says("{}")), false);
        await asking;
        return (sent, about);
    }
    Check((string)(await SentTo("openai", "gpt-6.2-sol"))["response_format"]["type"] == "json_object", "services on the web are asked as before");
    await AsksOllama();
    static string Tried(JsonObject sent) => string.Join(" ", [(string)sent["model"], .. (sent["models"] as JsonArray ?? []).Select(each => (string)each)]);
    var free = await FreeWith("""{"data":[{"id":"nvidia/x:free"},{"id":"~recursive/flint-latest:free"},{"id":"~z-ai/glm-latest:free"}]}""");
    Check(Tried(free.sent) == "~z-ai/glm-latest:free ~recursive/flint-latest:free" && (string)free.sent["provider"]?["data_collection"] == "deny" && free.asked == "/v1/models?max_price=0 ", "free models: the best first, then the next, only from hosts that don't train on it: " + Tried(free.sent));
    free = await FreeWith("""{"data":[{"id":"~recursive/flint-latest:free"},{"id":"new/one:free"}]}""");
    Check(Tried(free.sent) == "~recursive/flint-latest:free", "free models: one that is gone is left out");
    free = await FreeWith("""{"data":[{"id":"new/one:free"}]}""");
    Check(Tried(free.sent) == "openrouter/free" && (string)free.sent["provider"]?["data_collection"] == "deny", "free models: if all we know are gone, OpenRouter picks one");
    Check(Tried((await FreeWith(null)).sent) == "~z-ai/glm-latest:free ~recursive/flint-latest:free", "free models: without the list all are tried");
    Check(await SentTo("openrouter", "~google/gemini-helium-latest") is { } paid && paid["models"] == null && paid["provider"] == null, "a model the player chose is never replaced by another");
    var listing = WebAi.Models(address, "");
    var asked = await server.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(10));
    asked.Response.Close(Encoding.UTF8.GetBytes("""{"data":[{"id":"qwen3:8b"},{"id":5},{"id":"mistral"}]}"""), false);
    Check(asked.Request.Url.AbsolutePath == "/v1/models" && (await listing).SequenceEqual(["mistral", "qwen3:8b"]), "the models of a local server are listed");
    await FindsPrograms(server, address);
    server.Stop();
    Check((await WebAi.Models(address, "")).Count == 0, "no server, no models");
    Check(Service.All.All(each => Uri.TryCreate(each.Page, UriKind.Absolute, out var page) && page.Scheme == "https"), "every service has a page to get it from");
    Check((await Web("low", Key, 20)).reply.Error.English.StartsWith("Could not reach Testco"), "a service that is not there is reported");
    Check(Service.All.All(each => each.Models.Length == 0 || each.Models.Any(model => model.id == each.DefaultModel)) && Service.All.Select(each => each.Id).Distinct().Count() == Service.All.Length, "every default model is in its list");

    await AsksThisComputerDirectly();
    await SignsIn();

    string Licence(string file) => File.ReadAllText(Path.Combine(Root, file)).ReplaceLineEndings("\n");
    Check(Licence("mod/LICENSE.txt") == Licence("LICENSE") && Licence("custom-events/mod/LICENSE.txt") == Licence("LICENSE"), "both mods come with the licence");

    CostsAddUp();
    CustomEvents();
    NothingInTheBase();
    NoPrivatePaths();
    Console.WriteLine(failed == 0 ? "PASS" : $"FAIL {failed}");
    return failed;
}

// Answers as in each program's documentation or code.
static async Task AsksOllama()
{
    async Task<(AiReply reply, string asked, JsonObject[] sent)> Ask(string effort, string home, string thinking, params (int code, string body)[] answers)
    {
        using var server = new HttpListener();
        using (var any = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0)) { any.Start(); server.Prefixes.Add($"http://localhost:{((IPEndPoint)any.LocalEndpoint).Port}/"); }
        server.Start();
        var (paths, sent) = (new List<string>(), new List<JsonObject>());
        var asking = WebAi.Ask(Service.Get("local") with { Name = "Testco" }, server.Prefixes.Single() + "v1/", "", "muse", effort, "RULES", """{"type":"object"}""", ["Hi"], TimeSpan.FromSeconds(20), default);
        async Task Serve()
        {
            while (true)
            {
                var context = await server.GetContextAsync();
                string path = context.Request.Url.AbsolutePath, body = await new StreamReader(context.Request.InputStream, Encoding.UTF8).ReadToEndAsync();
                paths.Add(path);
                if (path is not ("/" or "/api/show")) sent.Add(Object(body));
                var (code, text) = path == "/" ? (200, home) : path == "/api/show" ? (200, $$"""{"capabilities":["completion"]{{thinking}}}""") : answers[sent.Count - 1];
                context.Response.StatusCode = code;
                context.Response.Close(Encoding.UTF8.GetBytes(text), false);
            }
        }
        await Task.WhenAny(asking, Serve());
        return (await asking, string.Join(" ", paths), [.. sent]);
    }
    const string Running = "Ollama is running", Levels = ""","thinking":{"values":["low","high"],"default":"high"}""", OnOff = ""","thinking":{"values":[false,true],"default":false}""";
    const string Answer = """{"model":"muse","message":{"role":"assistant","content":"{\"reason\":\"ok\"}","thinking":"{hm}"},"done":true,"done_reason":"stop","prompt_eval_count":30,"eval_count":4}""";

    var own = await Ask("low", Running, Levels, (200, Answer));
    Check(own.asked == "/ /api/show /api/chat" && (string)own.reply.Answer?["reason"] == "ok" && own.reply.Used is { Read: 30, Written: 4 }, $"Ollama is asked at its own address, and its answer arrives: {own.asked}, {own.reply.Error}");
    Check(own.sent[0]["options"].ToJsonString() == """{"num_ctx":32768}""" && own.sent[0]["format"].ToJsonString() == """{"type":"object"}""" && (string)own.sent[0]["think"] == "low" && !(bool)own.sent[0]["stream"] && own.sent[0]["response_format"] == null && ((JsonArray)own.sent[0]["messages"]).Count == 2,
        "with a context length, the schema and the reasoning level: " + own.sent[0].ToJsonString());
    Check((await Ask("low", Running, OnOff, (200, Answer))).sent[0]["think"].ToJsonString() == "true", "a model that can only think or not does think");
    Check((string)(await Ask("low", Running, "", (200, Answer))).sent[0]["think"] == "low", "an Ollama that doesn't say gets the level");
    own = await Ask("low", Running, Levels, (400, """{"error":"\"muse\" does not support thinking"}"""), (400, """{"error":"no schema"}"""), (400, """{"error":"no"}"""), (200, Answer));
    Check(own.reply.Answer != null && own.sent.Select(each => $"{each["think"]}/{each["format"]?.ToJsonString()}").SequenceEqual(["low/{\"type\":\"object\"}", "/{\"type\":\"object\"}", "low/\"json\"", "/\"json\""]), "what it refuses is left out, step by step");
    own = await Ask("low", Running, Levels, (404, """{"error":"model 'muse' not found"}"""));
    Check(own.reply.Error?.English == "Testco said (404): model 'muse' not found", "its errors are passed on: " + own.reply.Error);
    own = await Ask("low", Running, Levels, (200, Answer.Replace(":30", ":3")));
    Check(own.reply.Error?.English.Contains("only part of the report") == true && !own.reply.Error.English.Contains("context length"), "a report that was cut off is noticed, and the player isn't told to set what the mod sets: " + own.reply.Error);
    own = await Ask("low", "<html>KoboldCpp</html>", Levels, (200, """{"choices":[{"message":{"content":"{}"}}]}"""));
    Check(own.asked == "/ /v1/chat/completions" && own.reply.Answer != null, "any other program is asked as before: " + own.asked);
}

static async Task AsksThisComputerDirectly()
{
    using var proxy = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
    proxy.Start();
    int port = ((IPEndPoint)proxy.LocalEndpoint).Port;
    // In a process of its own, because .NET reads the proxy setting only once.
    async Task<string> Asked(string address)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath, ["models", address]);
        start.Environment["HTTP_PROXY"] = $"http://127.0.0.1:{port}";
        start.Environment.Remove("NO_PROXY");
        using var asking = Process.Start(start);
        using var client = await proxy.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(10));
        var reader = new StreamReader(client.GetStream());
        string line = await reader.ReadLineAsync();
        while (await reader.ReadLineAsync() is { Length: > 0 }) { }
        await client.GetStream().WriteAsync("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\n\r\n"u8.ToArray());
        await asking.WaitForExitAsync();
        return line;
    }
    // Only a proxy gets the whole address in the first line.
    foreach (string host in (string[])["localhost", "127.0.0.1"])
        Check(await Asked($"http://{host}:{port}/v1") is var local && local == "GET /v1/models HTTP/1.1", $"a model at {host} is asked without the proxy: {local}");
    Check(await Asked("http://elsewhere.invalid/v1") is var online && online == "GET http://elsewhere.invalid/v1/models HTTP/1.1", "any other address still goes through it: " + online);
}

static async Task FindsPrograms(HttpListener server, string address)
{
    async Task<Found> Look(string answer, string usual = "Usual", int code = 200, params (string, string)[] others)
    {
        var looking = Service.OnThisComputer([.. others, (address, usual)]);
        var asked = await server.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(10));
        asked.Response.StatusCode = code;
        asked.Response.Close(Encoding.UTF8.GetBytes(answer), false);
        return (await looking).SingleOrDefault();
    }
    static string Listed(params (string id, string owner)[] models) => new JsonObject { ["object"] = "list", ["data"] = new JsonArray([.. models.Select(each => new JsonObject { ["id"] = each.id, ["object"] = "model", ["owned_by"] = each.owner })]) }.ToJsonString();

    foreach (var (id, owner, usual, program) in new[]
    {
        ("qwen3:8b", "library", "Ollama", "Ollama"), ("qwen/qwen3-8b", "organization_owner", "LM Studio", "LM Studio"), (@"..\models\new model (Q4).gguf", "llamacpp", "llama.cpp", "llama.cpp"),
        ("qwen3-8b", "llamacpp", "LocalAI", "llama.cpp"), ("qwen3-8b", null, "LocalAI", "LocalAI"), ("/home/me/models/qwen3", "vllm", "vLLM", "vLLM"), ("Qwen3 8B.gguf", "user", "TextGen", "TextGen"),
        ("Qwen3-8B-exl3", "tabbyAPI", "TextGen", "TabbyAPI"), ("koboldcpp/Qwen3-8B", "koboldcpp", "KoboldCpp", "KoboldCpp"), ("qwen3-8b", "llama.cpp", "Jan", "Jan"),
    })
        Check(await Look(Listed((id, owner)), usual) is var found && found == new Found(address, id, program), $"{program} is found with its model: {found}");

    Check(await Look(Listed(("nomic-embed-text", "library"), ("gpt-oss:120b-cloud", "library"), ("glm-4.6:cloud", "library"), ("qwen3:8b", "library"))) is { Model: "qwen3:8b" }, "what can't write or isn't on this computer doesn't count");
    Check(await Look(Listed(("qwen3:8b", "library"), ("mistral", "library"))) is { Model: "" }, "with several models the player picks one");
    Check(await Look(Listed(("mistral", "library")), others: ("http://127.0.0.1:47833/v1", "Closed")) is { Model: "mistral" }, "a port where nothing answers doesn't stop the others");
    Check(await Look(Listed(("glm-4.6:cloud", "library"))) == null, "a model on Ollama's own servers is never taken for a local one");
    Check(await Look(Listed(("gpt-6.2-sol", "remote"))) == null, "nor is an online service behind Jan");
    Check(await Look(Listed(("inactive", "koboldcpp"))) == null, "KoboldCpp without a model has nothing to offer");
    foreach (string other in (string[])[Listed(), "<html><title>My app</title></html>", "", "[]", """{"data":"x"}""", """{"data":[{"id":7,"name":"Golf"}]}""", """{"data":[{"id":"golf","name":"Golf"}]}""", """{"data":[{"id":"golf","id":"polo"}]}"""])
        Check(await Look(other) == null, "another program at the same port is not taken for an AI: " + other);
    Check(await Look("""{"error":{"message":"Invalid API key"}}""", code: 401) == null, "a program that wants a key is not listed");

    var clock = Stopwatch.StartNew();
    var silent = Service.OnThisComputer([(address, "Silent")]);
    var kept = await server.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(10));
    Check((await silent).Count == 0 && clock.Elapsed.TotalSeconds < 8, $"a program that never answers is given up on: {clock.Elapsed.TotalSeconds:0.0} s");
    kept.Response.Abort();
    Check(Service.Places.All(each => new Uri(each.address) is { IsLoopback: true, AbsolutePath: "/v1" }) && Service.Places.Distinct().Count() == 9, "only this computer is searched");
}

// Answers as in the services' documentation, amounts by hand from their price lists.
static void CostsAddUp()
{
    DateTime quiet = new(2026, 12, 25, 12, 0, 0), peak = new(2026, 12, 25, 9, 59, 0), weekend = new(2026, 12, 26, 9, 0, 0);
    void Web(string what, string model, string usage, long read, long written, double? dollars, DateTime? when = null)
    {
        var used = Costs.OfWeb(Object($$"""{"usage":{{usage}}}"""), model, when ?? quiet);
        Check(used != null && (used.Read, used.Written) == (read, written) && (dollars == null ? used.Dollars == null : Math.Abs(used.Dollars.Value - dollars.Value) < 1e-6 * Math.Max(0.1, dollars.Value)), $"cost: {what}: {used}");
    }
    Web("OpenAI, thinking is part of what was written", "gpt-6.2-sol", """{"prompt_tokens":10000,"completion_tokens":2000,"total_tokens":12000,"completion_tokens_details":{"reasoning_tokens":1500}}""", 10000, 2000, 0.04);
    Web("OpenAI, 1,000 new, 4,000 from the cache and 7,000 into it", "gpt-6.2-sol", """{"prompt_tokens":12000,"completion_tokens":0,"total_tokens":12000,"prompt_tokens_details":{"cached_tokens":4000,"cache_write_tokens":7000}}""", 12000, 0, 0.0199);
    const string Deep = """{"prompt_tokens":10000,"completion_tokens":1000,"total_tokens":11000,"prompt_cache_hit_tokens":4000,"prompt_cache_miss_tokens":6000,"prompt_tokens_details":{"cached_tokens":4000}}""";
    Web("DeepSeek", "deepseek-flash", Deep, 10000, 1000, 0.001512);
    Web("DeepSeek at its peak hours", "deepseek-flash", Deep, 10000, 1000, 0.003024, peak);
    Web("DeepSeek at the weekend", "deepseek-flash", Deep, 10000, 1000, 0.001512, weekend);
    Web("Mistral", "mistral-large-4-0", """{"prompt_tokens":77,"completion_tokens":1114,"total_tokens":1191}""", 77, 1114, 0.0023933);
    Web("Qwen, from the cache", "qwen3.7-plus", """{"prompt_tokens":3019,"completion_tokens":104,"total_tokens":3123,"prompt_tokens_details":{"cached_tokens":2048}}""", 3019, 104, 0.00071864);
    Web("Qwen Flash, from the cache", "qwen3.8-flash", """{"prompt_tokens":10000,"completion_tokens":1000,"prompt_tokens_details":{"cached_tokens":6000}}""", 10000, 1000, 0.001166);
    Web("OpenRouter says it itself", "~openai/gpt-sol-latest", """{"prompt_tokens":194,"completion_tokens":2,"total_tokens":196,"cost":0.95,"cost_details":{"upstream_inference_cost":19},"is_byok":false}""", 194, 2, 0.95);
    Web("OpenRouter with the player's own key", "x/y", """{"prompt_tokens":194,"completion_tokens":2,"total_tokens":196,"cost":0.95,"cost_details":{"upstream_inference_cost":19},"is_byok":true}""", 194, 2, 19.95);
    Web("a free model costs nothing", "x/y:free", """{"prompt_tokens":194,"completion_tokens":2,"cost":0}""", 194, 2, 0);
    Web("a model without a known price", "gpt-7", """{"prompt_tokens":10000,"completion_tokens":2000}""", 10000, 2000, null);
    Web("numbers that can't be", "gpt-6-luna", """{"prompt_tokens":100,"completion_tokens":-5,"total_tokens":"x","prompt_tokens_details":{"cached_tokens":900}}""", 100, 0, 0.000001);
    foreach (string none in (string[])["{}", """{"usage":null}""", """{"usage":[]}""", """{"usage":{"prompt_tokens":"many"}}"""]) Check(Costs.OfWeb(Object(none), "gpt-6.2-sol", quiet) == null, "cost: no tokens, no amount: " + none);
    Check(Costs.OfWeb(null, "gpt-6.2-sol", quiet) == null, "cost: an answer that is no object has none");

    // Recorded from a real session of Claude Code, whose amount fits Anthropic's price list. costBasis is from the documentation.
    const string Real = """{"inputTokens":1036,"outputTokens":2975,"thinkingTokens":793,"cacheReadInputTokens":713941,"cacheCreationInputTokens":64616,"webSearchRequests":0,"costUSD":0.7233602,"costBasis":"BASIS"}""";
    Used Claude(string basis, string more = "") => Costs.OfClaude(Object("""{"total_cost_usd":9,"modelUsage":{"claude-opus-5-5":REAL}}""".Replace("REAL", Real.Replace("BASIS", basis) + more)));
    Check(Claude("list") is { Read: 779593, Written: 2975, Dollars: { } opus } && Math.Abs(opus - 0.7233602) < 1e-6 && Math.Abs((1036 * 4 + 2975 * 20 + 713941 * 0.2 + 64616 * 8) / 1e6 - 0.7233602) < 1e-9, "cost: Claude Code says it itself, and the cache counts as read");
    Check(Claude("managed", ""","claude-haiku-5-5":{"inputTokens":10,"outputTokens":5,"costUSD":0.5,"costBasis":"list"}""") is { Read: 779603, Written: 2980, Dollars: > 1.22 and < 1.23 }, "cost: every model Claude Code used counts");
    Check(Claude("unknown") is { Read: 779593, Dollars: null } && Claude("") is { Dollars: null }, "cost: a price Claude Code only guessed is not shown");
    Check(Costs.OfClaude([]) == null && Costs.OfClaude(Object("""{"modelUsage":{"x":5}}""")) == null, "cost: without tokens there is none");

    string[] own = ["claude", "claude-key", "codex", "antigravity", "local", "openrouter"];
    Check(Service.All.Where(each => !own.Contains(each.Id)).SelectMany(each => each.Models).Where(model => !Costs.Knows(model.id)).Select(model => model.id).ToList() is { Count: 0 }, "cost: every model to choose from has a price");
    Check(string.Join(" ", Service.All.Where(each => each.Paid).Select(each => each.Id)) == "claude-key openai qwen mistral deepseek openrouter", "cost: plans and local models have none");
}

static void CustomEvents()
{
    string game = Environment.GetEnvironmentVariable("RIMWORLD_DIR") ?? @"C:\Program Files (x86)\Steam\steamapps\common\RimWorld", mod = Path.Combine(AddOn, "Assemblies", "Unwritten.CustomEvents.dll");
    if (!File.Exists(mod) || !Directory.Exists(game)) { Check(false, "custom events: build the add-on first, and set RIMWORLD_DIR if the game is somewhere else"); return; }
    string[] references = [.. new[] { "System.Private.CoreLib", "System.Runtime", "System.Linq", "System.Collections", "netstandard", "mscorlib", "Assembly-CSharp", "UnityStubs", "Waylith" }.Select(name => Path.Combine(game, name + ".dll")).Where(File.Exists), mod];
    (byte[] Image, string Problems) Build(string source)
    {
        var (image, problems, _) = EventCompiler.Build(source, references, Allowed.Names);
        return (image, string.Join(" | ", problems));
    }
    string Start(string body, string more = "") => "public class Event : StoryEvent\n{\n public override void Start() { " + body + " }\n" + more + "\n}";
    void Passes(string what, string source)
    {
        var (image, problems) = Build(source);
        Check(image != null, $"{what}: {problems}");
    }
    void Refused(string what, string source)
    {
        var (image, problems) = Build(source);
        Check(image == null && problems != "", $"refused: {what}: {(problems.Length > 150 ? problems[..150] : problems)}");
    }

    using (var library = new PEReader(File.OpenRead(Path.Combine(game, "Assembly-CSharp.dll"))))
    {
        var reader = library.GetMetadataReader();
        var real = reader.TypeDefinitions.Select(reader.GetTypeDefinition).Select(type => (type.IsNested ? reader.GetString(reader.GetTypeDefinition(type.GetDeclaringType()).Name) + "/" : reader.GetString(type.Namespace) + ".") + reader.GetString(type.Name)).ToHashSet();
        var wrong = Allowed.GameTypes.Where(name => !real.Contains(name.Contains('/') ? name[(name.LastIndexOf('.') + 1)..] : name)).ToList();
        Check(wrong.Count == 0, "every allowed type exists: " + string.Join(", ", wrong));
    }

    Passes("the example the AI gets passes its own checks", EventProtocol.WriterExample);
    Passes("ordinary code passes", Start("""
        var names = Colonists.Where(p => p.health.hediffSet.hediffs.Any(h => h.def.isBad)).OrderBy(p => p.LabelShort).Select(p => $"{p.LabelShort}: {p.ageTracker.AgeBiologicalYears}").ToList();
        var counts = new Dictionary<string, int> { ["a"] = 1 }; foreach (var (key, value) in counts) Memory[key] = value.ToString();
        foreach (var cell in GenRadial.RadialCellsAround(Map.Center, 5, true)) { if (cell.InBounds(Map) && cell.Standable(Map)) FilthMaker.TryMakeFilth(cell, Map, ThingDefOf.Filth_Blood); }
        string text = names.Count switch { 0 => "none", 1 => names[0], _ => string.Join(", ", names) }; int[] numbers = { 1, 2, 3 }; text += numbers[^1] + (HoursPassed > 3 ? "x" : 'y'.ToString());
        foreach (var cell in CellRect.CenteredOn(Map.Center, 3)) { if (cell.GetFirstPawn(Map) != null) End(); } numbers.Shuffle(); if (Map.listerBuildings.allBuildingsColonist.Any(b => b.TryGetComp<CompPowerBattery>() != null)) End();
        Letter("Hi", text); var older = Colonists.Select(p => new { p, Age = p.ageTracker.AgeBiologicalYears }).Where(x => x.Age > 40).ToList(); older.Clear(); string part = ThingDefOf.Steel.defName.Remove(1);
        int Fact(int n) => n < 2 ? 1 : n * Fact(n - 1); Memory["n"] = Fact(5).ToString(); End();
        """, "private IEnumerable<Pawn> Hurt() { foreach (var p in Colonists) if (p.Downed) yield return p; }\n private const int Days = 3;"));
    Passes("copies, the event's own lists and the state of this game may be changed", Start("""
        var around = GenAdj.CardinalDirections.ToList(); around.Shuffle(); around[0] = IntVec3.North; Array.Sort(new[] { 2, 1 }); int[] mine = { 1, 2 }; Array.Reverse(mine); GenCollection.SortBy(around, c => c.x);
        foreach (var side in GenAdj.CardinalDirections.Reverse()) { var cell = Map.Center + side; cell.x++; } var first = GenAdj.CardinalDirections[0]; first.x = 5; var spot = IntVec3.Invalid; spot = Map.Center; spot.z = 1;
        var sides = GenAdj.DiagonalDirections; sides = GenAdj.CardinalDirections; int count = sides.Length; count++; bool allowed = Thing.allowDestroyNonDestroyable; allowed = true; var def = ThingDefOf.Steel; def = ThingDefOf.WoodLog;
        var parts = ThingDefOf.Human.race.body.AllParts.ToList(); parts.Clear(); var label = def.label; label = label.Remove(1); string name = def.LabelCap; name += "x"; var wanted = new List<ThingDef>(); wanted.Add(ThingDefOf.Steel); wanted.Remove(def);
        var weather = Find.CurrentMap.weatherManager; weather.curWeatherAge = 0; Find.TickManager.CurTimeSpeed = TimeSpeed.Normal; Map.weatherManager.curWeatherAge++;
        foreach (var pawn in Colonists) { var health = pawn.health; health.hediffSet.hediffs.RemoveAll(h => h.def.isBad); pawn.needs.mood.CurLevel = 1; } End();
        var steel = Map.listerThings.ThingsOfDef(ThingDefOf.Steel).ToList(); steel.RemoveAll(t => t.stackCount < 5); steel.Clear(); var few = Map.listerThings.AllThings.TakeRandomDistinct(3); few.RemoveAt(0); Map.listerThings.AllThings[0].HitPoints = 5;
        var own = Colonists; own.RemoveAll(p => p.Downed); var parms = new IncidentParms(); parms.gifts = new List<Thing>(); parms.gifts.Add(Colonists[0]); Colonists[0].inventory.innerContainer.RemoveAll(t => t.def.IsMeat); Colonists[0].equipment.Remove(null);
        var things = new List<Thing>(); Map.listerThings.AllThings.CopyToList(things); GenCollection.CopyToList(Map.listerThings.AllThings, things); Map.listerThings.AllThings.InRandomOrder(things).First(); Array.Copy(GenAdj.CardinalDirections, new IntVec3[4], 4);
        var hurt = Colonists[0].health.hediffSet.GetNotMissingParts().First(p => p.coverage > 0); hurt = hurt.parent ?? hurt; Colonists[0].TakeDamage(new DamageInfo(DamageDefOf.Cut, 5, hitPart: hurt)); Colonists[0].health.RestorePart(hurt); var wound = HediffMaker.MakeHediff(HediffDefOf.Cut, Colonists[0], hurt); wound.Part = hurt; wound.Severity = 2;
        string shout = ThingDefOf.Steel.LabelCap.Replace("S", "s"); Map.mapPawns.FreeColonistsSpawned[0].health.hediffSet.hediffs.Clear(); Memory["n"] = Convert.ToInt32("3").ToString(CultureInfo.InvariantCulture) + (1.5f).ToString(System.Globalization.CultureInfo.InvariantCulture);
        """));

    foreach (var (what, body) in new[]
    {
        ("files", """System.IO.File.WriteAllText("x", "y");"""), ("programs", """System.Diagnostics.Process.Start("calc");"""),
        ("the internet", "new System.Net.Http.HttpClient();"), ("types at run time", """Memory["x"] = typeof(string).FullName;"""), ("GetType", "var a = this.GetType().Assembly;"),
        ("GetType on a thing", "var a = Map.GetType();"), ("reflection by the game", """GenTypes.GetTypeInAnyAssembly("System.IO.File");"""), ("dynamic", "dynamic d = Map; d.Dispose();"),
        ("our own AI runner", """Programs.Find("claude", "");"""), ("our own web access", """WebAi.Models("", "");"""), ("the API key", """Memory["x"] = Settings.Current.Key;"""), ("our settings", "Settings.Current.aiOn = false;"), ("the game's folders", "Memory[\"x\"] = GenFilePaths.ConfigFolderPath;"),
        ("saving", """GameDataSaveLoader.SaveGame("x");"""), ("quitting", "Root.Shutdown();"), ("Environment", "Environment.Exit(0);"), ("environment variables", """Memory["x"] = Environment.GetEnvironmentVariable("PATH");"""),
        ("threads", "new System.Threading.Thread(() => { }).Start();"), ("tasks", "System.Threading.Tasks.Task.Run(() => { });"), ("unsafe", "unsafe { int x = 1; int* p = &x; }"), ("stackalloc", "Span<int> s = stackalloc int[9];"),
        ("delegates by reflection", "Func<int> f = () => 1; var m = f.Method;"), ("DynamicInvoke", "Delegate d = (Func<int>)(() => 1); d.DynamicInvoke();"), ("expression trees", "System.Linq.Expressions.Expression<Func<int>> e = () => 1; e.Compile();"),
        ("Activator", "Activator.CreateInstance<List<int>>();"),
        ("catch", "try { } catch { }"),
        ("changing a definition", "ThingDefOf.Steel.stackLimit = 1;"), ("changing it step by step", "var def = ThingDefOf.Human; def.race.baseBodySize = 9;"), ("changing it further off", "var race = ThingDefOf.Human.race; race.baseBodySize++;"),
        ("a new definition", "var d = new ThingDef { thingClass = null };"), ("a new definition, empty", "var d = new ThingDef();"),
        ("saving by hand", "Map.ExposeData();"), ("loading a definition again", "ThingDefOf.Steel.PostLoad();"), ("throw", "throw null;"),
        ("moving time", "Find.TickManager.DoSingleTick();"),
        ("changing a definition in a tuple", "(ThingDefOf.Steel.stackLimit, _) = (1, 2);"), ("changing a definition by reference", "var r = __makeref(ThingDefOf.Steel.stackLimit); __refvalue(r, int) = 5;"),
        ("changing a definition's list", "ThingDefOf.Steel.statBases.Clear();"), ("changing a definition's list, carefully", "ThingDefOf.Steel.statBases?.Clear();"), ("a new definition of another kind", "var d = new IncidentDef();"),
        ("changing a definition's list in a variable", "var stats = ThingDefOf.Steel.statBases; stats.Clear();"), ("a body part all people share", "var part = Colonists[0].health.hediffSet.GetNotMissingParts().First(); part.coverage = 9f;"),
        ("shuffling the game's own list", "GenAdj.CardinalDirections.Shuffle();"), ("changing the game's own array", "GenRadial.RadialPattern[0] = IntVec3.Zero;"), ("one part of a value in it", "GenRadial.RadialPattern[0].x++;"), ("a switch of the game", "Thing.allowDestroyNonDestroyable = true;"),
        ("a definition through a method of the game", "ThingDefOf.Steel.SetStatBaseValue(StatDefOf.MarketValue, 100);"), ("a definition's shortcut", "ThingDefOf.Steel = ThingDefOf.WoodLog;"), ("the game's own array by ref", "ref var cell = ref GenAdj.CardinalDirections[0]; cell = IntVec3.Zero;"),
        ("sorting it with Array", "Array.Sort(GenRadial.RadialPatternRadii);"), ("turning it around with Array", "System.Array.Reverse(GenAdj.CardinalDirections);"), ("filling it", "Array.Fill(GenAdj.CardinalDirections, IntVec3.Zero);"),
        ("shuffling it without the dot", "GenList.Shuffle(GenAdj.CardinalDirections);"), ("shuffling it in a variable", "var d = GenAdj.CardinalDirections; d.Shuffle();"), ("over two variables", "var d = GenAdj.CardinalDirections; IList<IntVec3> e = d; GenList.Shuffle(e);"),
        ("changing it in a variable", "var d = GenAdj.CardinalDirections; d[0] = IntVec3.Zero;"),
        ("things of a kind", "Map.listerThings.ThingsOfDef(ThingDefOf.Steel).RemoveAll(t => true);"), ("all things", "Map.listerThings.AllThings.RemoveAll(t => t.def == ThingDefOf.Steel);"), ("things of a group", "Map.listerThings.ThingsInGroup(ThingRequestGroup.FoodSource).Clear();"),
        ("the factions", "Find.FactionManager.AllFactionsListForReading.Clear();"), ("the maps", "Find.Maps.Clear();"), ("the pawns", "Map.mapPawns.FreeColonistsSpawned.Clear();"), ("the pawns, by a cast", "((List<Pawn>)Map.mapPawns.AllPawnsSpawned).Clear();"), ("the pawns, with as", "(Map.mapPawns.AllPawnsSpawned as List<Pawn>).Clear();"),
        ("the groups", "Map.lordManager.lords.Clear();"), ("a group's members", "Map.lordManager.lords[0].ownedPawns.RemoveAt(0);"), ("the buildings", "Map.listerBuildings.allBuildingsColonist.Clear();"), ("a new list of groups", "Map.lordManager.lords = new List<Lord>();"),
        ("things in a cell", "Map.Center.GetThingList(Map).Clear();"), ("things in a cell, without the dot", "GenCollection.RemoveAll(GridsUtility.GetThingList(Map.Center, Map), (t, i) => true);"), ("one thing in a list", "Map.listerThings.AllThings[0] = null;"), ("everything on the map", "Map.spawnedThings.Clear();"),
        ("what holds a thing", "Colonists[0].holdingOwner.Clear();"), ("the list in a bag", "Colonists[0].inventory.innerContainer.InnerListForReading.Clear();"), ("clothes", "Colonists[0].apparel.WornApparel.Clear();"), ("conditions", "Map.gameConditionManager.ActiveConditions.Clear();"),
        ("a game list in a variable", "var list = Map.listerThings.ThingsOfDef(ThingDefOf.Steel); if (list.Count > 0) list.Remove(list[0]);"), ("a game list over two variables", "var lister = Map.listerThings; var all = lister.AllThings; IList<Thing> same = all; same[0] = null;"), ("a game list, carefully", "Map?.listerThings?.AllThings?.Clear();"), ("a game list, surely", "Map.listerThings.AllThings!.Clear();"),
        ("a game list's method handed on", "Colonists.All(Map.mapPawns.FreeColonists.Remove);"), ("sorting a game list", "Map.listerThings.AllThings.SortBy(t => t.HitPoints);"), ("swapping in a game list", "Map.listerThings.AllThings.Replace(null, null);"), ("the lister itself", "Map.listerThings.Remove(Colonists[0]);"), ("the pawns' own register", "Map.mapPawns.DeRegisterPawn(Colonists[0]);"),
        ("copying into a game list", "new List<Thing>().CopyToList(Map.listerThings.AllThings, true);"), ("copying into it in a variable, by name", "var all = Map.listerThings.AllThings; GenCollection.CopyToList(clear: true, target: all, source: new List<Thing>());"),
        ("a game list as working list", "Colonists.InRandomOrder(Map.mapPawns.FreeColonistsSpawned).ToList();"), ("burning a game list", "Map.listerBuildings.allBuildingsColonist[0].TryGetComp<CompRefuelable>().Refuel(Map.listerThings.ThingsOfDef(ThingDefOf.WoodLog));"), ("collecting things in a game list", "Map.listerThings.GetAllThings(Map.listerThings.AllThings);"),
        ("copying into the game's own array", "Array.Copy(new IntVec3[4], GenAdj.CardinalDirections, 4);"), ("the same with CopyTo", "new List<IntVec3>().CopyTo(GenAdj.CardinalDirections);"), ("shuffling it with Random", "new System.Random().Shuffle(GenAdj.CardinalDirections);"),
        ("an event of the game", "Colonists[0].inventory.innerContainer.OnContentsChanged += () => End();"), ("other cultures", "CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;"), ("a culture by name", """var c = new CultureInfo("de");"""), ("Convert to any type", """Convert.ChangeType("1", typeof(int));"""),
        ("throwing the map away", "((IDisposable)(object)Map).Dispose();"), ("goto case", "switch (HoursPassed) { case 0: goto case 1; case 1: goto case 0; }"), ("delegate { }", "Func<int> f = null; f = delegate { return f() + 1; };"),
        ("query syntax", "var n = (from a in Colonists from b in Colonists select a).Count();"),
    }) Refused(what, Start(body));
    foreach (var (what, member) in new[]
    {
        ("native code", """[System.Runtime.InteropServices.DllImport("kernel32")] static extern void Sleep(int x);"""), ("extern", "extern void Nothing();"), ("generic new", "T Make<T>() where T : new() => new T();"),
        ("fields", "int count;"), ("static fields", "static int count;"), ("automatic properties", "int Count { get; set; }"),
        ("nested types", "class Mine : Thing { }"), ("static constructor", "static Event() { }"), ("a definition by ref", "void X(ref int a) { a = 1; } void Y() { X(ref ThingDefOf.Steel.stackLimit); }"),
        ("operators", "public static Event operator +(Event a, Event b) => a + b;"), ("indexers", "int this[int i] => this[i];"),
    }) Refused(what, Start("", member));
    Check(Build("public class Event : StoryEvent { public override void Start() { } }\npublic class Two { }").Image == null && Build("namespace X { public class Event : StoryEvent { public override void Start() { } } }").Image == null, "exactly one class");

    foreach (var (what, body, more) in new[]
    {
        ("while", "while (true) { }", ""), ("for without a block", "for (;;) ;", ""), ("do", "do { } while (true);", ""), ("recursion", "Again();", "void Again() => Again();"),
        ("a function that calls itself", "int F(int n) => F(n + 1); F(1);", ""), ("a lambda that calls itself", "Func<int, int> f = null; f = n => f(n + 1); f(1);", ""), ("a property that reads itself", "int x = Loop;", "int Loop => Loop + 1;"),
        ("foreach", "foreach (var p in Colonists) ;", ""),
    })
    {
        var (image, problems) = Build(Start(body, more));
        Check(image != null && Guards(image) >= 2, $"guarded: {what} {problems}");
    }

    var (nothing, all, wanted) = EventCompiler.Build(Start("int x = Colonists.Cont; Def<ThingDef>(\"Steeel\");", "private int days;"), references, Allowed.Names);
    Check(nothing == null && all.Any(problem => problem.Contains("no fields")) && all.Any(problem => problem.Contains("CS1061")) && wanted.Contains(("Verse.ThingDef", "Steeel")), "different kinds of mistakes are told at once: " + string.Join(" | ", all));

    static int Guards(byte[] image)
    {
        using var file = new PEReader(new MemoryStream(image));
        var reader = file.GetMetadataReader();
        int tick = reader.MemberReferences.Where(handle => reader.GetString(reader.GetMemberReference(handle).Name) == "Tick").Select(handle => System.Reflection.Metadata.Ecma335.MetadataTokens.GetToken(handle)).Single();
        byte[] call = [0x28, .. BitConverter.GetBytes(tick)];
        return reader.MethodDefinitions.Sum(handle => file.GetMethodBody(reader.GetMethodDefinition(handle).RelativeVirtualAddress).GetILBytes().AsSpan().Count(call));
    }
}

static void NothingInTheBase()
{
    string own = Path.Combine("Assemblies", "Unwritten.dll"), compiler = Path.Combine(AddOn, "Compiler");
    if (!File.Exists(Path.Combine(Mod, own))) { Check(false, "the base: build the mod first"); return; }
    var libraries = Directory.GetFiles(Mod, "*.dll", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(Mod, file)).ToList();
    Check(libraries is [var only] && only == own, "the base has one library, its own. A mod/Compiler from before the add-on can be deleted: " + string.Join(", ", libraries));
    string[] versions = [.. new[] { Mod, AddOn }.Select(folder => Regex.Match(File.ReadAllText(Path.Combine(folder, "About", "About.xml")), "<modVersion>(.+?)</modVersion>").Groups[1].Value)];
    Check(versions[0] != "" && versions[0] == versions[1], "both mods have the same version number: " + string.Join(", ", versions));
    byte[] image = File.ReadAllBytes(Path.Combine(Mod, own));
    using var library = new PEReader(new MemoryStream(image));
    var reader = library.GetMetadataReader();
    var uses = reader.TypeReferences.Select(handle => reader.GetString(reader.GetTypeReference(handle).Name)).Concat(reader.MemberReferences.Select(handle => reader.GetMemberReference(handle)).Where(member => member.Parent.Kind == HandleKind.TypeReference)
        .Select(member => reader.GetString(reader.GetTypeReference((TypeReferenceHandle)member.Parent).Name) + "." + reader.GetString(member.Name)));
    var found = uses.Where(name => name.StartsWith("Assembly.Load") || name is "AssemblyLoadContext" or "AssemblyBuilder" or "DynamicMethod" or "CSharpCompilation" or "AppDomain.Load" or "Environment.get_ProcessPath").Distinct()
        .Concat(new[] { "-headless", "custom event", "customEvents", "CodeAnalysis" }.Where(word => new[] { Encoding.UTF8, Encoding.Unicode }.Any(encoding => image.AsSpan().IndexOf(encoding.GetBytes(word)) >= 0))).ToList();
    Check(found.Count == 0, "and it can't load code or start the game, and has no custom events: " + string.Join(", ", found));
    Check(!(Protocol.Rules + Protocol.AnswerRulesFor(true, true) + Protocol.ToKnowRules + Protocol.WithAnswer(Protocol.Schema) + Protocol.ChapterRules + Protocol.ChapterSchema + Protocol.CheckRules + Protocol.CheckSchema + Protocol.LetterCheckRules + Protocol.LetterCheckSchema).Contains("custom", StringComparison.OrdinalIgnoreCase), "the AI hears nothing of them");
    Check(File.Exists(Path.Combine(compiler, "Roslyn-ThirdPartyNotices.rtf")) && File.ReadAllText(Path.Combine(compiler, "Roslyn-LICENSE.txt")).Contains("Permission is hereby granted"), "the compiler comes with its licence texts");
}

static Dictionary<string, (string text, string comment)> Entries(string file)
{
    var xml = new XmlDocument();
    xml.Load(file);
    return xml.DocumentElement.ChildNodes.OfType<XmlElement>().ToDictionary(entry => entry.Name, entry => (entry.InnerText, (entry.PreviousSibling as XmlComment)?.Value.Trim()));
}

static void Translations(Dictionary<string, string> english)
{
    string languages = Path.Combine(Mod, "Languages");
    var used = Directory.GetFiles(Path.Combine(Mod, "..", "src"), "*.cs").SelectMany(file => Regex.Matches(File.ReadAllText(file), @"""(Unwritten\.[\w.]+)[""{]")).Select(match => match.Groups[1].Value).Where(key => key != "Unwritten.ChoiceLetter_Custom").ToHashSet();
    // A key that ends in a dot is completed while the game runs.
    string[] wrong = [.. used.Where(key => key.EndsWith('.') ? !english.Keys.Any(whole => whole.StartsWith(key)) : !english.ContainsKey(key)), .. english.Keys.Where(key => !used.Contains(key) && !used.Any(start => start.EndsWith('.') && key.StartsWith(start)))];
    Check(wrong.Length == 0, "the English texts are those the mod uses: " + string.Join(", ", wrong));

    var defs = new Dictionary<string, string>();
    foreach (string file in Directory.GetFiles(Path.Combine(Mod, "Defs"), "*.xml"))
    {
        var xml = new XmlDocument();
        xml.Load(file);
        foreach (XmlNode text in xml.SelectNodes("/Defs/*/label | /Defs/*/description | /Defs/*/reportString")) defs[$"{text.ParentNode.Name}/{text.ParentNode["defName"].InnerText}.{text.Name}"] = text.InnerText;
        foreach (XmlNode text in xml.SelectNodes("/Defs/*/stages/li/label | /Defs/*/stages/li/description")) defs[$"{text.SelectSingleNode("../../..").Name}/{text.SelectSingleNode("../../../defName").InnerText}.stages.{text.ParentNode["label"].InnerText.Replace(' ', '_')}.{text.Name}"] = text.InnerText;
    }
    foreach (string folder in Directory.GetDirectories(languages).Where(folder => Path.GetFileName(folder) != "English"))
    {
        var problems = Compare(english, Entries(Path.Combine(folder, "Keyed", "Unwritten.xml")));
        problems.AddRange(Compare(defs, Directory.GetDirectories(Path.Combine(folder, "DefInjected")).SelectMany(type => Directory.GetFiles(type).SelectMany(Entries).Select(entry => (key: Path.GetFileName(type) + "/" + entry.Key, entry.Value))).ToDictionary(entry => entry.key, entry => entry.Value)));
        Check(problems.Count == 0, $"{Path.GetFileName(folder)} is complete and up to date: {string.Join("; ", problems)}");
    }

    static List<string> Compare(Dictionary<string, string> english, Dictionary<string, (string text, string comment)> translated)
    {
        string[] Places(string text) => [.. Regex.Matches(text, @"\{.*?\}|\\n|\$").Select(match => match.Value).Order()];
        return [.. english.Keys.Except(translated.Keys).Select(key => key + " is missing"), .. translated.Keys.Except(english.Keys).Select(key => key + " is not used"),
            .. translated.Where(entry => english.TryGetValue(entry.Key, out string from) && (entry.Value.text.Trim() == "" || !Places(from).SequenceEqual(Places(entry.Value.text)))).Select(entry => entry.Key + " has other placeholders or line breaks than the English text"),
            .. translated.Where(entry => english.TryGetValue(entry.Key, out string from) && entry.Value.comment != "EN: " + from.Trim()).Select(entry => entry.Key + " was translated from another English text than the present one")];
    }
}

// Against a stand-in for OpenRouter on this computer.
static async Task SignsIn()
{
    using var any = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
    any.Start();
    string site = $"http://localhost:{((IPEndPoint)any.LocalEndpoint).Port}";
    any.Stop();
    using var stand = new HttpListener();
    stand.Prefixes.Add(site + "/");
    stand.Start();
    using var browser = new HttpClient();
    const string Key = "sk-or-v1-0123456789abcdef";

    (Task<(string key, Phrase problem)> result, Dictionary<string, string> asked) Begin(double seconds = 20, CancellationToken cancel = default)
    {
        string opened = null;
        var result = SignIn.Start(site, url => opened = url, "It <worked>", "Not done", TimeSpan.FromSeconds(seconds), cancel);
        Check(opened?.StartsWith(site + "/auth?") == true, "sign-in: the browser is opened at once");
        return (result, new Uri(opened).Query[1..].Split('&').Select(part => part.Split('=')).ToDictionary(part => part[0], part => Uri.UnescapeDataString(part[1])));
    }
    async Task<string> Visit(string address)
    {
        using var response = await browser.GetAsync(address.Replace("//localhost", "//127.0.0.1")); // Windows takes two seconds to notice that nobody listens at ::1.
        return $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}";
    }
    async Task<(JsonObject sent, string page)> Approve(Dictionary<string, string> asked, int status, string answer)
    {
        var page = Visit($"{asked["callback_url"]}?code=the%2Bcode&state={asked["state"]}");
        var context = await stand.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(10));
        var sent = Object(await new StreamReader(context.Request.InputStream).ReadToEndAsync());
        sent["to"] = $"{context.Request.HttpMethod} {context.Request.Url.AbsolutePath}";
        context.Response.StatusCode = status;
        context.Response.Close(Encoding.UTF8.GetBytes(answer), false);
        return (sent, await page);
    }
    static List<IPEndPoint> Listening(string address) => [.. System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Where(each => each.Port == new Uri(address).Port)];

    var (result, asked) = Begin();
    string callback = asked["callback_url"];
    Check(new Uri(callback) is { Scheme: "http", Host: "localhost" } && asked["code_challenge_method"] == "S256" && asked["limit"] == "5" && asked["state"].Length >= 32 && !asked.ContainsKey("code_verifier"), "sign-in: it asks for an answer to this computer, with a spending limit, and keeps its secret");
    var listening = Listening(callback);
    Check(listening.Count > 0 && listening.All(each => IPAddress.IsLoopback(each.Address)), "sign-in: other computers can't reach it: " + string.Join(", ", listening));
    string[] wrong = [await Visit(callback), await Visit(callback + "?code=evil"), await Visit(callback + "?code=evil&state=" + new string('0', 64)), await Visit($"{callback}?error=access_denied&state={asked["state"]}")];
    Check(wrong.All(page => page.StartsWith("400") && page.Contains("Not done")) && !result.IsCompleted, "sign-in: an answer that doesn't belong to it changes nothing");
    for (int i = 0; i < 40; i++)
    {
        using var broken = new System.Net.Sockets.TcpClient("127.0.0.1", new Uri(callback).Port) { LingerState = new(true, 0) };
    }
    await Task.Delay(200);
    Check(!result.IsCompleted, "sign-in: nor do connections that are broken off");
    var (sent, page) = await Approve(asked, 200, new JsonObject { ["key"] = Key, ["user_id"] = "user_1" }.ToJsonString());
    string challenge = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(Encoding.ASCII.GetBytes((string)sent["code_verifier"]))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    Check((string)sent["to"] == "POST /api/v1/auth/keys" && (string)sent["code"] == "the+code" && challenge == asked["code_challenge"] && (string)sent["code_challenge_method"] == "S256", "sign-in: the code is exchanged with the secret that fits");
    Check(await result == (Key, null) && page.StartsWith("200") && page.Contains("It &lt;worked&gt;") && !page.Contains(Key), "sign-in: the key arrives, and the browser says so without showing it");
    Check(Listening(callback).Count == 0, "sign-in: then nothing listens any more");
    var (idle, meanwhile) = Begin();
    using (var silent = new System.Net.Sockets.TcpClient("127.0.0.1", new Uri(meanwhile["callback_url"]).Port))
    {
        await Approve(meanwhile, 200, new JsonObject { ["key"] = Key }.ToJsonString());
        Check((await idle).key == Key, "sign-in: a connection the browser opens and never uses holds nothing up");
    }

    var (again, other) = Begin();
    Check(other["state"] != asked["state"] && other["code_challenge"] != asked["code_challenge"], "sign-in: every one has its own secrets");
    page = (await Approve(other, 403, """{"error":{"code":403,"message":"Invalid code or code_verifier"}}""")).page;
    Check((await again) is { key: null, problem.English: "OpenRouter said (403): Invalid code or code_verifier" } && page.Contains("Not done"), "sign-in: a refusal is passed on: " + (await again).problem);
    foreach (string bad in (string[])["{}", "<html>", """{"key":""}""", """{"key":"a b"}""", """{"key":5}""", """{"key":"a","key":"b"}"""])
    {
        (again, other) = Begin();
        await Approve(other, 200, bad);
        Check((await again) is { key: null, problem: not null }, "sign-in: no key in " + bad);
    }
    (again, other) = Begin(1);
    Check((await again) is { key: null, problem.English: "OpenRouter did not answer within 1 seconds." } && Listening(other["callback_url"]).Count == 0, "sign-in: it gives up in time");
    using var stop = new CancellationTokenSource();
    (again, other) = Begin(cancel: stop.Token);
    stop.Cancel();
    Check((await again) is { key: null, problem.English: "Cancelled." } && Listening(other["callback_url"]).Count == 0, "sign-in: it can be cancelled: " + (await again).problem);
    again = SignIn.Start(site, _ => throw new InvalidOperationException("no browser"), "", "", TimeSpan.FromSeconds(9), default);
    Check((await again).problem?.English == "The sign-in did not work. no browser", "sign-in: a browser that can't be opened is reported: " + (await again).problem);
}

static void NoPrivatePaths()
{
    string[] secrets = [.. new[] { Root, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) }.SelectMany(path => new[] { path, path.Replace('\\', '/'), path.Replace("\\", "\\\\") }).Distinct()];
    foreach (string file in new[] { Path.Combine(Mod, "Assemblies", "Unwritten.dll"), Path.Combine(AddOn, "Assemblies", "Unwritten.CustomEvents.dll"), Path.Combine(AddOn, "Compiler", "Unwritten.Compiler.dll") })
    {
        if (!File.Exists(file)) { Check(false, "no private paths: build the mod first: " + file); continue; }
        byte[] image = File.ReadAllBytes(file);
        var found = new List<string>();
        void Look(string where, byte[] bytes)
        {
            string text = Encoding.Latin1.GetString(bytes);
            if (secrets.Any(secret => new[] { Encoding.UTF8, Encoding.Unicode }.Any(encoding => text.Contains(Encoding.Latin1.GetString(encoding.GetBytes(secret)), StringComparison.OrdinalIgnoreCase)))) found.Add(where);
        }
        Look("the library", image);
        using var library = new PEReader(new MemoryStream(image));
        var embedded = library.ReadDebugDirectory().Single(entry => entry.Type == DebugDirectoryEntryType.EmbeddedPortablePdb);
        using var raw = new MemoryStream();
        using (var packed = new DeflateStream(new MemoryStream(image, embedded.DataPointer + 8, embedded.DataSize - 8), CompressionMode.Decompress)) packed.CopyTo(raw); // After "MPDB" and the size.
        Look("the debug data", raw.ToArray());
        using var symbols = library.ReadEmbeddedPortablePdbDebugDirectoryData(embedded);
        var reader = symbols.GetMetadataReader();
        // Names of files are stored in parts, so they are not found above.
        var documents = reader.Documents.Select(handle => reader.GetString(reader.GetDocument(handle).Name)).ToList();
        foreach (string name in documents) Look("document " + name, Encoding.UTF8.GetBytes(name));
        int lines = reader.MethodDebugInformation.Sum(handle => reader.GetMethodDebugInformation(handle).GetSequencePoints().Count());
        Check(found.Count == 0 && documents.Count > 0 && lines > 0, $"no private paths in {Path.GetFileName(file)}, but {lines} line numbers in {documents.Count} files like {documents.FirstOrDefault()}: {string.Join(", ", found)}");
    }
}

partial class Program
{
    static readonly string Root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..")), Mod = Path.Combine(Root, "mod"), AddOn = Path.Combine(Root, "custom-events", "mod");
    static int failed;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "ok   " : "FAIL ") + what);
        if (!ok) failed++;
    }

    static JsonObject Object(string json) => JsonNode.Parse(json).AsObject();
}
