using System.Runtime.InteropServices;
using Microsoft.Win32;
using OrbitDrop.Windows.Interop;

namespace OrbitDrop.Windows.Shell;

/// <summary>
/// "OrbitDrop" in File Explorer's right-click menu. The entry itself is OrbitDropShell.dll (src/OrbitDrop.ShellMenu):
/// choosing it sends the selected paths to OrbitDrop's message window (see <see cref="TryReadFiles"/>).
/// The Microsoft Store package registers the DLL in its manifest (Windows 11's main menu); the GitHub version
/// registers it here, for the current user only (the classic menu, under "Show more options" on Windows 11).
/// </summary>
public static class ContextMenu
{
    public const string Clsid = "{EF221BF9-D0CA-4698-95F2-5452942E7A5E}";
    /// <summary>The Store package's name for the DLL (its manifest names it). The GitHub version uses <see cref="VersionedDll"/>.</summary>
    public const string DllName = "OrbitDropShell.dll";

    /// <summary>
    /// "OrbitDropShell-0.4.4.dll": the GitHub version gives the DLL a new name every release. File Explorer keeps the
    /// DLL it loaded open, and a per-user installer can't replace an open file, so a fixed name would block updates.
    /// </summary>
    public static string VersionedDll(string version) => $"OrbitDropShell-{version}.dll";
    /// <summary>COPYDATASTRUCT.dwData of an "open these files" message from the DLL.</summary>
    public const int OpenFilesMessage = 0x0D0F;
    private const int WM_COPYDATA = 0x004A, MaxItems = 500;

    private const string VerbKey = @"Software\Classes\AllFilesystemObjects\shell\OrbitDrop";
    private const string ClsidKey = @"Software\Classes\CLSID\" + Clsid;
    private const string SettingsKey = @"Software\OrbitDrop";

