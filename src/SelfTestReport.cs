#if DEBUG
using HarmonyLib;
using UnityEngine;

namespace Unwritten;

public partial class SelfTest
{
    private static string opened;
    private static bool Opened(string url) { opened = url; return false; }

    private static IEnumerable ReportWindow()
    {
        ProblemReport.Sent("A plan", Set.Service, @"D:\Acme GmbH\tools\claude.exe", "x", "low", "THE PLAN").Reply = Task.FromResult(new AiReply(null, "No."));
        Log.Warning(@"[Unwritten] A test: Access to the path 'D:\Acme GmbH\plans\x.json' is denied.");
        string report = ProblemReport.Write();
        Check(report.Contains(@"(folder)\claude.exe") && report.Contains(@"(folder)\x.json") && !report.Contains("Acme") && NothingPrivate(report), "no names of folders are in the problem report, but the names of the files are");

        ShowStory();
        var window = ProblemReport.WhereToReport();
        Find.WindowStack.Add(window);
        yield return Shot("problem-report");
        var harmony = new Harmony("Sy101.Unwritten.Report");
        harmony.Patch(AccessTools.Method(typeof(Application), nameof(Application.OpenURL)), new(Opened));
        window.buttonAAction();
        harmony.UnpatchAll(harmony.Id);
        window.Close(false);
        Check(opened == "https://github.com/Sy101/unwritten/issues", "the button in the window opens our issues page: " + opened);

        // Skipped if there is something else than text on it, which could not be put back.
        if (GUIUtility.systemCopyBuffer is { Length: > 0 } before)
        {
            ProblemReport.Copy();
            string copied = GUIUtility.systemCopyBuffer;
            GUIUtility.systemCopyBuffer = before;
            Check(copied.StartsWith("Unwritten problem report") && Find.WindowStack.IsOpen<Dialog_MessageBox>(), "the button in the Story tab copies the report and shows where it goes");
            CloseWindow<Dialog_MessageBox>();
        }
        CloseStory();
    }
}
#endif
