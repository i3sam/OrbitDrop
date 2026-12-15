namespace OrbitDrop.Core;

/// <summary>
/// Save a link as PDF (0.9.1): a web link becomes a small Internet shortcut (.url, what Windows makes when a link is
/// dragged to the desktop), so the wheel can work on it like on any file. Copied links (Ctrl + Alt + Space) and links
/// dragged out of a browser are written to OrbitDrop's own temporary folder, named after the page.
/// </summary>
public static class WebLink
{
    /// <summary>Where links dragged or copied into OrbitDrop are kept as shortcuts (gone with the temporary files).</summary>
    public static string Folder => Path.Combine(Path.GetTempPath(), "OrbitDrop", "Links");

    /// <summary>A single web address (http or https) in <paramref name="text"/>, or null (more than one line, spaces, other kinds).</summary>
    public static Uri? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(l => l.Trim('\0').Length > 0).ToArray();
        if (lines.Length != 1) return null;
        string one = lines[0].Trim('\0', '<', '>', '"');
        if (one.Contains(' ') || one.Length > 4000) return null;
        return Uri.TryCreate(one, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.Host.Contains('.') ? uri : null;
    }

    /// <summary>The address in a .url file, or null.</summary>
    public static Uri? Read(string shortcut)
    {
        try
        {
            if (!shortcut.EndsWith(".url", StringComparison.OrdinalIgnoreCase) || !File.Exists(shortcut) || new FileInfo(shortcut).Length > 64 * 1024) return null;
            foreach (var line in File.ReadLines(shortcut))
                if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase)) return Parse(line[4..]);
        }
        catch (Exception) { }
        return null;
    }

    /// <summary>"example.com" (without "www.").</summary>
    public static string Site(Uri url) => url.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? url.Host[4..] : url.Host;

    /// <summary>
    /// A file name for the page: its title when known ("How to bake bread"), else the site and the last part of the
    /// address ("example.com - bread-recipe"). Never empty, never anything Windows refuses in a name.
    /// </summary>
    public static string NameFor(Uri url, string? title)
    {
        string name = title?.Trim() ?? "";
        if (name.Length == 0)
        {
            string last = url.Segments.Length > 1 ? Uri.UnescapeDataString(url.Segments[^1].Trim('/')) : "";
            if (last.Contains('.')) last = Path.GetFileNameWithoutExtension(last);
            name = last.Length > 0 ? $"{Site(url)} - {last}" : Site(url);
        }
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' ');
        name = string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim().TrimEnd('.');
        if (name.Length > 90) name = name[..90].TrimEnd();
        return name.Length > 0 ? name : "Web page";
    }

    /// <summary>Writes (or reuses) a .url shortcut for <paramref name="url"/> in <paramref name="folder"/> and returns its path.</summary>
    public static string Shortcut(Uri url, string? title, string? folder = null)
    {
        folder ??= Folder;
        Directory.CreateDirectory(folder);
        string content = $"[InternetShortcut]\r\nURL={url.AbsoluteUri}\r\n";
        string baseName = NameFor(url, title);
        for (int n = 1; ; n++)
        {
            string path = Path.Combine(folder, n == 1 ? $"{baseName}.url" : $"{baseName} ({n}).url");
            if (!File.Exists(path)) { File.WriteAllText(path, content); return path; }
            if (File.ReadAllText(path) == content) return path; // the same link again
        }
    }
}
