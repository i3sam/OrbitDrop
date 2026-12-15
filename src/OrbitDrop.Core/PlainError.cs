using System.Text.RegularExpressions;

namespace OrbitDrop.Core;

/// <summary>
/// 1.0 · Clearer errors: what a failure card says. Providers already explain the problems they expect ("This file is
/// damaged…"); this catches what slips through from Windows and the libraries underneath ("The process cannot access
/// the file because it is being used by another process", "0xC00D36C4", a stack of type names) and says it plainly,
/// with what to do. The original text still goes to the log (and to Report a problem).
/// </summary>
public static partial class PlainError
{
    public static string For(string? message)
    {
        string m = (message ?? "").Trim();
        if (m.Length == 0) return "Something went wrong with this file. Click Report so we can fix it.";
        string low = m.ToLowerInvariant();

        if (low.Contains("password") || low.Contains("encrypt") || (low.Contains("protected") && low.Contains("pdf")))
            return "This file has a password. Remove the password first, then try again.";
        if (low.Contains("being used by another process") || low.Contains("used by another") || low.Contains("sharing violation") || low.Contains("0x80070020"))
            return "Another app has this file open. Close it there and try again.";
        if (low.Contains("access to the path") || low.Contains("access is denied") || low.Contains("unauthorized") || low.Contains("0x80070005"))
            return "Windows won't let OrbitDrop write there (a read-only or protected folder). Try a file in Documents or Downloads.";
        if (low.Contains("not enough space") || low.Contains("disk full") || low.Contains("there is not enough space") || low.Contains("0x80070070"))
            return "There isn't enough space on the drive. Free some up and try again.";
        if (low.Contains("path is too long") || low.Contains("pathtoolong") || low.Contains("filename or extension is too long") || low.Contains("0x800700ce"))
            return "The file's path is too long for Windows. Move it to a shorter folder (like Downloads) and try again.";
        if (low.Contains("could not find file") || low.Contains("could not find a part of the path") || low.Contains("does not exist") || low.Contains("filenotfound"))
            return "The file isn't there any more. It may have been moved or deleted.";
        if (MediaFoundation().IsMatch(m))
            return "Windows can't read this video or sound file. It may be damaged, or need a codec Windows doesn't have.";
        if (low.Contains("out of memory") || low.Contains("outofmemory") || low.Contains("insufficient memory"))
            return "This file is too big to do in one go on this PC. Close a few apps and try again.";
        if (low.Contains("network") && (low.Contains("path") || low.Contains("name")))
            return "The network folder isn't reachable right now. Check the connection and try again.";

        // Already plain (a sentence a person wrote): keep it.
        if (!LooksTechnical(m)) return m;
        return "Something went wrong with this file. Click Report so we can fix it.";
    }

    /// <summary>Hex codes, type names, stack traces or very long text: not something to show a person.</summary>
    public static bool LooksTechnical(string m) =>
        m.Length > 220 || Technical().IsMatch(m) || m.Contains("   at ", StringComparison.Ordinal) || m.Contains("Exception", StringComparison.Ordinal);

    [GeneratedRegex(@"0x[0-9A-Fa-f]{6,8}|HRESULT|E_[A-Z]{3,}|System\.[A-Z]\w+\.|\b[A-Z]\w+\.[A-Z]\w+\.[A-Z]\w+")] private static partial Regex Technical();
    [GeneratedRegex(@"0xC00D[0-9A-Fa-f]{4}|MF_E_|media foundation", RegexOptions.IgnoreCase)] private static partial Regex MediaFoundation();
}
