using System.Reflection;
using System.IO;
using OrbitDrop.Infrastructure;

namespace OrbitDrop.App;

/// <summary>
/// Settings sync (Settings › Advanced › Same settings on every PC): the shared settings live in a folder the user picked,
/// and whichever PC changed them last wins. No server: OneDrive, Dropbox, a network folder or Syncthing does the moving.
/// </summary>
public partial class App
{
    private SyncFolder? _sync;
    private string? _syncProblem;

    public string? SyncFolderPath => _settings.SyncFolder;

    public string SyncStatus
    {
        get
        {
            if (_settings.SyncFolder is not { } folder) return "Off. Pick a folder your PCs share: OneDrive, Dropbox, Google Drive, a network folder, a USB stick or Syncthing.";
            if (_syncProblem is { } p) return p;
            if (_sync is { FolderExists: false }) return $"Can't find {folder} right now. Syncing starts again when it's back.";
            string when = _sync?.LastSynced is { } t ? $" · synced {Ago(t)}" : "";
            return $"On · {folder}{when}";
        }
    }

    /// <summary>Called once at start: joins the folder, taking its settings if another PC saved them more recently.</summary>
    private void StartSyncAtLaunch()
    {
        if (_settings.SyncFolder is not { } folder) return;
        OpenSync(folder);
        if (_sync is null || !_sync.FolderExists) return;
        DateTime local = File.Exists(_paths.SettingsFile) ? File.GetLastWriteTimeUtc(_paths.SettingsFile) : DateTime.MinValue;
        if (_sync.ReadExisting() is { } text && _sync.FileTimeUtc > local) TakeSynced(text, "at start");
        else _sync.Write(SettingsSync.Export(_settings));
    }

    /// <summary>Settings › Choose a folder. If another PC already saved settings there, this PC takes them.</summary>
    public string StartSync(string folder)
    {
        if (!Directory.Exists(folder)) return "That folder doesn't exist.";
        _settings.SyncFolder = folder;
        OpenSync(folder);
        string message;
        if (_sync!.ReadExisting() is { } text && SettingsSync.Read(text, out _) is not null)
        {
            TakeSynced(text, "joined");
            message = "Synced. This PC now uses the settings already in that folder.";
        }
        else
        {
            _sync.Write(SettingsSync.Export(_settings));
            message = "Synced. Pick the same folder on your other PCs.";
        }
        SaveNow();
        Log.Info($"Settings sync on: {folder}");
        return message;
    }

    public void StopSync()
    {
        _sync?.Dispose();
        _sync = null;
        _syncProblem = null;
        _settings.SyncFolder = null;
        SaveNow();
        Log.Info("Settings sync off");
    }

    private void OpenSync(string folder)
    {
        _sync?.Dispose();
        _syncProblem = null;
        _sync = new SyncFolder(folder);
        _sync.Changed += text => Dispatcher.BeginInvoke(() => TakeSynced(text, "changed on another PC"));
    }

    private void TakeSynced(string text, string why)
    {
        if (_sync is null) return;
        string? error = null;
        Update(s => error = SettingsSync.Import(text, s));
        if (error is not null)
        {
            _syncProblem = "The settings in the sync folder couldn't be read. Change any setting here to save a fresh copy.";
            Log.Warn($"Settings sync: {error}");
            return;
        }
        _syncProblem = null;
        _sync.Accept(text);
        Log.Info($"Settings sync: took the folder's settings ({why})");
        _settingsVm?.Refresh();
    }

    /// <summary>After every save: the folder gets this PC's shared settings (only when they changed).</summary>
    private void WriteSync()
    {
        if (_sync is not null) _sync.Write(SettingsSync.Export(_settings));
    }
}

/// <summary>Settings backups: one after each update (of the old settings) and before anything replaces them.</summary>
public partial class App
{
    private SettingsBackups _backups = null!;

    private static string ShortVersion
    {
        get
        {
            string v = System.Reflection.Assembly.GetExecutingAssembly().GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";
            int plus = v.IndexOf('+');
            return plus < 0 ? v : v[..plus];
        }
    }

    /// <summary>At start: the first run of a new version backs up the settings the old version left.</summary>
    private void BackupAfterUpdate()
    {
        _backups = new SettingsBackups(_paths.SettingsFile);
        if (_settings.LastRunVersion == ShortVersion) return;
        if (File.Exists(_paths.SettingsFile)) _backups.Save(_settings.LastRunVersion.Length > 0 ? $"from {_settings.LastRunVersion}" : $"before {ShortVersion}");
        _settings.LastRunVersion = ShortVersion;
        SaveNow();
    }

    public void BackupSettings(string reason)
    {
        SaveNow(); // what's on screen is what gets backed up
        _backups.Save(reason);
    }

    public IReadOnlyList<SettingsBackup> Backups => _backups.List();

    public string BackupStatus => _backups.List() is { Count: > 0 } list
        ? $"A copy is saved after every update and before an import. Latest: {list[0].Label}."
        : "A copy is saved after every update and before an import. None yet.";

    /// <summary>Puts a backup back. What this PC has already asked, and the sync folder, stay as they are.</summary>
    public string RestoreBackup(SettingsBackup backup)
    {
        if (!File.Exists(backup.Path)) return "That backup is gone.";
        var restored = new SettingsStore(backup.Path).Load();
        BackupSettings("before restore");
        var now = _settings;
        restored.RatingAsked |= now.RatingAsked; restored.OnboardingCompleted |= now.OnboardingCompleted;
        restored.SuccessfulJobs = Math.Max(restored.SuccessfulJobs, now.SuccessfulJobs);
        restored.LastRunVersion = now.LastRunVersion; restored.SyncFolder = now.SyncFolder;
        Update(s =>
        {
            foreach (var p in typeof(AppSettings).GetProperties())
                if (p.CanWrite && p.CanRead) p.SetValue(s, p.GetValue(restored));
        });
        Log.Info($"Settings restored from {Path.GetFileName(backup.Path)}");
        return $"Restored the settings from {backup.Label}.";
    }
}
