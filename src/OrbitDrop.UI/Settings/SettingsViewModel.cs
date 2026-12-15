using System.Windows;
using OrbitDrop.Core;
using OrbitDrop.Infrastructure;
using OrbitDrop.UI.Common;

namespace OrbitDrop.UI.Settings;

/// <summary>What the Settings window needs from the app. Every member has a real effect.</summary>
public interface ISettingsHost
{
    AppSettings Settings { get; }
    /// <summary>Applies a change, persists it and triggers its side effects (theme, detector, …).</summary>
    void Update(Action<AppSettings> change);
    bool LaunchAtStartup { get; set; }
    bool AccentFallbackActive { get; }
    IEnumerable<(string Category, string Detail)> Capabilities { get; }
    string VersionText { get; }
    string SettingsPath { get; }
    string LogsPath { get; }
    string? LicensePath { get; }
    void PreviewWheel();
    void ShowOnboarding();
    void OpenPath(string path);
    void ResetSettings();
    // Updates (defaults keep design-review hosts simple)
    string UpdateStatusText => "You're up to date";
    string UpdateButtonText => "Check now";
    bool UpdateBusy => false;
    bool KeyboardShortcutAvailable => true;
    /// <summary>The Store version: the Microsoft Store handles updates, so the update switches are hidden.</summary>
    bool StoreManagedUpdates => false;
    /// <summary>Every option OrbitDrop has, for the Wheel page (built by the app from the live registry).</summary>
    IReadOnlyList<WheelCategory> WheelCatalog => [];
    void UpdateButtonClicked() { }
    /// <summary>"Rate" in the Store version (the Store's own rating window); "Star on GitHub" otherwise.</summary>
    string RateButtonText => "Rate";
    string RateHint => "A quick rating helps other people find OrbitDrop.";
    void RateClicked() { }
    /// <summary>Opens the help form on the website ("help", "bug", "feature"), with OrbitDrop's version filled in.</summary>
    void OpenSupport(string topic, string from, string? details = null) { }
    /// <summary>The OrbitDrop Discord invite, or null while there is none.</summary>
    string? CommunityLink => null;
    void JoinCommunity() { }
    /// <summary>1.0.3: the What's new window, from the small button in the Settings sidebar.</summary>
    void OpenWhatsNew() { }
    /// <summary>Versions and the last problems in the log, for pasting into a report.</summary>
    string SupportDetails() => "";
    /// <summary>Closes OrbitDrop and opens it again (a new language takes effect at start).</summary>
    void RestartApp() { }
    /// <summary>Closes OrbitDrop completely (1.0, a user: "I can't seem to actually close it").</summary>
    void QuitApp() { }
    // Settings sync (Advanced): a folder the PCs share
    string? SyncFolderPath => null;
    string SyncStatus => "Off.";
    /// <summary>Starts syncing with a folder; returns what happened, in words.</summary>
    string StartSync(string folder) => "";
    void StopSync() { }
    /// <summary>Saves a copy of the settings file now ("before import"), kept with the last few backups.</summary>
    void BackupSettings(string reason) { }
    string BackupStatus => "OrbitDrop saves a copy of your settings before every update.";
    IReadOnlyList<SettingsBackup> Backups => [];
    string RestoreBackup(SettingsBackup backup) => "";
}

public sealed class SettingsViewModel : ObservableObject
{
    private readonly ISettingsHost _host;

    public SettingsViewModel(ISettingsHost host)
    {
        _host = host;
        PreviewWheelCommand = new RelayCommand(host.PreviewWheel);
        RestartCommand = new RelayCommand(host.RestartApp);
        ShowOnboardingCommand = new RelayCommand(host.ShowOnboarding);
        OpenLogsCommand = new RelayCommand(() => host.OpenPath(host.LogsPath));
        OpenSettingsFileCommand = new RelayCommand(() => host.OpenPath(Path.GetDirectoryName(host.SettingsPath)!));
        OpenLicenseCommand = new RelayCommand(() => { if (host.LicensePath is { } p) host.OpenPath(p); }, () => host.LicensePath is not null);
        ResetCommand = new RelayCommand(() => { host.ResetSettings(); RaiseAll(); });
        UpdateCommand = new RelayCommand(host.UpdateButtonClicked);
        RateCommand = new RelayCommand(host.RateClicked);
    }

    private AppSettings S => _host.Settings;

