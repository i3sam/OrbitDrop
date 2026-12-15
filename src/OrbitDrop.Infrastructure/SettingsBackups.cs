using System.Globalization;

namespace OrbitDrop.Infrastructure;

/// <summary>One saved copy of the settings file: when, and why ("before 0.7.1", "before import").</summary>
public sealed record SettingsBackup(string Path, DateTime Taken, string Reason)
{
    public string Label => $"{Taken:d MMM yyyy, HH:mm} · {Reason}";
}

/// <summary>
/// Copies of settings.json in a "backups" folder beside it: one before every update, and one before an import, a sync
/// or a restore replaces the settings. The newest <see cref="Keep"/> are kept.
/// </summary>
public sealed class SettingsBackups
{
    public const int Keep = 10;
    private const string Stamp = "yyyyMMdd-HHmmss";

    private readonly string _settingsFile;

    public SettingsBackups(string settingsFile)
    {
        _settingsFile = settingsFile;
        Folder = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(settingsFile)!, "backups");
    }

    public string Folder { get; }

    /// <summary>Copies the settings file as it is on disk now. Null if there's nothing to back up.</summary>
    public SettingsBackup? Save(string reason)
    {
        try
        {
            if (!File.Exists(_settingsFile)) return null;
            Directory.CreateDirectory(Folder);
            var now = DateTime.Now;
            string safe = new string(reason.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '.' or '-' ? c : '-').ToArray()).Trim();
            string path = System.IO.Path.Combine(Folder, $"settings {now.ToString(Stamp, CultureInfo.InvariantCulture)} {safe}.json");
            File.Copy(_settingsFile, path, overwrite: true);
            foreach (var old in List().Skip(Keep)) { try { File.Delete(old.Path); } catch (IOException) { } }
            Log.Info($"Settings backed up ({reason})");
            return new SettingsBackup(path, now, reason);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Couldn't back up settings: {ex.Message}");
            return null;
        }
    }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<SettingsBackup> List()
    {
        if (!Directory.Exists(Folder)) return [];
        var list = new List<SettingsBackup>();
        foreach (var path in Directory.EnumerateFiles(Folder, "settings *.json"))
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(path)["settings ".Length..];
            int space = name.IndexOf(' ');
            string stamp = space < 0 ? name : name[..space], reason = space < 0 ? "" : name[(space + 1)..];
            if (DateTime.TryParseExact(stamp, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var taken))
                list.Add(new SettingsBackup(path, taken, reason));
        }
        return list.OrderByDescending(b => b.Taken).ToList();
    }
}
