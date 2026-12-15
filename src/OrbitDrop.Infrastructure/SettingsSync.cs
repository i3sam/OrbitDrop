using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OrbitDrop.Infrastructure;

/// <summary>
/// The settings that make sense on every PC, as a file, a code to paste, or a synced folder. What only fits one PC
/// (folders) and one-time screens never leaves this PC, so importing can't point at a folder that isn't there.
/// </summary>
public static class SettingsSync
{
    public const string CodePrefix = "ODS1.";
    private const string App = "OrbitDrop", Kind = "settings";
    private const int Version = 1;

    /// <summary>
    /// The settings that are shared. Everything else stays on this PC. Names, not nameof: the GitHub and Store versions
    /// share this file, and each uses the names it has.
    /// </summary>
    private static readonly string[] Names =
    [
        "ShowCompletionNotifications", "RevealWhenDone", "Theme", "UseWindowsAccent", "WheelSize", "ReduceMotion",
        "TriggerKey", "KeyboardShortcut", "WheelShortcut", "KeepOpenOnCentre", "PointAtFile", "UseClipboard",
        "PasteAsFile", "ContextMenu", "ResortAfterRename", "LastUsedFirst", "ShowSizeEstimates", "OfferUndo",
        "ArrowHeadAtStart", "JpegQuality", "WorkOnlyInExplorer", "SafeDrag", "CheckForUpdates", "AutoInstallUpdates",
        "HiddenOptions", "OptionOrder", "StartMode", "ShowWhatsNew", "SleepApps", "ScreenTextOn", "ScreenTextShortcut",
        "InputLockOn", "InputLockShortcut", "InputLockMouse", "FocusFollowsMouse", "FocusRaise", "FocusDelayMs",
        "MouseToNewWindows",
    ];

    public static readonly string[] Shared = Names.Where(n => typeof(AppSettings).GetProperty(n) is not null).ToArray();

    private static readonly PropertyInfo[] SharedProps = Shared.Select(n => typeof(AppSettings).GetProperty(n)!).ToArray();
    private static string Key(string name) => SettingsStore.Json.PropertyNamingPolicy!.ConvertName(name);

    /// <summary>The shared settings as JSON (no timestamps, so the same settings always give the same text).</summary>
    public static string Export(AppSettings settings)
    {
        var all = JsonSerializer.SerializeToNode(settings, SettingsStore.Json)!.AsObject();
        var shared = new JsonObject();
        foreach (var name in Shared) shared[Key(name)] = all[Key(name)]?.DeepClone();
        var doc = new JsonObject { ["app"] = App, ["kind"] = Kind, ["version"] = Version, ["settings"] = shared };
        return doc.ToJsonString(SettingsStore.Json);
    }

