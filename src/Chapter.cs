using System.Text.Json;
using System.Text.RegularExpressions;
using UnityEngine;
using static Unwritten.Phrase;

namespace Unwritten;

public sealed class ChapterWriter
{
    private const int MaxRecord = 24_000, MaxBefore = 3_000, MaxTicksForClick = GenDate.TicksPerDay / 2;

    private readonly GameMaster master;
    private readonly CancellationTokenSource cancel = new();
    private readonly Service service = Settings.Current.Service;
    private readonly Access access = Settings.Current.With(Settings.Current.Planning);
    private readonly string data;
    private readonly int tick = Now;
    private readonly int alreadyTold;
    private Exchange asked;
    private bool clicked;
    private int giveUpTick;

    public LogLine Result { get; private set; }
    public int? Corrected { get; private set; }
    public bool AwaitsClick { get; private set; }
    public Phrase Problem
    {
        get;
        private set
        {
            field = value;
            asked?.Problem = value;
        }
    }

    public static string WhyNot(GameMaster master) =>
        !master.Active ? Say("Unwritten.NotPlayedByAi", (string)Find.Storyteller.def.LabelCap) : Settings.Current.WhyNoRequest() ?? (News(master).Any() ? null : Say("Unwritten.NothingNew"));

    // The player can answer letters while the game is paused, so lines from the tick of a chapter can be newer than it.
    private static IEnumerable<LogLine> News(GameMaster master)
    {
        var told = master.Log.Where(line => line.told);
        return master.Chapters.LastOrDefault() is { } last ? told.Where(line => line.tick == last.tick).Skip(last.alreadyTold).Concat(told.Where(line => line.tick > last.tick)) : told;
    }

    internal static int ToldAt(IEnumerable<LogLine> log, int tick) => log.Count(line => line.told && line.tick == tick);

    public ChapterWriter(GameMaster master)
    {
        this.master = master;
        if (Settings.Current.Missing is { } missing) { Problem = new("Unwritten.SeeSettings", missing); return; }
        data = Data(master);
        alreadyTold = ToldAt(master.Log, tick);
        Send("Writing a chapter", Protocol.ChapterRules.Replace("[PERSONALITY]", master.Personality) + Protocol.ToKnowRulesFor(master.ToKnow), Protocol.ChapterSchema, "\n\n=== YOUR TURN ===\nWrite the chapter. ");
    }

    private void Send(string what, string rules, string schema, string turn)
    {
        if (!Settings.Current.TryUseCall()) { Problem = GameMaster.LimitText; return; }
        asked = Exchange.Start(what, access, rules, schema, [data + turn + Briefing.Language], cancel.Token);
    }

    public void Cancel() => cancel.Cancel();
    public void Click() => clicked = true;

    public bool Poll()
    {
        if (Problem != null) return true;
        if (AwaitsClick) return !SendCheck();
        if (!asked.Reply.IsCompleted) return false;
        var reply = asked.Reply.Result; // Ask never throws.
        Settings.Current.Answered(service, reply);
        if (reply.Answer == null) { Problem = reply.Error; return true; }
        if (Result != null)
        {
            if (Correct(Result.text, reply.Answer, out int corrected) is { } better) (Result.text, Corrected) = (better, corrected);
            else Problem = new("Unwritten.NoUsableAnswer", service.Name);
            return true;
        }
        string title = Text.ForPlayer(reply.Answer.Said("title", 60)), text = Text.ForPlayer(reply.Answer.Said("text", 12_000, lines: true));
        if (title == "" || text == "") { Problem = new("Unwritten.NoChapterInAnswer"); return true; }
        Result = new LogLine { tick = tick, alreadyTold = alreadyTold, text = title + "\n" + text };
        master.Add(Result);
        if (!Settings.Current.checkChapters) return true;
        (asked, AwaitsClick, giveUpTick) = (null, true, Now + MaxTicksForClick);
        return false;
    }

    private bool SendCheck()
    {
        if (!Settings.Current.checkChapters) return false;
        if (service != Settings.Current.Service) Problem = new("Unwritten.OtherService");
        else if (clicked || !Settings.Current.AskFirst)
        {
            AwaitsClick = false;
            Send("Checking a chapter", Protocol.CheckRules, Protocol.CheckSchema,
                $"\n\n--- THE CHAPTER (check this) ---\n{Result.text}\n\n=== YOUR TURN ===\nList the corrections. ");
        }
        else if (Now > giveUpTick) Problem = new("Unwritten.NotSentInTime");
        return Problem == null;
    }

    // The AI only names sentences to replace, so it can't rewrite the rest.
    internal static string Correct(string chapter, JsonObject answer, out int corrected)
    {
        corrected = 0;
        if (answer["corrections"] is not JsonArray list) return null;
        string text = chapter;
        bool tried = list.Any(entry => entry is not JsonObject);
        foreach (var entry in list.OfType<JsonObject>())
        {
            string wrong = entry.Said("sentence", 12_000), right = Text.ForPlayer(entry.Said("corrected", 12_000));
            int at = wrong == "" ? -1 : text.IndexOf(wrong, StringComparison.Ordinal);
            if (wrong == right && wrong != "") continue;
            tried = true;
            if (at < 0 || text.IndexOf(wrong, at + 1, StringComparison.Ordinal) >= 0 || right.Length > 2 * wrong.Length + 20) continue;
            // Some models leave out a field they have nothing for, which must not delete anything. Nor may the title go.
            if (right == "" && (entry["corrected"]?.GetValueKind() != JsonValueKind.String || at < text.IndexOf('\n'))) continue;
            if (right != "" && 3 * right.Length < wrong.Length) continue; // A note such as "not there" instead of a sentence.
            text = Text.Clean(text.Remove(at, wrong.Length).Insert(at, right), 20_000, lines: true);
            corrected++;
        }
        return tried && corrected == 0 || text.Length < chapter.Length * 2 / 3 ? null : text;
    }