    /// <summary>
    /// Applies the setting. Always records it where the DLL looks (so the Store version's entry hides itself when off);
    /// on the GitHub version, also adds or removes the registration. Returns false if registering failed.
    /// </summary>
    public static bool Apply(bool enabled, bool packaged, string appDirectory, string version, string? lockTitle = null, string? editTitle = null)
    {
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(SettingsKey))
            {
                key.SetValue("ContextMenu", enabled ? 1 : 0, RegistryValueKind.DWord);
                // "Lock with OrbitDrop" / "Edit with OrbitDrop" in the app's language (the DLL falls back to English without them).
                foreach (var (value, title) in new[] { ("LockMenuTitle", lockTitle), ("EditMenuTitle", editTitle) })
                    if (title is null) key.DeleteValue(value, throwOnMissingValue: false);
                    else key.SetValue(value, title, RegistryValueKind.String);
            }
            if (packaged) return true;
            string dll = Path.Combine(appDirectory, VersionedDll(version));
            if (!File.Exists(dll)) dll = Path.Combine(appDirectory, DllName); // a build made without a version
            if (enabled && File.Exists(dll)) Register(dll);
            else Unregister();
            RemoveOldDlls(appDirectory, keep: dll);
            return true;
        }
        catch (Exception ex)
        {
            Diagnostics.Write($"Right-click menu: {ex.Message}");
            return false;
        }
    }

    private static void Register(string dll)
    {
        using (var clsid = Registry.CurrentUser.CreateSubKey(ClsidKey))
        {
            clsid.SetValue("", "OrbitDrop right-click menu");
            using var server = clsid.CreateSubKey("InprocServer32");
            server.SetValue("", dll);
            server.SetValue("ThreadingModel", "Apartment");
        }
        using (var verb = Registry.CurrentUser.CreateSubKey(VerbKey))
        {
            verb.SetValue("ExplorerCommandHandler", Clsid);
            verb.SetValue("Icon", Path.Combine(Path.GetDirectoryName(dll)!, "OrbitDrop.exe") + ",0");
        }
        Notify();
    }

    /// <summary>Deletes the right-click DLLs of earlier versions; one File Explorer still has open goes next time.</summary>
    private static void RemoveOldDlls(string appDirectory, string keep)
    {
        foreach (var old in Directory.EnumerateFiles(appDirectory, "OrbitDropShell*.dll"))
        {
            if (string.Equals(old, keep, StringComparison.OrdinalIgnoreCase)) continue;
            try { File.Delete(old); } catch (IOException) { /* still loaded by File Explorer */ } catch (UnauthorizedAccessException) { }
        }
    }

    public static void Unregister()
    {
        bool had = Registry.CurrentUser.OpenSubKey(VerbKey) is { } k && Close(k);
        Registry.CurrentUser.DeleteSubKeyTree(VerbKey, throwOnMissingSubKey: false);
        Registry.CurrentUser.DeleteSubKeyTree(ClsidKey, throwOnMissingSubKey: false);
        if (had) Notify();
    }

    private static bool Close(RegistryKey key) { key.Dispose(); return true; }

    /// <summary>Tells Explorer the menus changed, so the entry appears or goes without a restart.</summary>
    private static void Notify() => SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);

    /// <summary>
    /// The paths in an "open these files" WM_COPYDATA from the DLL, checked: only existing files and folders, at most
    /// 500. Null for any other message.
    /// </summary>
    public static IReadOnlyList<string>? TryReadFiles(int msg, IntPtr lParam) => TryReadFiles(msg, lParam, out bool _);

    /// <summary>COPYDATASTRUCT.dwData of a "lock these files" message (Lock with OrbitDrop, Store version).</summary>
    public const int LockFilesMessage = 0x0D11;
    /// <summary>COPYDATASTRUCT.dwData of an "edit these files" message (Edit with OrbitDrop, 1.0, Store version).</summary>
    public const int EditFilesMessage = 0x0D12;

    /// <summary>The same, saying which entry sent them: 0 OrbitDrop, 1 Lock with OrbitDrop, 2 Edit with OrbitDrop.</summary>
    public static IReadOnlyList<string>? TryReadFiles(int msg, IntPtr lParam, out int kind)
    {
        kind = 0;
        if (msg == WM_COPYDATA && lParam != IntPtr.Zero && Marshal.PtrToStructure<COPYDATASTRUCT>(lParam).dwData == EditFilesMessage)
        {
            kind = 2;
            var data = Marshal.PtrToStructure<COPYDATASTRUCT>(lParam);
            if (data.lpData == IntPtr.Zero || data.cbData < 2 || data.cbData > 4 * 1024 * 1024) return null;
            return Marshal.PtrToStringUni(data.lpData, data.cbData / 2).Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Where(p => p.Length < 32_768 && Path.IsPathFullyQualified(p) && File.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxItems).ToList();
        }
        var files = TryReadFiles(msg, lParam, out bool lockThem);
        kind = lockThem ? 1 : 0;
        return files;
    }

    /// <summary>The same, for both entries: <paramref name="lockThem"/> says it came from "Lock with OrbitDrop".</summary>
    public static IReadOnlyList<string>? TryReadFiles(int msg, IntPtr lParam, out bool lockThem)
    {
        lockThem = false;
        if (msg != WM_COPYDATA || lParam == IntPtr.Zero) return null;
        var data = Marshal.PtrToStructure<COPYDATASTRUCT>(lParam);
        lockThem = data.dwData == LockFilesMessage;
        if ((data.dwData != OpenFilesMessage && !lockThem) || data.lpData == IntPtr.Zero || data.cbData < 2 || data.cbData > 4 * 1024 * 1024) return null;
        string text = Marshal.PtrToStringUni(data.lpData, data.cbData / 2);
        return text.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Length < 32_768 && Path.IsPathFullyQualified(p) && (File.Exists(p) || Directory.Exists(p)))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxItems).ToList();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct COPYDATASTRUCT
    {
        public IntPtr dwData;
        public int cbData;
        public IntPtr lpData;
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