    /// <summary>1.0: a page's "new" dot was seen (<paramref name="key"/> is "PeekPage@1.0").</summary>
    public bool SeenNew(string key) => S.SeenNew.Contains(key);

    public void MarkSeen(string key)
    {
        if (!SeenNew(key)) _host.Update(s => s.SeenNew = [.. s.SeenNew, key]);
    }

    private void Set(Action<AppSettings> change, params string[] related)
    {
        _host.Update(change);
        foreach (var r in related) Raise(r);
    }

    // ---- General
    public bool LaunchAtStartup { get => _host.LaunchAtStartup; set { _host.LaunchAtStartup = value; Raise(); } }
    public bool ShowCompletionNotifications { get => S.ShowCompletionNotifications; set => Set(s => s.ShowCompletionNotifications = value, nameof(ShowCompletionNotifications)); }
    /// <summary>1.0.3: every card OrbitDrop shows on its own, in one switch. Off is for good (only problems still show).</summary>
    public bool Notifications { get => S.Notifications; set => Set(s => s.Notifications = value, nameof(Notifications), nameof(NotificationsHint)); }
    public string NotificationsHint => S.Notifications
        ? "Tips, offers, reminders and the card when a task is done, at most one tip or offer a day. Turn off to stop them for good."
        : "Off: OrbitDrop won't show tips, offers or reminders, and finished tasks don't show a card. Problems still show, so you know if something didn't work.";
    public void OpenWhatsNew() => _host.OpenWhatsNew();
    public bool RevealWhenDone { get => S.RevealWhenDone; set => Set(s => s.RevealWhenDone = value, nameof(RevealWhenDone)); }

    // ---- Appearance
    public bool ThemeSystem { get => S.Theme == AppTheme.System; set { if (value) SetTheme(AppTheme.System); } }
    public bool ThemeLight { get => S.Theme == AppTheme.Light; set { if (value) SetTheme(AppTheme.Light); } }
    public bool ThemeDark { get => S.Theme == AppTheme.Dark; set { if (value) SetTheme(AppTheme.Dark); } }
    private void SetTheme(AppTheme t) => Set(s => s.Theme = t, nameof(ThemeSystem), nameof(ThemeLight), nameof(ThemeDark), nameof(AccentFallbackVisible));

    public bool UseWindowsAccent { get => S.UseWindowsAccent; set => Set(s => s.UseWindowsAccent = value, nameof(UseWindowsAccent), nameof(AccentFallbackVisible)); }
    public bool AccentFallbackVisible => S.UseWindowsAccent && _host.AccentFallbackActive;

    public bool SizeSmall { get => S.WheelSize == WheelSize.Small; set { if (value) SetSize(WheelSize.Small); } }
    public bool SizeCompact { get => S.WheelSize == WheelSize.Compact; set { if (value) SetSize(WheelSize.Compact); } }
    public bool SizeStandard { get => S.WheelSize == WheelSize.Standard; set { if (value) SetSize(WheelSize.Standard); } }
    public bool SizeLarge { get => S.WheelSize == WheelSize.Large; set { if (value) SetSize(WheelSize.Large); } }
    private void SetSize(WheelSize size) => Set(s => s.WheelSize = size, nameof(SizeSmall), nameof(SizeCompact), nameof(SizeStandard), nameof(SizeLarge));

    public bool ReduceMotion { get => S.ReduceMotion; set => Set(s => s.ReduceMotion = value, nameof(ReduceMotion)); }

    // Language: "auto" follows Windows. It takes effect when OrbitDrop starts, so a change offers a restart.
    // 1.0.4: a drop-down: "Same as Windows", then every language in its own words (English, العربية, Português (Brasil)…).
    public sealed record LanguageChoice(string Code, string Name);
    public IReadOnlyList<LanguageChoice> LanguageChoices { get; } =
        [new("auto", Loc.T("Same as Windows")), .. Loc.Languages.Select(l => new LanguageChoice(l.Code, l.Name))];
    public string LanguageCode { get => S.Language; set { if (!string.IsNullOrEmpty(value) && value != S.Language) SetLanguage(value); } }
    /// <summary>The chosen language isn't the one showing: "Restart OrbitDrop" appears.</summary>
    public bool LanguageRestartVisible => Loc.Resolve(S.Language) != Loc.Language;
    private void SetLanguage(string code) => Set(s => s.Language = code, nameof(LanguageCode), nameof(LanguageRestartVisible));
    public RelayCommand RestartCommand { get; }
    public bool GlassLook { get => S.GlassLook; set => Set(s => s.GlassLook = value, nameof(GlassLook)); }
    public bool ChristmasLook { get => S.ChristmasLook; set => Set(s => s.ChristmasLook = value, nameof(ChristmasLook), nameof(ChristmasRestartVisible)); }
    /// <summary>The switch no longer matches what OrbitDrop started with: "Restart OrbitDrop" appears (owner, 2026-12-03).</summary>
    public bool ChristmasRestartVisible => Festive.StartedWith is bool started && started != S.ChristmasLook;
    /// <summary>The Christmas look's switch only shows in its season (December 1 to January 2).</summary>
    public bool ChristmasSeason => OrbitDrop.UI.Festive.InSeason(DateTime.Now);
    /// <summary>The glass needs Windows 11 (22H2 or later) with Transparency effects on.</summary>
    public bool GlassAvailable => WindowGlass.Supported;

