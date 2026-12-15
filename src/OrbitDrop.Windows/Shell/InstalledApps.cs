using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace OrbitDrop.Windows.Shell;

/// <summary>An app from the Start menu: its name and the ID that starts it (shell:AppsFolder\{Id}).</summary>
public sealed record InstalledApp(string Name, string Id);

/// <summary>
/// The apps in the Start menu's "All apps" list (the shell's AppsFolder), and the icons Windows shows for apps,
/// programs and folders. Reading the list uses the Shell automation objects, so it runs on an STA thread.
/// </summary>
public static class InstalledApps
{
    /// <summary>Every app in "All apps", by name, without uninstallers, help files and web links. Call on an STA thread.</summary>
    public static IReadOnlyList<InstalledApp> Read()
    {
        var apps = new List<InstalledApp>();
        var type = Type.GetTypeFromProgID("Shell.Application");
        if (type is null) return apps;
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic folder = shell.NameSpace("shell:AppsFolder");
            foreach (dynamic item in folder.Items())
            {
                string name = item.Name ?? "", id = item.Path ?? "";
                if (name.Length == 0 || id.Length == 0 || Skip(name, id)) continue;
                apps.Add(new InstalledApp(name, id));
            }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
        return apps.DistinctBy(a => a.Name, StringComparer.OrdinalIgnoreCase).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static bool Skip(string name, string id)
    {
        if (id.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return true; // web links pinned to Start
        string ext = Path.GetExtension(id).ToLowerInvariant();
        if (ext is ".url" or ".chm" or ".txt" or ".html" or ".htm" or ".pdf" or ".rtf") return true;
        return name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Uninst", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Browsers on this PC, by name and program path (for "open this website in…").</summary>
    public static IReadOnlyList<(string Name, string Path)> Browsers()
    {
        var found = new List<(string, string)>();
        foreach (var (name, exe) in new[] { ("Google Chrome", "chrome.exe"), ("Microsoft Edge", "msedge.exe"), ("Firefox", "firefox.exe"), ("Brave", "brave.exe"), ("Opera", "opera.exe"), ("Vivaldi", "vivaldi.exe") })
            if (ProgramPath(exe) is { } path) found.Add((name, path));
        // Every other browser Windows knows (Default apps lists the same ones): Zen, Arc, LibreWolf, Opera GX, Floorp…
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using var clients = root.OpenSubKey(@"SOFTWARE\Clients\StartMenuInternet");
            if (clients is null) continue;
            foreach (var id in clients.GetSubKeyNames())
            {
                try
                {
                    using var client = clients.OpenSubKey(id);
                    using var command = client?.OpenSubKey(@"shell\open\command");
                    if (command?.GetValue(null) is not string line || ExeFrom(line) is not { } exe || !File.Exists(exe)) continue;
                    if (found.Any(f => f.Item2.Equals(exe, StringComparison.OrdinalIgnoreCase))) continue;
                    string name = client?.GetValue(null) as string is { Length: > 0 } n ? n : Path.GetFileNameWithoutExtension(exe);
                    if (found.Any(f => f.Item1.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
                    if (name.Contains("Internet Explorer", StringComparison.OrdinalIgnoreCase) || exe.EndsWith("iexplore.exe", StringComparison.OrdinalIgnoreCase)) continue; // retired: opens Edge
                    found.Add((name, exe));
                }
                catch (Exception) { }
            }
        }
        return found;
    }

    /// <summary>The Windows default browser's program (Settings › Apps › Default apps), or null.</summary>
    public static string? DefaultBrowser()
    {
        try
        {
            using var choice = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice");
            if (choice?.GetValue("ProgId") is not string progId) return null;
            using var command = Registry.ClassesRoot.OpenSubKey($@"{progId}\shell\open\command");
            return command?.GetValue(null) is string line && ExeFrom(line) is { } exe && File.Exists(exe) ? exe : null;
        }
        catch (Exception) { return null; }
    }

    /// <summary>The program in a command line: "\"C:\…\zen.exe\" -osint" → C:\…\zen.exe.</summary>
    private static string? ExeFrom(string line)
    {
        line = line.Trim();
        if (line.StartsWith('"')) { int end = line.IndexOf('"', 1); return end > 1 ? line[1..end] : null; }
        int exe = line.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? line[..(exe + 4)] : null;
    }

    /// <summary>A program's path from Windows' App Paths ("chrome.exe" → "C:\…\chrome.exe"), or null.</summary>
    public static string? ProgramPath(string exe)
    {
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using var key = root.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exe}");
            if (key?.GetValue(null) is string path && File.Exists(path.Trim('"'))) return path.Trim('"');
        }
        return null;
    }

    /// <summary>
    /// The icon Windows shows for an app ID, a program or a folder, <paramref name="size"/> pixels square with its
    /// transparency; null when there is none. Call on an STA thread; the bitmap is frozen, so any thread can use it.
    /// </summary>
    public static BitmapSource? Icon(string target, int size)
    {
        string parse = IsPath(target) ? target : $"shell:AppsFolder\\{target}";
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(parse, IntPtr.Zero, ref iid, out var factory) != 0 || factory is null) return null;
        IntPtr bitmap = IntPtr.Zero;
        try
        {
            // ICONONLY: the app's icon, never a thumbnail of a file's contents.
            if (factory.GetImage(new NativeSize { Width = size, Height = size }, 0x4 | 0x1, out bitmap) != 0 || bitmap == IntPtr.Zero) return null;
            return FromHBitmap(bitmap);
        }
        catch (COMException) { return null; }
        finally
        {
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            Marshal.ReleaseComObject(factory);
        }
    }

    /// <summary>
    /// What File Explorer shows for a file at its biggest: a picture of its contents (a document's first page, a video's
    /// frame) when Windows can make one, else its icon. Up to <paramref name="size"/> pixels; null when there's nothing.
    /// Call on an STA thread.
    /// </summary>
    public static BitmapSource? Thumbnail(string path, int size)
    {
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var factory) != 0 || factory is null) return null;
        IntPtr bitmap = IntPtr.Zero;
        try
        {
            // RESIZETOFIT | BIGGERSIZEOK: the real thumbnail, as big as Windows has it.
            if (factory.GetImage(new NativeSize { Width = size, Height = size }, 0x0 | 0x1, out bitmap) != 0 || bitmap == IntPtr.Zero) return null;
            return FromHBitmap(bitmap);
        }
        catch (COMException) { return null; }
        finally
        {
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            Marshal.ReleaseComObject(factory);
        }
    }

    /// <summary>
    /// A file or folder path ("C:\…", "\\server\…"), as opposed to a Start menu app ID. App IDs of desktop programs can
    /// contain backslashes too ("{6D809377-…}\Notepad++\notepad++.exe"), but never a drive.
    /// </summary>
    public static bool IsPath(string target) =>
        (target.Length > 2 && target[1] == ':' && target[2] == '\\') || target.StartsWith(@"\\", StringComparison.Ordinal);

    /// <summary>
    /// Copies a 32-bit shell bitmap row by row from the top, keeping its alpha (Imaging.CreateBitmapSourceFromHBitmap
    /// drops it, which gives icons a black box).
    /// </summary>
    private static BitmapSource? FromHBitmap(IntPtr bitmap)
    {
        if (GetObject(bitmap, Marshal.SizeOf<NativeBitmap>(), out var info) == 0 || info.Width <= 0 || info.Height == 0) return null;
        int w = info.Width, h = Math.Abs(info.Height), stride = w * 4;
        var pixels = new byte[stride * h];
        var header = new BitmapInfoHeader { Size = Marshal.SizeOf<BitmapInfoHeader>(), Width = w, Height = -h, Planes = 1, BitCount = 32 };
        IntPtr dc = GetDC(IntPtr.Zero);
        try { if (GetDIBits(dc, bitmap, 0, (uint)h, pixels, ref header, 0) == 0) return null; }
        finally { ReleaseDC(IntPtr.Zero, dc); }
        var source = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
        source.Freeze();
        return source;
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativeSize { public int Width, Height; }
    [StructLayout(LayoutKind.Sequential)] private struct NativeBitmap { public int Type, Width, Height, WidthBytes; public ushort Planes, BitsPixel; public IntPtr Bits; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(NativeSize size, int flags, out IntPtr bitmap);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
    [DllImport("gdi32.dll")] private static extern int GetObject(IntPtr handle, int size, out NativeBitmap bitmap);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, [Out] byte[] bits, ref BitmapInfoHeader info, uint usage);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
}
