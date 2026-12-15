using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace OrbitDrop.Windows.Shell;

/// <summary>An app that has a file open: its process, the name Windows gives it, and whether it has a window to close.</summary>
public sealed record FileUser(int ProcessId, string Name, bool IsExplorer, bool IsService, bool HasWindow);

/// <summary>
/// 1.0.5 · What's using this file? (owner's pick, 2026-12-13). When Windows says a file is "in use" and won't let you
/// delete, move or rename it, this asks Windows' Restart Manager (the same thing installers use) which apps have it open.
/// A folder is checked file by file (up to <see cref="MaxFiles"/>). Read-only: nothing is closed unless asked.
/// </summary>
public static class FileLocks
{
    public const int MaxFiles = 5000;

    /// <summary>The apps that have any of <paramref name="paths"/> (files, or files inside folders) open right now.</summary>
    public static IReadOnlyList<FileUser> Who(IEnumerable<string> paths)
    {
        var files = new List<string>();
        foreach (var p in paths)
        {
            if (File.Exists(p)) files.Add(p);
            else if (Directory.Exists(p))
                try { files.AddRange(Directory.EnumerateFiles(p, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Take(MaxFiles - files.Count)); }
                catch (Exception) { /* what was listed is checked */ }
            if (files.Count >= MaxFiles) break;
        }
        if (files.Count == 0) return [];

        var key = new StringBuilder(64);
        if (RmStartSession(out uint session, 0, key) != 0) return [];
        try
        {
            var users = new Dictionary<int, FileUser>();
            // In batches: very long lists are refused in one call.
            foreach (var batch in files.Chunk(500))
                if (RmRegisterResources(session, (uint)batch.Length, batch, 0, null, 0, null) != 0) return [];
            uint needed = 0, count = 0, reasons = 0;
            int result = RmGetList(session, out needed, ref count, null, ref reasons);
            if (result == ErrorMoreData && needed > 0)
            {
                var info = new RM_PROCESS_INFO[needed];
                count = needed;
                result = RmGetList(session, out needed, ref count, info, ref reasons);
                if (result == 0)
                    for (int i = 0; i < count; i++)
                    {
                        var p = info[i];
                        int pid = p.Process.dwProcessId;
                        if (pid == Environment.ProcessId || users.ContainsKey(pid)) continue;
                        string name = p.strAppName;
                        bool hasWindow = false, explorer = false;
                        try
                        {
                            using var proc = Process.GetProcessById(pid);
                            explorer = proc.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase);
                            hasWindow = proc.MainWindowHandle != IntPtr.Zero;
                            if (string.IsNullOrWhiteSpace(name)) name = proc.MainModule?.FileVersionInfo.FileDescription is { Length: > 0 } d ? d : proc.ProcessName;
                        }
                        catch (Exception) { /* it closed meanwhile, or it's protected */ }
                        if (string.IsNullOrWhiteSpace(name)) name = $"Process {pid}";
                        users[pid] = new FileUser(pid, name, explorer, p.ApplicationType == RmService, hasWindow);
                    }
            }
            return users.Values.OrderBy(u => u.IsExplorer).ThenBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        finally { RmEndSession(session); }
    }

    /// <summary>Asks the app to close the way its own close button does (it can still ask to save). False if it has no window.</summary>
    public static bool AskToClose(FileUser user)
    {
        try
        {
            using var proc = Process.GetProcessById(user.ProcessId);
            return proc.MainWindowHandle != IntPtr.Zero && proc.CloseMainWindow();
        }
        catch (Exception) { return false; }
    }

    /// <summary>Ends the app straight away (unsaved work in it is lost). Never File Explorer or a service.</summary>
    public static bool ForceClose(FileUser user)
    {
        if (user.IsExplorer || user.IsService) return false;
        try
        {
            using var proc = Process.GetProcessById(user.ProcessId);
            proc.Kill();
            return proc.WaitForExit(5000);
        }
        catch (Exception) { return false; }
    }

    /// <summary>Brings the app's window to the front (to answer a "save changes?" question).</summary>
    public static void Show(FileUser user)
    {
        try
        {
            using var proc = Process.GetProcessById(user.ProcessId);
            if (proc.MainWindowHandle == IntPtr.Zero) return;
            ShowWindow(proc.MainWindowHandle, 9); // SW_RESTORE
            SetForegroundWindow(proc.MainWindowHandle);
        }
        catch (Exception) { }
    }

    // ------------------------------------------------------------------ Restart Manager

    private const int ErrorMoreData = 234;
    private const int RmService = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct RM_UNIQUE_PROCESS
    {
        public int dwProcessId;
        public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RM_PROCESS_INFO
    {
        public RM_UNIQUE_PROCESS Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strAppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string strServiceShortName;
        public int ApplicationType;
        public uint AppStatus;
        public uint TSSessionId;
        [MarshalAs(UnmanagedType.Bool)] public bool bRestartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, StringBuilder strSessionKey);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint pSessionHandle);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(uint pSessionHandle, uint nFiles, string[] rgsFilenames, uint nApplications,
        RM_UNIQUE_PROCESS[]? rgApplications, uint nServices, string[]? rgsServiceNames);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmGetList(uint dwSessionHandle, out uint pnProcInfoNeeded, ref uint pnProcInfo,
        [In, Out] RM_PROCESS_INFO[]? rgAffectedApps, ref uint lpdwRebootReasons);

    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
}