    // ---- Shortcuts
    public bool TriggerShift { get => S.TriggerKey == TriggerKey.Shift; set { if (value) SetTrigger(TriggerKey.Shift); } }
    public bool TriggerCtrl { get => S.TriggerKey == TriggerKey.Ctrl; set { if (value) SetTrigger(TriggerKey.Ctrl); } }
    public string TriggerName => S.TriggerKey == TriggerKey.Ctrl ? "Ctrl" : "Shift";
    public bool KeyboardShortcut { get => S.KeyboardShortcut; set => Set(s => s.KeyboardShortcut = value, nameof(KeyboardShortcut), nameof(KeyboardShortcutHint), nameof(UseClipboardHint)); }
    public string KeyboardShortcutHint => _host.KeyboardShortcutAvailable
        ? "Select files in File Explorer, on the desktop or in VS Code, press it, then click an option. Click the shortcut to pick your own keys."
        : "Another app is using this shortcut, so OrbitDrop couldn't claim it. Click it to pick another.";
    /// <summary>"Ctrl + Alt + Space", or the combination the user picked.</summary>
    public string WheelShortcutText => KeyCombo.Display(S.WheelShortcut);
    public string WheelShortcutCombo => S.WheelShortcut;
    public bool WheelShortcutIsDefault => S.WheelShortcut == KeyCombo.DefaultWheel;
    public void SetWheelShortcut(string combo) => Set(s => s.WheelShortcut = combo, nameof(WheelShortcutText), nameof(WheelShortcutIsDefault), nameof(KeyboardShortcutHint), nameof(UseClipboardHint), nameof(PointAtFileHint));
    public bool PointAtFile { get => S.PointAtFile; set => Set(s => s.PointAtFile = value, nameof(PointAtFile)); }
    /// <summary>1.0.1: with <see cref="PointAtFile"/> on, a quick tap of Shift opens the wheel for the file under the pointer.</summary>
    public string PointAtFileHint => $"Point at a file in File Explorer or on the desktop and press {WheelShortcutText}: no need to click it first. OrbitDrop selects it for you.";
    public bool UseClipboard { get => S.UseClipboard; set => Set(s => s.UseClipboard = value, nameof(UseClipboard)); }
    public bool PasteAsFile { get => S.PasteAsFile; set => Set(s => s.PasteAsFile = value, nameof(PasteAsFile)); }
    public string UseClipboardHint => S.KeyboardShortcut
        ? $"With nothing selected, {WheelShortcutText} opens the wheel for what you copied: files, or an image such as a screenshot. Copied images are saved to the folder you're in, or Pictures."
        : $"Needs {WheelShortcutText} (above), which is off.";
    public bool ContextMenu { get => S.ContextMenu; set => Set(s => s.ContextMenu = value, nameof(ContextMenu)); }
    public bool ResortAfterRename { get => S.ResortAfterRename; set => Set(s => s.ResortAfterRename = value, nameof(ResortAfterRename)); }
    public string ContextMenuHint => OrbitDrop.Windows.Shell.AppPackage.IsPackaged
        ? "Right-click files or folders in File Explorer and choose OrbitDrop to open the wheel for them."
        : "Right-click files or folders in File Explorer and choose OrbitDrop (on Windows 11, under “Show more options”).";
    public bool LastUsedFirst { get => S.LastUsedFirst; set => Set(s => s.LastUsedFirst = value, nameof(LastUsedFirst)); }
    public bool ShowSizeEstimates { get => S.ShowSizeEstimates; set => Set(s => s.ShowSizeEstimates = value, nameof(ShowSizeEstimates)); }
    public bool OfferUndo { get => S.OfferUndo; set => Set(s => s.OfferUndo = value, nameof(OfferUndo)); }
    public bool KeepOpenOnCentre { get => S.KeepOpenOnCentre; set => Set(s => s.KeepOpenOnCentre = value, nameof(KeepOpenOnCentre), nameof(CentreReleaseHint)); }
    public string CentreReleaseHint => S.KeepOpenOnCentre ? "Keep the wheel open: click an option, or outside to close" : "Cancel without doing anything";
    private void SetTrigger(TriggerKey k) => Set(s => s.TriggerKey = k, nameof(TriggerShift), nameof(TriggerCtrl), nameof(TriggerName));

