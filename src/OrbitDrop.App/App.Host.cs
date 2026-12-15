using System.Windows.Media;
using OrbitDrop.Infrastructure;
using OrbitDrop.UI.Launcher;
using OrbitDrop.UI.Settings;
using OrbitDrop.Windows.Interop;
using OrbitDrop.Windows.Shell;

namespace OrbitDrop.App;

/// <summary>What Settings asks the app for: the apps on this PC (for Sleep), their icons, and whether a key is free.</summary>
public partial class App : IKeysHost
{
    AppSettings IKeysHost.Settings => _settings;

    public bool WheelKeyWorks => _hotkey?.Registered ?? false;

    public bool ScreenTextKeyWorks => _screenTextHotkey?.Registered ?? false;

    public void TryScreenText() => _ = ScreenTextAsync();

    public bool ShortcutFree(string combo)
    {
        if (_messages is null || !KeyCombo.TryParse(combo, out uint m, out uint k)) return false;
        if (KeyCombo.IsMouse(k)) return true; // mouse buttons aren't claimed by other apps the way keys are
        string normal = KeyCombo.Normalize(combo) ?? "";
        if ((_settings.ScreenTextOn && normal == KeyCombo.Normalize(_settings.ScreenTextShortcut))
            || (_settings.InputLockOn && normal == KeyCombo.Normalize(_settings.InputLockShortcut))) return true; // ours already
        using var probe = new GlobalHotkey(_messages, m, k, () => { });
        return probe.Registered;
    }

    private Task<IReadOnlyList<InstalledApp>>? _installedApps;
    private DateTime _installedAppsRead;

    /// <summary>The Start menu's apps, read again when the last read is over a minute old.</summary>
    public Task<IReadOnlyList<InstalledApp>> InstalledAppsAsync()
    {
        if (_installedApps is { IsCompleted: true } && DateTime.UtcNow - _installedAppsRead > TimeSpan.FromMinutes(1)) _installedApps = null;
        if (_installedApps is null) { _installedAppsRead = DateTime.UtcNow; _installedApps = ReadInstalledAppsAsync(); }
        return _installedApps;
    }

    private static async Task<IReadOnlyList<InstalledApp>> ReadInstalledAppsAsync()
    {
        IReadOnlyList<InstalledApp> apps = [];
        try { await OrbitDrop.Conversion.StaWorker.RunAsync(() => apps = InstalledApps.Read(), "OrbitDrop apps"); }
        catch (Exception ex) { Log.Warn($"Couldn't read the Start menu's apps: {ex.Message}"); }
        Log.Info($"Start menu: {apps.Count} apps");
        return apps;
    }

    private (DateTime At, IReadOnlyList<(string Program, string Title)> Apps)? _running;
    /// <summary>The apps with a window open now, kept for 5 seconds.</summary>
    public IReadOnlyList<(string Program, string Title)> RunningApps()
    {
        if (_running is { } r && DateTime.UtcNow - r.At < TimeSpan.FromSeconds(5)) return r.Apps;
        var apps = RunningWindows.Apps();
        _running = (DateTime.UtcNow, apps);
        return apps;
    }

    private readonly Dictionary<string, ImageSource?> _icons = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The icon Windows shows for an app or folder, read once and kept.</summary>
    public ImageSource? AppIcon(string idOrPath)
    {
        if (string.IsNullOrWhiteSpace(idOrPath)) return null;
        if (_icons.TryGetValue(idOrPath, out var cached)) return cached;
        ImageSource? icon = null;
        try { icon = InstalledApps.Icon(idOrPath, 64); }
        catch (Exception ex) { Log.Warn($"No icon for {idOrPath}: {ex.Message}"); }
        return _icons[idOrPath] = icon;
    }
}
