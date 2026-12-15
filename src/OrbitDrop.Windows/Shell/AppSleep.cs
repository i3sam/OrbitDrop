using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace OrbitDrop.Windows.Shell;

/// <summary>One app OrbitDrop sleeps in: its program name ("photoshop"), when, and the name to show.</summary>
public sealed record SleepRule(string Process, bool WhileOpen, string Name);

/// <summary>
/// "Sleep in these apps" (GitHub issue #11): whether OrbitDrop should be asleep right now because one of the person's
/// chosen apps is in front (or open). Windows tells us each time another window comes to the front, and a 2-second timer
/// covers apps that are merely open. The low-level hooks read <see cref="Asleep"/> (a plain flag, so typing never lags);
/// <see cref="GlobalHotkey"/> listens to <see cref="Changed"/> and hands its key back to the app while asleep.
/// Must be started on the app's UI thread: the events arrive there.
/// </summary>
public static class AppSleep
{
    private static volatile bool _asleep;
    private static Func<IReadOnlyList<SleepRule>> _rules = () => [];
    private static IntPtr _hook;
    private static WinEventProc? _proc;
    private static DispatcherTimer? _timer;
    private static readonly Dictionary<uint, string> NamesByPid = [];

    /// <summary>OrbitDrop is asleep: one of the chosen apps is in front (or open).</summary>
    public static bool Asleep => _asleep;

    /// <summary>The app it's asleep for ("Photoshop"), or null.</summary>
    public static string? Because { get; private set; }

    /// <summary>Asleep turned on or off, or asleep for another app. Raised on the UI thread.</summary>
    public static event Action? Changed;

    public static void Start(Func<IReadOnlyList<SleepRule>> rules)
    {
        _rules = rules;
        if (_hook == IntPtr.Zero)
        {
            _proc = (_, _, _, _, _, _, _) => Evaluate();
            _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT);
        }
        _timer ??= new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => Evaluate(), Dispatcher.CurrentDispatcher);
        _timer.Start();
        Evaluate();
    }

    public static void Stop()
    {
        _timer?.Stop();
        if (_hook != IntPtr.Zero) { UnhookWinEvent(_hook); _hook = IntPtr.Zero; }
        Set(null);
    }

    /// <summary>Looks again now (after the list changed, or when Windows says another window is in front).</summary>
    public static void Evaluate()
    {
        try
        {
            var rules = _rules();
            HashSet<string>? running = null; // listed once per look, only when a "while it's open" app needs it
            Set(rules.Count == 0 ? null : Decide(rules, ForegroundProcess(), p => (running ??= RunningNames()).Contains(p)));
        }
        catch { /* never get in the way: stay as we were */ }
    }

    /// <summary>
    /// Which rule puts OrbitDrop to sleep: one whose app is <paramref name="front"/> (any rule), else one marked
    /// "while it's open" whose app is running. Null: stay awake. (Pure, so it's tested without real apps.)
    /// </summary>
    public static string? Decide(IReadOnlyList<SleepRule> rules, string? front, Func<string, bool> isRunning)
    {
        if (front is { Length: > 0 })
            foreach (var r in rules)
                if (string.Equals(r.Process, front, StringComparison.OrdinalIgnoreCase)) return r.Name;
        foreach (var r in rules)
            if (r.WhileOpen && isRunning(r.Process)) return r.Name;
        return null;
    }

    private static void Set(string? because)
    {
        bool asleep = because is not null;
        if (asleep == _asleep && because == Because) return;
        Because = because;
        _asleep = asleep;
        Changed?.Invoke(); // also when it's asleep for another app now, so the tray says which
    }

    /// <summary>The programs running now ("photoshop", "steam"…).</summary>
    private static HashSet<string> RunningNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses()) using (p) names.Add(p.ProcessName);
        return names;
    }

    /// <summary>The program in front ("photoshop"), or null. Names are cached per process id (cleared as it grows).</summary>
    public static string? ForegroundProcess()
    {
        IntPtr front = GetForegroundWindow();
        if (front == IntPtr.Zero || GetWindowThreadProcessId(front, out uint pid) == 0 || pid == 0) return null;
        lock (NamesByPid)
        {
            if (NamesByPid.TryGetValue(pid, out var known)) return known;
            if (NamesByPid.Count > 200) NamesByPid.Clear();
            string? name = ProcessNameOf(pid);
            if (name is not null) NamesByPid[pid] = name;
            return name;
        }
    }

    /// <summary>The program file of a running process, read the way that also works for apps run as administrator.</summary>
    public static string? ProgramPathOf(uint pid)
    {
        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
        }
        finally { CloseHandle(h); }
    }

    private static string? ProcessNameOf(uint pid)
    {
        string? path = ProgramPathOf(pid);
        if (path is null) return null;
        string name = Path.GetFileName(path);
        return (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name).ToLowerInvariant();
    }

    /// <summary>
    /// The apps with a window open right now, for "Add an app": program name, a friendly name (the program's own
    /// description, else its window title) and where it is. OrbitDrop and Windows' own shell are left out.
    /// </summary>
    public static IReadOnlyList<(string Process, string Name, string Path)> OpenApps()
    {
        var list = new List<(string, string, string)>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.MainWindowHandle == IntPtr.Zero || string.IsNullOrWhiteSpace(p.MainWindowTitle)) continue;
                    if (p.Id == Environment.ProcessId) continue;
                    string? path = ProgramPathOf((uint)p.Id);
                    string process = p.ProcessName.ToLowerInvariant();
                    if (process is "explorer" or "applicationframehost" or "textinputhost" or "shellexperiencehost" or "searchhost" or "startmenuexperiencehost") continue;
                    string name = "";
                    try { if (path is not null) name = FileVersionInfo.GetVersionInfo(path).FileDescription ?? ""; } catch { }
                    if (string.IsNullOrWhiteSpace(name)) name = p.MainWindowTitle;
                    list.Add((process, name.Trim(), path ?? ""));
                }
                catch { /* gone, or not ours to look at */ }
            }
        }
        return list.DistinctBy(a => a.Item1).OrderBy(a => a.Item2, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003, WINEVENT_OUTOFCONTEXT = 0x0000, PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}