    // ---- Conversions
    public bool OutputBeside { get => S.OutputLocation == OutputLocation.BesideOriginal; set { if (value) Set(s => s.OutputLocation = OutputLocation.BesideOriginal, nameof(OutputBeside), nameof(OutputToFolder)); } }
    public bool OutputToFolder { get => S.OutputLocation == OutputLocation.Folder; set { if (value && S.OutputFolder is not null) Set(s => s.OutputLocation = OutputLocation.Folder, nameof(OutputBeside), nameof(OutputToFolder)); } }
    public string OutputFolderText => S.OutputFolder ?? "No folder chosen";
    public bool HasOutputFolder => S.OutputFolder is not null;

    public void ChooseOutputFolder(string folder) =>
        Set(s => { s.OutputFolder = folder; s.OutputLocation = OutputLocation.Folder; },
            nameof(OutputFolderText), nameof(HasOutputFolder), nameof(OutputBeside), nameof(OutputToFolder));

    public bool Quality75 { get => S.JpegQuality == 75; set { if (value) SetQuality(75); } }
    public bool Quality85 { get => S.JpegQuality == 85; set { if (value) SetQuality(85); } }
    public bool Quality92 { get => S.JpegQuality == 92; set { if (value) SetQuality(92); } }
    public bool Quality100 { get => S.JpegQuality == 100; set { if (value) SetQuality(100); } }
    private void SetQuality(int q) => Set(s => s.JpegQuality = q, nameof(Quality75), nameof(Quality85), nameof(Quality92), nameof(Quality100));

    public IReadOnlyList<CapabilityRow> Capabilities =>
        _host.Capabilities.Select(c => new CapabilityRow(c.Category, c.Detail)).ToList();

    public bool WorkOnlyInExplorer { get => S.WorkOnlyInExplorer; set => Set(s => s.WorkOnlyInExplorer = value, nameof(WorkOnlyInExplorer)); }
    public bool SafeDrag { get => S.SafeDrag; set => Set(s => s.SafeDrag = value, nameof(SafeDrag)); }

    // ---- Advanced
    public bool ExtendedDragDetection { get => S.ExtendedDragDetection; set => Set(s => s.ExtendedDragDetection = value, nameof(ExtendedDragDetection)); }
    public bool DetailedLogging { get => S.DetailedLogging; set => Set(s => s.DetailedLogging = value, nameof(DetailedLogging)); }
    public string SettingsPath => _host.SettingsPath;
    public string LogsPath => _host.LogsPath;

    // ---- Wheel (customization)
    public IReadOnlyList<WheelCategory> WheelCatalog => _host.WheelCatalog;
    public IReadOnlySet<string> HiddenOptions => new HashSet<string>(S.HiddenOptions, StringComparer.Ordinal);

    public IReadOnlyList<string> OptionOrder => S.OptionOrder;

    public void SetWheel(IEnumerable<string> hidden, IEnumerable<string> order) =>
        Set(s => { s.HiddenOptions = hidden.ToArray(); s.OptionOrder = order.ToArray(); }, nameof(HiddenCount));

    public int HiddenCount => S.HiddenOptions.Length;

    // ------------------------------------------------------------------ community and support
    public bool StoreVersion => _host.StoreManagedUpdates;
    public void OpenSupport(string topic, string from, string? details = null) => _host.OpenSupport(topic, from, details);
    public bool HasCommunity => _host.CommunityLink is not null;
    public void JoinCommunity() => _host.JoinCommunity();
    public void QuitApp() => _host.QuitApp();
    /// <summary>The "Join our community" card in Settings › General: until they join or close it.</summary>
    public bool CommunityCardShown => HasCommunity && !S.CommunityJoined && !S.CommunityCardClosed;
    public void CloseCommunityCard() => _host.Update(s => s.CommunityCardClosed = true);
    public string SupportDetails() => _host.SupportDetails();

