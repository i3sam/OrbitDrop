using System.Diagnostics;

namespace OrbitDrop.Windows.Shell;

/// <summary>The programs with a window open right now (for Settings › Sleep's app list).</summary>
public static class RunningWindows
{
    /// <summary>Programs running right now that have a window, by program name and title.</summary>
    public static IReadOnlyList<(string Program, string Title)> Apps()
    {
        var found = new List<(string, string)>();
        int session = Process.GetCurrentProcess().SessionId;
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.SessionId == session && p.MainWindowHandle != IntPtr.Zero && !string.IsNullOrWhiteSpace(p.MainWindowTitle))
                    found.Add((p.ProcessName, p.MainWindowTitle));
            }
            catch (InvalidOperationException) { }
            finally { p.Dispose(); }
        }
        return found.DistinctBy(f => f.Item1, StringComparer.OrdinalIgnoreCase).OrderBy(f => f.Item1, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
