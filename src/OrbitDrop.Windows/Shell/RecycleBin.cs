using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace OrbitDrop.Windows.Shell;

/// <summary>A file or folder in the Recycle Bin: where it was, when it was deleted, and its two files in the bin.</summary>
public sealed record DeletedFile(string OriginalPath, DateTime Deleted, long Size, string InfoFile, string DataFile)
{
    public string Name => Path.GetFileName(OriginalPath.TrimEnd('\\'));
    public bool IsFolder => Directory.Exists(DataFile);
}

/// <summary>
/// The Recycle Bin. <see cref="Send"/> sends files to it (Undo after a conversion). Undo a delete with one key (0.9.1): the files most recently sent to the Recycle Bin, and putting one back.
/// Each deleted item is two files in the drive's "$Recycle.Bin\&lt;your account&gt;" folder: "$R…" (the file itself) and
/// "$I…" (where it was and when it was deleted). Putting it back moves "$R…" to where it was and removes "$I…", as the
/// Recycle Bin's own Restore does.
/// </summary>
public static class RecycleBin
{
    /// <summary>Sends files and folders to the Recycle Bin with the shell's own operation: no dialogs, always undoable.</summary>
    public static int Send(IReadOnlyList<string> paths)
    {
        var existing = paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
        if (existing.Count == 0) return 0;
        var op = new SHFILEOPSTRUCT
        {
            wFunc = FO_DELETE,
            pFrom = string.Join("\0", existing) + "\0\0", // a double-null-terminated list
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI | FOF_WANTNUKEWARNING,
        };
        int result = SHFileOperationW(ref op);
        if (result != 0 || op.fAnyOperationsAborted) throw new IOException($"The Recycle Bin didn't take the files (code {result}).");
        return existing.Count(p => !File.Exists(p) && !Directory.Exists(p));
    }

    private const uint FO_DELETE = 3;
    private const ushort FOF_SILENT = 0x4, FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40, FOF_NOERRORUI = 0x400, FOF_WANTNUKEWARNING = 0x4000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref SHFILEOPSTRUCT op);

    /// <summary>The newest <paramref name="count"/> items in the Recycle Bins of this PC's drives, newest first.</summary>
    public static IReadOnlyList<DeletedFile> Latest(int count)
    {
        var found = new List<DeletedFile>();
        string? sid = WindowsIdentity.GetCurrent().User?.Value;
        if (sid is null) return found;
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady || drive.DriveType is not (DriveType.Fixed or DriveType.Removable)) continue;
                string bin = Path.Combine(drive.RootDirectory.FullName, "$Recycle.Bin", sid);
                if (!Directory.Exists(bin)) continue;
                foreach (var info in Directory.EnumerateFiles(bin, "$I*"))
                {
                    try
                    {
                        if (ParseInfo(File.ReadAllBytes(info), info) is { } d && (File.Exists(d.DataFile) || Directory.Exists(d.DataFile))) found.Add(d);
                    }
                    catch (Exception) { /* one unreadable entry doesn't hide the rest */ }
                }
            }
            catch (Exception) { }
        }
        return found.OrderByDescending(d => d.Deleted).Take(count).ToList();
    }

    /// <summary>
    /// Reads a "$I…" file: version 1 (Windows Vista to 8: a fixed 520-byte path) or 2 (Windows 10 and 11: the path's
    /// length, then the path). Null when it isn't one.
    /// </summary>
    public static DeletedFile? ParseInfo(byte[] data, string infoFile)
    {
        if (data.Length < 26) return null;
        long version = BitConverter.ToInt64(data, 0), size = BitConverter.ToInt64(data, 8), time = BitConverter.ToInt64(data, 16);
        string path;
        if (version == 2)
        {
            if (data.Length < 30) return null;
            int chars = BitConverter.ToInt32(data, 24);
            if (chars <= 0 || 28 + chars * 2L > data.Length) return null;
            path = Encoding.Unicode.GetString(data, 28, chars * 2).TrimEnd('\0');
        }
        else if (version == 1) path = Encoding.Unicode.GetString(data, 24, Math.Min(520, data.Length - 24)).Split('\0')[0];
        else return null;
        if (path.Length < 3) return null;
        DateTime deleted;
        try { deleted = DateTime.FromFileTimeUtc(time).ToLocalTime(); } catch (ArgumentOutOfRangeException) { return null; }
        string name = Path.GetFileName(infoFile);
        string dataFile = Path.Combine(Path.GetDirectoryName(infoFile) ?? "", "$R" + (name.Length > 2 ? name[2..] : ""));
        return new DeletedFile(path, deleted, size, infoFile, dataFile);
    }

    /// <summary>
    /// Puts it back where it was and returns where it is now: its old place, or "name (2).ext" next to it when something
    /// new has that name. A folder that was deleted with it is made again.
    /// </summary>
    public static string Restore(DeletedFile file)
    {
        string target = file.OriginalPath;
        Directory.CreateDirectory(Path.GetDirectoryName(target) ?? throw new IOException("It has no folder to go back to."));
        if (File.Exists(target) || Directory.Exists(target)) target = FreeName(target);
        if (Directory.Exists(file.DataFile)) Directory.Move(file.DataFile, target);
        else File.Move(file.DataFile, target);
        try { File.Delete(file.InfoFile); } catch (Exception) { }
        // File Explorer windows showing the folder or the Recycle Bin update straight away.
        SHChangeNotify(0x00001000 /* SHCNE_UPDATEDIR */, 0x0005 /* SHCNF_PATHW */, Path.GetDirectoryName(target)!, null);
        SHChangeNotify(0x00001000, 0x0005, Path.GetDirectoryName(file.DataFile)!, null);
        return target;
    }

    private static string FreeName(string path)
    {
        string dir = Path.GetDirectoryName(path)!, name = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
        for (int i = 2; ; i++)
        {
            string next = Path.Combine(dir, $"{name} ({i}){ext}");
            if (!File.Exists(next) && !Directory.Exists(next)) return next;
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern void SHChangeNotify(int eventId, int flags, string item1, string? item2);
}