    /// <summary>The shared settings as one line of text to paste on another PC.</summary>
    public static string ToCode(AppSettings settings)
    {
        var json = JsonNode.Parse(Export(settings))!.ToJsonString();
        using var ms = new MemoryStream();
        using (var z = new DeflateStream(ms, CompressionLevel.SmallestSize)) z.Write(Encoding.UTF8.GetBytes(json));
        return CodePrefix + Convert.ToBase64String(ms.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>Reads an exported file, a synced file or a settings code. Null and an error in words when it isn't one.</summary>
    public static JsonObject? Read(string text, out string? error)
    {
        error = null;
        text = (text ?? "").Trim();
        try
        {
            if (text.StartsWith(CodePrefix, StringComparison.Ordinal))
            {
                string b64 = new string(text[CodePrefix.Length..].Where(c => !char.IsWhiteSpace(c)).ToArray()).Replace('-', '+').Replace('_', '/');
                b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
                using var z = new DeflateStream(new MemoryStream(Convert.FromBase64String(b64)), CompressionMode.Decompress);
                using var r = new StreamReader(z, Encoding.UTF8);
                text = r.ReadToEnd();
            }
            if (JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) is not JsonObject doc
                || (string?)doc["app"] != App || (string?)doc["kind"] != Kind || doc["settings"] is not JsonObject settings)
            {
                error = "That isn't OrbitDrop settings. Copy the whole code (it starts with ODS1.) or pick a file exported from OrbitDrop.";
                return null;
            }
            if ((int?)doc["version"] > Version)
            {
                error = "These settings come from a newer OrbitDrop. Update OrbitDrop on this PC, then try again.";
                return null;
            }
            return settings;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidDataException or InvalidOperationException)
        {
            error = "That code is incomplete or damaged. Copy the whole code again (it starts with ODS1.).";
            return null;
        }
    }

    /// <summary>Puts the shared settings from <paramref name="shared"/> into <paramref name="target"/>; the rest of target is untouched.</summary>
    public static void Apply(JsonObject shared, AppSettings target)
    {
        // Through a full copy of this PC's settings, so the incoming values are read with the same rules and cleaned up.
        var merged = JsonSerializer.SerializeToNode(target, SettingsStore.Json)!.AsObject();
        foreach (var name in Shared)
            if (shared.TryGetPropertyValue(Key(name), out var value)) merged[Key(name)] = value?.DeepClone();
        var incoming = merged.Deserialize<AppSettings>(SettingsStore.Json) ?? throw new JsonException("Empty settings");
        incoming.Normalize();
        foreach (var p in SharedProps) p.SetValue(target, p.GetValue(incoming));
    }

    /// <summary>Reads and applies in one go; returns an error in words, or null when it worked.</summary>
    public static string? Import(string text, AppSettings target)
    {
        if (Read(text, out var error) is not { } shared) return error;
        try { Apply(shared, target); return null; }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            return "Some of these settings couldn't be read, so nothing was changed.";
        }
    }
}

/// <summary>
/// Keeps the shared settings in a folder the user picked (OneDrive, Dropbox, Google Drive, a network folder, Syncthing…):
/// writes them there when they change here, and reports when another PC changed the file.
/// </summary>
public sealed class SyncFolder : IDisposable
{
    public const string FileName = "OrbitDrop settings.json";

    private readonly FileSystemWatcher? _watcher;
    private readonly System.Threading.Timer _debounce;
    private string? _last;

    public SyncFolder(string folder)
    {
        Folder = folder;
        FilePath = Path.Combine(folder, FileName);
        _debounce = new System.Threading.Timer(_ => CheckFile());
        if (!Directory.Exists(folder)) return;
        _watcher = new FileSystemWatcher(folder, FileName) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
        _watcher.Changed += Poke; _watcher.Created += Poke; _watcher.Renamed += Poke;
        _watcher.EnableRaisingEvents = true;
    }

    public string Folder { get; }
    public string FilePath { get; }
    public bool FolderExists => Directory.Exists(Folder);
    public DateTimeOffset? LastSynced { get; private set; }

    /// <summary>The file changed and isn't what this PC wrote: another PC's settings (raised on a worker thread).</summary>
    public event Action<string>? Changed;

    /// <summary>The settings already in the folder, or null.</summary>
    public string? ReadExisting()
    {
        try { return File.Exists(FilePath) ? File.ReadAllText(FilePath) : null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public DateTime? FileTimeUtc => File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : null;

    /// <summary>Remembers text as what's in the folder (after reading it in), so it isn't reported back.</summary>
    public void Accept(string text) { _last = text; LastSynced = DateTimeOffset.Now; }

    /// <summary>Writes this PC's shared settings, unless the folder already has exactly these.</summary>
    public void Write(string text)
    {
        if (text == _last || !FolderExists) return;
        try
        {
            if (ReadExisting() != text) File.WriteAllText(FilePath, text);
            Accept(text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Settings sync: couldn't write {FilePath}: {ex.Message}"); }
    }

    // Cloud apps write in several steps: wait until the file has been quiet for a moment.
    private void Poke(object? sender, FileSystemEventArgs e) => _debounce.Change(1200, System.Threading.Timeout.Infinite);

    private void CheckFile()
    {
        if (ReadExisting() is not { } text || text == _last || string.IsNullOrWhiteSpace(text)) return;
        Changed?.Invoke(text);
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _debounce.Dispose();
    }
}
