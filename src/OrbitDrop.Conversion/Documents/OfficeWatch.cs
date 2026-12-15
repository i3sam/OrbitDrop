using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace OrbitDrop.Conversion.Documents;

/// <summary>Word (or Excel, PowerPoint) stopped to ask something on screen and nobody answered.</summary>
public sealed class OfficeAskingException(string app)
    : Exception($"{app} stopped to ask something before it would convert (usually \"Start {app} in safe mode?\" after it crashed). "
        + $"Open {app} once, answer it, close {app}, then try again.")
{
    public string App { get; } = app;
}

/// <summary>
/// Runs an Office job on its STA thread and watches the copy of Word, Excel or PowerPoint it starts. Office driven
/// invisibly can still stop on a question (after a crash it asks "start in safe mode?"), and then the job would wait
/// forever. When the app OrbitDrop started shows a dialog for longer than <see cref="AnswerTime"/> (it's on screen, so
/// people can answer it), or the job runs past <see cref="Limit"/>, that copy is closed and the job fails with a clear
/// message. An Office window the user opened (one with a document showing) is never touched.
/// </summary>
public static class OfficeWatch
{
    public static TimeSpan AnswerTime = TimeSpan.FromSeconds(20);
    public static TimeSpan Limit = TimeSpan.FromMinutes(10);

    public static Task RunAsync(string progId, Action work, string name, CancellationToken ct)
    {
        string app = progId.Split('.')[0];
        return RunAsync(app, app switch { "Word" => "WINWORD", "Excel" => "EXCEL", _ => "POWERPNT" }, work, name, ct);
    }

    /// <summary>Runs <paramref name="work"/>, watching the copies of <paramref name="exe"/> it starts (tests use other apps).</summary>
    public static async Task RunAsync(string app, string exe, Action work, string name, CancellationToken ct)
    {
        var before = Pids(exe);
        var job = StaWorker.RunAsync(work, name);
        var clock = Stopwatch.StartNew();
        TimeSpan? askingSince = null;
        while (!job.IsCompleted)
        {
            await Task.WhenAny(job, Task.Delay(400, CancellationToken.None));
            if (job.IsCompleted) break;
            var mine = Pids(exe).Except(before).Where(pid => !ShowsDocument(pid)).ToList();
            if (mine.Any(ShowsDialog)) askingSince ??= clock.Elapsed;
            else askingSince = null;

            Exception? stop = null;
            if (ct.IsCancellationRequested) stop = new OperationCanceledException(ct);
            else if (askingSince is { } since && clock.Elapsed - since > AnswerTime) stop = new OfficeAskingException(app);
            else if (clock.Elapsed > Limit) stop = new TimeoutException();
            if (stop is null) continue;

            foreach (int pid in mine)
            {
                try { using var p = Process.GetProcessById(pid); p.Kill(); } catch { /* already gone */ }
            }
            try { await job.WaitAsync(TimeSpan.FromSeconds(15)); } catch { /* it fails now that its app is gone */ }
            throw stop;
        }
        await job;
    }

    private static HashSet<int> Pids(string exe)
    {
        var set = new HashSet<int>();
        foreach (var p in Process.GetProcessesByName(exe)) { set.Add(p.Id); p.Dispose(); }
        return set;
    }

    // ------------------------------------------------------------------ windows of a process

    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

    private static List<string> VisibleWindowClasses(int pid)
    {
        var classes = new List<string>();
        EnumWindows((hwnd, _) =>
        {
            if (GetWindowThreadProcessId(hwnd, out uint owner) != 0 && owner == pid && IsWindowVisible(hwnd))
            {
                var name = new StringBuilder(128);
                GetClassName(hwnd, name, name.Capacity);
                classes.Add(name.ToString());
            }
            return true;
        }, IntPtr.Zero);
        return classes;
    }

    /// <summary>A question on screen: Office's own dialogs (NUIDialog) or a standard Windows one (#32770).</summary>
    private static bool ShowsDialog(int pid) => VisibleWindowClasses(pid).Any(c => c is "NUIDialog" or "#32770");

    /// <summary>A document window people are using (Word's OpusApp, Excel's XLMAIN, PowerPoint's PPTFrameClass).</summary>
    private static bool ShowsDocument(int pid) => VisibleWindowClasses(pid).Any(c => c is "OpusApp" or "XLMAIN" or "PPTFrameClass");
}
