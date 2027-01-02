using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using UnityEngine;
using static Unwritten.Phrase;

namespace Unwritten;

internal sealed record Access(Service Service, string Program, string Address, string Key, (string model, string effort, TimeSpan timeout) How)
{
    public override string ToString() => Service.Id; // The usual one has the key in it, which must not get into a log.
}

public sealed class Exchange(string about, string program, string request)
{
    public readonly string About = about, Program = program, Request = request;
    public Task<AiReply> Reply;
    public Phrase Problem
    {
        get;
        set
        {
            field = value;
            if (value != null) ProblemReport.failed = this;
        }
    }
    public volatile string Heard;
    private static int underway;
    public static bool AnyUnderway => Volatile.Read(ref underway) > 0;

    // The request runs on another thread, so it must not read the settings, which the player may be changing.
    internal static Exchange Start(string what, Access access, string rules, string schema, string[] parts, CancellationToken cancel)
    {
        var (service, program, address, key, (model, effort, timeout)) = access;
        string text = string.Concat(parts);
        var asked = ProblemReport.Sent(what, service, program, model, effort, text);
        Interlocked.Increment(ref underway);
        asked.Reply = Task.Run(async () =>
        {
            try
            {
                return await (service.Program != null
                    ? Programs.Ask(service, program, model, effort, rules, schema, parts, timeout, cancel, asked.Hear)
                    : WebAi.Ask(service, address, key, model, effort, rules, schema, parts, timeout, cancel, asked.Hear));
            }
            finally { Interlocked.Decrement(ref underway); }
        });
        return asked;
    }

    public void Hear(string text) => Heard = text;
}

public static class ProblemReport
{
    private const int Max = 60_000; // GitHub takes 65,536 characters in one issue.

    private static readonly JsonSerializerOptions Indented = new(Json.Readable) { WriteIndented = true };
    private static Exchange last;
    internal static Exchange failed;

    public static Exchange Sent(string what, Service service, string program, string model, string effort, string request) =>
        last = new Exchange($"{what}, at {DateTime.Now:HH:mm}, with {service.Label}, model {model}, reasoning level {effort}", program, request);

    internal static void Copy()
    {
        GUIUtility.systemCopyBuffer = Write();
        Find.WindowStack.Add(WhereToReport());
    }

    internal static Dialog_MessageBox WhereToReport() => new(Say("Unwritten.WhereToReport"), Say("Unwritten.ReportOnGitHub"), () => Application.OpenURL("https://github.com/Sy101/unwritten/issues"),
        Say("Close"), null, Say("Unwritten.ReportCopied"), cancelAction: () => { }); // Without a cancel action, Escape would not close it.

    public static string Write()
    {
        var exchanges = new[] { last, failed }.Where(each => each != null).Distinct().ToList();
        var text = new StringBuilder("Unwritten problem report\n``````\n"); // As code, or GitHub would turn every #12 into a link.
        Part("STATE", State, 4000);
        Part("AI DECISIONS, newest first", () => string.Join("\n", GameMaster.Current.Decisions.Reverse().Take(10).Select(line => $"- {(Now - line.tick) / GenDate.TicksPerHour} hours ago: {line.text}")), 5000);
        Part("LOG OF THE MOD, newest last", () => string.Join("\n", Log.Messages.Where(line => line.text.Contains("Unwritten")).TakeLast(20).Select(line => $"- {line.type}: {Middle(WithoutPrivate(line.text), 1000)}")), 8000);
        foreach (var each in exchanges) Part("ANSWER TO: " + each.About, () => Answer(each), 12_000 / exchanges.Count);
        // The shorter one first, so the other gets the room it leaves. 300 are for the title and the line about what is left out.
        int left = exchanges.Count;
        foreach (var each in exchanges.OrderBy(each => each.Request.Length)) Part("REQUEST: " + each.About, () => each.Request, (Max - text.Length) / left-- - 300);
        return text.Append("``````\n").ToString();

        void Part(string title, Func<string> write, int max)
        {
            string part;
            try { part = write(); }
            catch (Exception e) { part = "This part could not be written: " + e; }
            // Cut only afterwards, or half a key could be left.
            text.Append($"##### {WithoutPrivate(title)}\n{Middle(WithoutPrivate(string.IsNullOrWhiteSpace(part) ? "Nothing." : part.Trim()), max)}\n\n");
        }
    }

    private static string State()
    {
        var (master, settings) = (GameMaster.Current, Settings.Current);
        return $"""
            Unwritten {typeof(ProblemReport).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion}, RimWorld {VersionControl.CurrentVersionStringWithRev}, {RuntimeInformation.OSDescription}
            Storyteller {Find.Storyteller.def.LabelCap}, backup {master.Backup.LabelCap}, difficulty {Find.Storyteller.difficultyDef.LabelCap}, {Briefing.Day(Now)}
            AI {(settings.aiOn ? "on" : "off")}, {(master.AiInCharge ? "in charge" : "not in charge")}. {settings.Service.Label}, model {settings.Model}. {settings.Usage}
            Other AIs to try: {settings.BackupAis.Select(each => $"{each.Service.Label}, model {each.Model}").Listed("none")}
            Problem: {settings.Missing ?? master.Problem ?? "none"}
            """;
    }

    private static string Answer(Exchange each)
    {
        string program = each.Program == null ? "" : $"Program: {each.Program}\n";
        if (!each.Reply.IsCompleted) return program + "Still waiting for it.";
        var reply = each.Reply.Result;
        return program + $"Problem: {each.Problem ?? reply.Error ?? "none"}\n" + (reply.Answer?.ToJsonString(Indented) ?? "Word for word: " + (each.Heard ?? "nothing came back."));
    }

    internal static string Middle(string text, int max) =>
        text.Length <= max ? text : $"{text[..(max / 2)]}\n[... {text.Length - max / 2 * 2:N0} characters left out ...]\n{text[^(max / 2)..]}";

    private static string WithoutPrivate(string text)
    {
        var environment = Environment.GetEnvironmentVariables();
        var keys = environment.Keys.Cast<string>().Where(name => Regex.IsMatch(name, "(KEY|TOKEN|SECRET|PASSWORD)(_|$)", RegexOptions.IgnoreCase)).Select(name => (string)environment[name]);
        // The folder can have another name than the user.
        return Text.WithoutPrivate(text, [.. Settings.Current.keys.Values, .. keys], [Environment.UserName, System.IO.Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))]);
    }
}