    // ---- What Settings asks the app for (keys, the apps on this PC)
    public IKeysHost? Launcher => _host as IKeysHost;

    // ---- About
    public string VersionText => _host.VersionText;
    public Visibility UpdateSwitchesVisibility => _host.StoreManagedUpdates ? Visibility.Collapsed : Visibility.Visible;
    public bool CheckForUpdates { get => S.CheckForUpdates; set => Set(s => s.CheckForUpdates = value, nameof(CheckForUpdates)); }
    public bool AutoInstallUpdates { get => S.AutoInstallUpdates; set => Set(s => s.AutoInstallUpdates = value, nameof(AutoInstallUpdates)); }
    public string AutoInstallHint => _host.StoreManagedUpdates
        ? "OrbitDrop installs Microsoft Store updates by itself the moment you're not using it (never during a game or a film). Off: it leaves them to the Microsoft Store, which updates apps when it likes."
        : "Updates download quietly, are checked against their published checksum, and install the next time you're not using OrbitDrop (never during a game or a film). It restarts in a few seconds with your settings. Turn off to be asked first.";
    public bool ShowWhatsNew { get => S.ShowWhatsNew; set => Set(s => s.ShowWhatsNew = value, nameof(ShowWhatsNew)); }
    public string UpdateStatusText => _host.UpdateStatusText;
    public string UpdateButtonText => _host.UpdateButtonText;
    public bool UpdateButtonEnabled => !_host.UpdateBusy;
    public RelayCommand UpdateCommand { get; }

    /// <summary>Called by the app when an update check or download changes state.</summary>
    public void RefreshUpdates()
    {
        Raise(nameof(UpdateStatusText));
        Raise(nameof(UpdateButtonText));
        Raise(nameof(UpdateButtonEnabled));
    }

    public RelayCommand RateCommand { get; }
    public string RateButtonText => _host.RateButtonText;
    public string RateHint => _host.RateHint;
    public RelayCommand PreviewWheelCommand { get; }
    public RelayCommand ShowOnboardingCommand { get; }
    public RelayCommand OpenLogsCommand { get; }
    public RelayCommand OpenSettingsFileCommand { get; }
    public RelayCommand OpenLicenseCommand { get; }
    public RelayCommand ResetCommand { get; }

    // ---- Same settings on every PC (Advanced)
    public bool SyncOn => _host.SyncFolderPath is not null;
    public string SyncButtonText => SyncOn ? "Change folder…" : "Choose a folder…";
    public string SyncStatus => _host.SyncStatus;
    public string? SyncFolderPath => _host.SyncFolderPath;
    public string StartSync(string folder) { _host.BackupSettings("before syncing"); string r = _host.StartSync(folder); RaiseAll(); return r; }
    public void StopSync() { _host.StopSync(); RaiseAll(); }
    public string SettingsCode() => SettingsSync.ToCode(S);
    public IReadOnlyList<string> RecentSettings => S.RecentSettings;
    public void ClearRecentSettings() => _host.Update(s => s.RecentSettings = []);
    public void RememberSetting(string title) => _host.Update(s => s.RecentSettings = new[] { title }.Concat(s.RecentSettings.Where(t => t != title)).Take(6).ToArray());
    public string ExportSettings() => SettingsSync.Export(S);
    /// <summary>Takes settings from a code or an exported file; returns what happened, in words.</summary>
    public string ImportSettings(string text)
    {
        if (SettingsSync.Read(text, out var error) is null) return error!;
        _host.BackupSettings("before import");
        string? problem = null;
        _host.Update(s => problem = SettingsSync.Import(text, s));
        RaiseAll();
        return problem ?? "Done. This PC now uses those settings (a backup of the old ones was saved).";
    }

    // ---- Backups (Advanced)
    public string BackupStatus => _host.BackupStatus;
    public IReadOnlyList<SettingsBackup> Backups => _host.Backups;
    public string RestoreBackup(SettingsBackup backup) { string r = _host.RestoreBackup(backup); RaiseAll(); return r; }
    /// <summary>Refreshes values that can change outside the window (e.g. accent fallback after a system theme change).</summary>
    public void Refresh() => RaiseAll();
}

public sealed record CapabilityRow(string Category, string Detail);