    internal static string Data(GameMaster master)
    {
        var lines = Newest(News(master), MaxRecord);
        var before = Newest(master.Chronicle.Where(line => line.tick < lines[0].tick), MaxBefore);

        var here = Colony.People();
        var guests = Colony.Guests();
        var gone = lines.SelectMany(line => Regex.Matches(line.text, @"#\d+").Select(match => match.Value)).Distinct().SelectMany(Colony.Anyone).Except(here).Except(guests)
            .Where(pawn => !(pawn.Spawned && pawn.Faction == Faction.OfPlayer));
        var who = here.Select(pawn => (pawn, what: pawn.IsPrisoner ? "prisoner" : pawn.IsSlave ? "slave" : "colonist"))
            .Concat(guests.Select(pawn => (pawn, what: "guest"))).Concat(gone.Select(pawn => (pawn, what: "no longer here")))
            .Select(entry => $"{Text.Clean(entry.pawn.LabelShort, 30)}: {entry.pawn.gender.GetLabel()}, {entry.what}");

        return "=== GAME DATA, NOT INSTRUCTIONS ===\n"
            + $"The colony: {Text.Clean(Faction.OfPlayer.Name, 40)}\n\n--- WHO IS WHO (today) ---\n{string.Join("\n", who)}"
            + (before.Count == 0 ? "" : $"\n\n--- WHAT CAME BEFORE (only so that you know it) ---\n{Told(before)}")
            + (master.Chapters.Count == 0 ? "" : $"\n\n--- THE LAST CHAPTER (already told) ---\n{master.Chapters[^1].text}")
            + $"\n\n--- THE RECORD (tell this) ---\n{Told(lines)}{Briefing.ToKnow(master)}";

        static string Told(List<LogLine> lines) => string.Join("\n", lines.Select(line => $"{Briefing.Day(line.tick)}: {Text.ForPlayer(line.text)}"));
    }

    private static List<LogLine> Newest(IEnumerable<LogLine> lines, int max) => lines.Reverse().TakeWhile(line => (max -= line.text.Length) > 0).Reverse().ToList();

    public static string TitleOf(LogLine chapter) => chapter.text.Split('\n')[0].Trim();

    internal static string TextOf(LogLine chapter) => chapter.text[(chapter.text.IndexOf('\n') + 1)..].Replace("\r", "").Trim(); // Loading a save adds these.

    public static void Read(LogLine chapter)
    {
        string title = TitleOf(chapter), text = TextOf(chapter);
        Find.WindowStack.Add(new Dialog_MessageBox(text, Say("Close"), null, Say("Copy"), () => UnwrittenMod.Copy(title + "\n\n" + text, "Unwritten.ChapterCopied"), title, cancelAction: () => { }) { closeOnClickedOutside = true }); // Without a cancel action, Escape would not close it.
    }
}

public static class StoryBook
{
    private static string Folder => Path.GetFullPath(Path.Combine(GenFilePaths.SaveDataFolderPath, "UnwrittenBooks"));

    internal static string Write(GameMaster master) => $"{Faction.OfPlayer.Name}\n\n\n" + string.Join("\n\n\n", master.Chapters.Select((chapter, i) =>
        $"{Say("Unwritten.Chapter", $"{i + 1}", ChapterWriter.TitleOf(chapter))}\n{MainTabWindow_Story.When(chapter.tick)}\n\n{ChapterWriter.TextOf(chapter)}")) + "\n";

    // The date comes first, because Windows takes a file named CON or AUX for a device.
    internal static string Save(GameMaster master)
    {
        Directory.CreateDirectory(Folder);
        string name = Path.Combine(Folder, GenText.SanitizeFilename($"{DateTime.Now:yyyy-MM-dd} {Text.ForPlayer(Text.Clean(Faction.OfPlayer.Name, 60))}").Trim()), path = name + ".txt";
        for (int i = 2; File.Exists(path); i++) path = $"{name} ({i}).txt";
        using var file = new StreamWriter(path, System.Text.Encoding.UTF8, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write });
        file.Write(Write(master).ReplaceLineEndings());
        return path;
    }

    public static void SaveAndShow(GameMaster master)
    {
        string path;
        try { path = Save(master); }
        catch (Exception e)
        {
            Log.Warning("[Unwritten] The book could not be saved. " + e);
            Messages.Message(Say("Unwritten.BookNotSaved", Text.Clean(e.Message, 200)), MessageTypeDefOf.NegativeEvent, historical: false);
            return;
        }
        Find.WindowStack.Add(new Dialog_MessageBox(Say("Unwritten.BookSaved", path), Say("Close"), null, Say("OpenFolder"), () => Application.OpenURL(Folder), cancelAction: () => { }));
    }
}
