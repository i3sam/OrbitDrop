using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using OrbitDrop.Conversion.Documents;
using OrbitDrop.Conversion.Imaging;
using OrbitDrop.Conversion.Media;
using OrbitDrop.Conversion.Pdf;
using OrbitDrop.Core;
using OrbitDrop.Infrastructure;
using OrbitDrop.Jobs;
using OrbitDrop.Tools;
using OrbitDrop.UI;
using OrbitDrop.UI.Onboarding;
using OrbitDrop.UI.Settings;
using OrbitDrop.UI.Toasts;
using OrbitDrop.UI.Tray;
using OrbitDrop.UI.Wheel;
using OrbitDrop.Windows.DragDrop;
using OrbitDrop.Windows.Shell;

namespace OrbitDrop.App;

/// <summary>Composition root and lifecycle. OrbitDrop lives in the notification area; it has no main window.</summary>
public partial class App : Application, ISettingsHost, ITrayCommands
{
    private AppPaths _paths = new();
    /// <summary>
    /// --profile &lt;folder&gt;: a test run with its own settings and logs in that folder, so trying a new build
    /// never touches the real ones. It also leaves the PC alone: no GitHub updater, no right-click menu registration.
    /// </summary>
    private bool _testProfile;
    private string? _profileRoot;
    /// <summary>Settings › Appearance › Language: OrbitDrop closes and opens again in the new language.</summary>
    private bool _restartOnExit;
    /// <summary>The Store version.</summary>
    private static bool StoreLike => AppPackage.IsPackaged;
    private SingleInstance? _instance;
    private SettingsStore _store = null!;
    private AppSettings _settings = new();
    private OperationRegistry _registry = null!;
    private MessageWindow? _messages;
    private SystemTheme? _systemTheme;
    private TrayIcon? _tray;
    private DragSessionDetector? _detector;
    private InteractionController? _interaction;
    private ShellIntegration _shell = null!;
    private ToastManager _toasts = null!;
    private SettingsWindow? _settingsWindow;
    private OnboardingWindow? _onboarding;
    private DispatcherTimer? _saveDebounce;
    private UpdateManager? _updates;
    private JobQueue? _jobs;
    private readonly InputBroker _inputs = new();
    private IShortcut? _hotkey;
    private SettingsViewModel? _settingsVm;

    /// <summary>The app's language (Settings › General › Language, "auto" = Windows'), set once before the first window opens.</summary>
    private void UseLanguage(string? setting)
    {
        if (OrbitDrop.UI.LocUi.Installed) return;
        Loc.Use(Loc.Resolve(setting));
        try { OrbitDrop.UI.LocUi.Install(this); }
        catch (Exception ex) { Loc.Use("en"); Log.Error("Language: couldn't switch, staying in English", ex); }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string[] args = e.Args;

        ThemeManager.Current.Initialize(this);
        // ORBITDROP_LANG=ar (tests) picks the language before anything is drawn; otherwise Settings does, below.
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ORBITDROP_LANG"))) UseLanguage(null);

        // --profile <folder>: a separate settings folder, for trying things without touching your own settings.
        int profile = Array.IndexOf(args, "--profile");
        if (profile >= 0 && profile + 1 < args.Length)
        {
            string root = Path.GetFullPath(args[profile + 1]);
            _paths = new AppPaths(Path.Combine(root, "Roaming"), Path.Combine(root, "Local"));
            _testProfile = true;
            _profileRoot = root;
        }

        _instance = new SingleInstance();
        if (!_instance.IsFirst)
        {
            // Opened from Start (or its icon) while OrbitDrop runs: this launch was started by the person, so it may hand
            // the running copy the right to come to the front. Without it, Windows opens that window behind the others.
            OrbitDrop.Windows.Interop.Win32.AllowSetForegroundWindow(OrbitDrop.Windows.Interop.Win32.ASFW_ANY);
            _instance.SignalFirstInstance(); // the running copy opens its window
            Shutdown(0);
            return;
        }

        Log.Initialize(_paths.LogsDirectory);
        _store = new SettingsStore(_paths.SettingsFile);
        _settings = _store.Load();
        UseLanguage(_settings.Language);
        Log.Detailed = _settings.DetailedLogging;
        OrbitDrop.Windows.Diagnostics.Sink = Log.Info;
        Log.Info($"OrbitDrop {VersionText} starting | {Environment.OSVersion} | .NET {Environment.Version}");

        DispatcherUnhandledException += (_, ex) =>
        {
            Log.Error("Unhandled UI exception", ex.Exception);
            ex.Handled = true; // keep the tray app alive; the failure is logged locally
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log.Error("Unhandled exception", ex.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, ex) => { Log.Error("Unobserved task exception", ex.Exception); ex.SetObserved(); };

        Festive.Enabled = _settings.ChristmasLook;
        Festive.HookIcons(); // the snowy icon on every window and picture of the logo, in the season
        ThemeManager.Current.Apply(_settings.Theme, _settings.UseWindowsAccent, _settings.ReduceMotion, _settings.GlassLook);

        ClipboardCaptures.Folder = Path.Combine(_paths.LocalDirectory, "Clipboard");
        _registry = BuildRegistry(new FileActionsProvider(() => _settings.RecentFolders, RememberFolder));
        _jobs = new JobQueue(_registry, maxConcurrentJobs: 2);
        var jobs = _jobs;
        _shell = new ShellIntegration(Dispatcher) { FloatHandler = ShowShelf };
        _toasts = new ToastManager { NotifyOnCompletion = () => _settings.Notifications && _settings.ShowCompletionNotifications, ReportProblem = job => OpenSupport("bug", "error", JobDetails(job)) };

        _messages = new MessageWindow();
        _systemTheme = new SystemTheme(_messages);
        _messages.Message += OnShellMessage; // files chosen in File Explorer's right-click menu
        StartPasteAsFile();
        _systemTheme.Changed += () => Dispatcher.BeginInvoke(ApplyAppearance);

        _detector = new DragSessionDetector();
        _detector.Start();
        OrbitDrop.UI.Onboarding.InternalDrag.Starting = () => _detector?.ArmInternal();
        ApplyInteractionSettings();
        ApplySafeDrag();

        var wheel = new RadialWheel();
        wheel.Prewarm();
        RegisterInputs();
        _interaction = new InteractionController(wheel, _detector, _registry, jobs, _toasts, () => _settings, CreateContext, _shell, _inputs.AskAsync)
        {
            StartMode = () => OperationMode.Convert,
            Suspended = () => Quiet,
        };
        _interaction.JobFinished += (_, outputs) => { if (outputs.Count > 0) OnSuccessfulJob(); };
        _interaction.RememberChoice = (key, slot) => Update(s => s.LastUsed[key] = slot);

        _tray = new TrayIcon(_messages, TrayIconBytes(), TrayTooltip);
        _tray.Invoked += pt => ShowTrayMenu(pt);
        _tray.ContextMenuRequested += pt => ShowTrayMenu(pt);
        _tray.Show();

        _updates = new UpdateManager(_toasts, () => _settings, Update, () => _instance?.ReleaseOwnership(), Quit, IsInUse);
        _updates.Changed += () => _settingsVm?.RefreshUpdates();
        if (_testProfile) Log.Info($"Test profile: {_paths.RoamingDirectory} (no updater, no right-click menu)");
        else if (!AppPackage.IsPackaged) _updates.Start(); // GitHub version: our own updater
        else StartStoreUpdates();                          // Store version: install Store updates as soon as idle

        ApplyHotkey();
        ApplyScreenText();
        ApplyInputLock();
        ApplyResort();
        ApplyFocusFollowsMouse();
        AppSleep.Changed += OnSleepChanged;
        AppSleep.Start(SleepRules);
        ApplyContextMenu();
        StartSyncAtLaunch();
        _instance.ListenForActivation(() => Dispatcher.BeginInvoke(OpenedAgain));

        // The silent installer relaunches with --updated after an in-app update.
        bool updated = args.Contains("--updated");
        bool background = args.Contains("--background") || updated || AppPackage.LaunchedAtSignIn;
        if (updated)
        {
            if (_settings.Notifications) _toasts.ShowMessage(ToastKind.Success, "OrbitDrop updated", $"You're now on version {UpdateManager.Current}. Your settings were kept.", ScreenInfo.CursorPosition);
        }
        else if (!_settings.OnboardingCompleted && !background) ShowOnboarding(firstRun: true);
        else if (!background) OpenSettings(); // opened by hand: OrbitDrop itself opens, right away
        Log.Info("Ready");
    }

    private static OperationRegistry BuildRegistry(FileActionsProvider? actions = null) =>
        new([new ImageConversionProvider(), new PdfProvider(), new PdfToolsProvider(), new DocumentProvider(), new MediaFoundationProvider(), new MediaEditingProvider(), new BpmProvider(),
             new ImageToolsProvider(), new ArchiveProvider(), actions ?? new FileActionsProvider(), new QrReadProvider(), new PrintProvider(), new WebPagePdfProvider(), new FileUsersProvider(),
             new ImageTextProvider(), new OrbitDrop.Tools.Metadata.MetadataProvider()]);

    private OperationContext CreateContext() => new()
    {
        Output = new OutputOptions(_settings.OutputLocation, _settings.OutputFolder),
        JpegQuality = _settings.JpegQuality,
        Shell = _shell,
    };

    private string TrayTooltip => Loc.T(Paused ? "OrbitDrop (paused)"
        : AppSleep.Asleep ? $"OrbitDrop is sleeping ({AppSleep.Because})"
        : $"OrbitDrop · drag files and tap {TriggerKeyName}");

    /// <summary>
    /// Appearance › Christmas look switched (owner, 2026-12-03: "a pop up that appears when they turn it on or off"): a
    /// card by the pointer says what changed, with Restart now when the wheel and the icons still have the other look.
    /// </summary>
    private void TellChristmasLook(bool on)
    {
        if (_toasts is null || !Festive.InSeason(DateTime.Now)) return;
        bool needsRestart = Festive.StartedWith is bool started && started != on;
        string title = on ? "Christmas look on 🎄" : "Christmas look off";
        string detail = (on, needsRestart) switch
        {
            (true, true) => "Snow is falling in Settings. Restart OrbitDrop to dress the wheel, the cards and the icon too.",
            (true, false) => "Snow on the wheel, the cards and the icon again.",
            (false, true) => "The snow is gone from Settings. Restart OrbitDrop to take it off the wheel and the icon too.",
            _ => "The snow is gone. Turn it back on any time until January 2.",
        };
        if (needsRestart) _toasts.ShowAction(ToastKind.Success, title, detail, "Restart now", RestartApp, ScreenInfo.CursorPosition, TimeSpan.FromSeconds(10));
        else _toasts.ShowMessage(ToastKind.Success, title, detail, ScreenInfo.CursorPosition, TimeSpan.FromSeconds(5));
    }

    private void ApplyAppearance()
    {
        Festive.Enabled = _settings.ChristmasLook;
        ThemeManager.Current.Apply(_settings.Theme, _settings.UseWindowsAccent, _settings.ReduceMotion, _settings.GlassLook);
        _tray?.SetIcon(TrayIconBytes());
    }

    /// <summary>
    /// The tray icon's .ico: the snowy holly one in the Christmas season (Appearance › Christmas look), otherwise the
    /// usual one. Checked again at every appearance change and once a day (so it changes back by itself on January 3).
    /// </summary>
    private static byte[] TrayIconBytes()
    {
        string name = Festive.Active ? "orbitdrop-christmas.ico" : "orbitdrop.ico";
        using var s = GetResourceStream(new Uri($"pack://application:,,,/OrbitDrop.UI;component/Assets/{name}"))!.Stream;
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>
    /// Fewer drags by accident: Windows' own drag distance (every app) goes up to SafeDragPixels while it's on, and back
    /// to what it was when it's turned off. Changing it is Windows' documented, per-user setting (SPI_SETDRAGWIDTH/HEIGHT).
    /// </summary>
    private void ApplySafeDrag()
    {
        try
        {
            int now = GetSystemMetrics(SM_CXDRAG);
            if (_settings.SafeDrag)
            {
                if (now == AppSettings.SafeDragPixels) return;
                if (_settings.DragPixelsBefore == 0) { int was = now; Update(s => s.DragPixelsBefore = was); }
                SetDragPixels(AppSettings.SafeDragPixels);
                Log.Info($"Steady clicks: Windows' drag distance {now} → {AppSettings.SafeDragPixels} px");
            }
            else if (_settings.DragPixelsBefore > 0)
            {
                int back = _settings.DragPixelsBefore;
                SetDragPixels(back);
                Update(s => s.DragPixelsBefore = 0);
                Log.Info($"Steady clicks off: Windows' drag distance back to {back} px");
            }
        }
        catch (Exception ex) { Log.Warn($"Steady clicks: {ex.Message}"); }
    }

    private static void SetDragPixels(int px)
    {
        SystemParametersInfo(SPI_SETDRAGWIDTH, (uint)px, IntPtr.Zero, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        SystemParametersInfo(SPI_SETDRAGHEIGHT, (uint)px, IntPtr.Zero, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
    }

    private const int SM_CXDRAG = 68;
    private const uint SPI_SETDRAGWIDTH = 0x004C, SPI_SETDRAGHEIGHT = 0x004D, SPIF_UPDATEINIFILE = 0x01, SPIF_SENDCHANGE = 0x02;
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)] private static extern bool SystemParametersInfo(uint action, uint param, IntPtr value, uint winIni);

    private void ApplyInteractionSettings()
    {
        if (_detector is null) return;
        _detector.SetTriggerKey(_settings.TriggerKey == TriggerKey.Ctrl);
        _detector.SetExtendedDetection(_settings.ExtendedDragDetection);
        _detector.ExplorerOnly = _settings.WorkOnlyInExplorer;
    }

    private void ShowTrayMenu(OrbitDrop.Windows.Interop.Win32.POINT anchor) => new TrayFlyout(this).ShowAt(anchor);

    // ------------------------------------------------------------------ ITrayCommands

    public bool Paused
    {
        get => _paused;
        set
        {
            if (_detector is null) return;
            _paused = value;
            ApplyQuiet();
            Log.Info(value ? "Paused" : "Resumed");
        }
    }
    private bool _paused;

    /// <summary>Paused from the tray, or asleep because one of the person's chosen apps is in front (Settings › Keys).</summary>
    private bool Quiet => _paused || AppSleep.Asleep;

    /// <summary>
    /// May OrbitDrop show a card on its own right now (a tip, a reminder, a rating ask)? 1.0.3 (owner,
    /// 2026-12-04: "reduce the number of notifications… so we don't annoy our users"): never with Notifications off, and
    /// at most one a day across all of them. <paramref name="urgent"/> skips the once-a-day rule but never the switch. A yes counts as the day's card.
    /// </summary>
    private bool MayNudge(string what, bool urgent = false)
    {
        if (!_settings.Notifications) { Log.Info($"Notifications off: no {what}"); return false; }
        if (!urgent && _settings.LastNudge is { } last && DateTimeOffset.UtcNow - last < TimeSpan.FromHours(24)) { Log.Info($"Already a card today: no {what}"); return false; }
        // 1.0.4 (owner: "why does it open 2 windows?"): even an urgent one never follows another within 30 minutes.
        if (urgent && _settings.LastNudge is { } recent && DateTimeOffset.UtcNow - recent < TimeSpan.FromMinutes(30)) { Log.Info($"A card just showed: no {what} yet"); return false; }
        Update(s => s.LastNudge = DateTimeOffset.UtcNow);
        return true;
    }

    /// <summary>The drag wheel listens only while OrbitDrop is neither paused nor asleep; the tray says which.</summary>
    private void ApplyQuiet()
    {
        if (_detector is not null) _detector.Enabled = !Quiet;
        _tray?.SetTooltip(TrayTooltip);
    }

    /// <summary>"Sleep in these apps" (issue #11): the rules from Settings, read each time Windows changes the window in front.</summary>
    private IReadOnlyList<SleepRule> SleepRules() => _settings.SleepApps.Select(a => new SleepRule(a.Process, a.WhileOpen, a.Name)).ToArray();

    private void OnSleepChanged()
    {
        ApplyQuiet();
        Log.Info(AppSleep.Asleep ? $"Asleep: {AppSleep.Because} is in front or open (Settings › Keys › Sleep in these apps)" : "Awake again");
    }

    public string TriggerKeyName => _settings.TriggerKey == TriggerKey.Ctrl ? "Ctrl" : "Shift";

    public void OpenSettings(string? page = null) => OpenSettings(page, intro: false);

    /// <param name="intro">Play the short logo opening first (only when coming from "What's new").</param>
    public void OpenSettings(string? page, bool intro)
    {
        if (_settingsWindow is null)
        {
            _settingsVm = new SettingsViewModel(this);
            _settingsWindow = new SettingsWindow(_settingsVm);
            _settingsWindow.Closed += (_, _) => { _settingsWindow = null; _settingsVm = null; };
            _settingsWindow.Show();
            OnPointerMonitor(_settingsWindow, keepIfThere: false);
        }
        if (page is not null) _settingsWindow.ShowPage(page);
        if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
    }

    /// <summary>
    /// OrbitDrop was opened from Start (or its icon) while it was already running: its window comes to the front, with a
    /// small card saying it was already on, and how to use it without opening anything.
    /// </summary>
    private void OpenedAgain()
    {
        Log.Info("Opened again while running: bringing the window to the front");
        if (_onboarding is not null) { BringToFront(_onboarding); return; }
        OpenSettings();
        if (_settingsWindow is { } w) BringToFront(w);
        _toasts.ShowMessage(ToastKind.Info, "OrbitDrop is already running",
            $"It waits in the taskbar corner. Drag a file and tap {TriggerKeyName}, or press {KeyCombo.Display(_settings.WheelShortcut)}.", ScreenInfo.CursorPosition, TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// Centres a shown window on the monitor the pointer is on: with two screens, OrbitDrop opens where the person is
    /// looking, not always on the main one. A window already on that monitor stays where it is.
    /// </summary>
    internal static void OnPointerMonitor(Window window, bool keepIfThere = true)
    {
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
            if (window.WindowState != WindowState.Normal || !GetWindowRect(hwnd, out var r)) return;
            var target = ScreenInfo.MonitorAt(ScreenInfo.CursorPosition).WorkArea;
            var now = ScreenInfo.MonitorAt(new OrbitDrop.Windows.Interop.Win32.POINT((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2)).WorkArea;
            if (keepIfThere && now.Left == target.Left && now.Top == target.Top) return;
            int x = target.Left + Math.Max(0, (target.Width - r.Width) / 2), y = target.Top + Math.Max(0, (target.Height - r.Height) / 2);
            OrbitDrop.Windows.Interop.Win32.SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0,
                OrbitDrop.Windows.Interop.Win32.SWP_NOSIZE | OrbitDrop.Windows.Interop.Win32.SWP_NOZORDER | OrbitDrop.Windows.Interop.Win32.SWP_NOACTIVATE);
        }
        catch (Exception ex) { Log.Warn($"Couldn't move a window to the pointer's screen: {ex.Message}"); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out OrbitDrop.Windows.Interop.Win32.RECT rect);

    /// <summary>Brings one of OrbitDrop's windows to the front (restored if minimized, on top of the others, with the focus).</summary>
    private static void BringToFront(Window window)
    {
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Show();
        OnPointerMonitor(window);
        window.Topmost = true;
        window.Activate();
        var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero) OrbitDrop.Windows.Interop.Win32.SetForegroundWindow(hwnd);
        window.Topmost = false;
        window.Focus();
    }

    public void ShowOnboarding() => ShowOnboarding(firstRun: false);

    /// <summary>
    /// The guide. On the very first run, when it closes (finished or skipped), OrbitDrop's window opens with the welcome
    /// tour, once.
    /// </summary>
    private void ShowOnboarding(bool firstRun)
    {
        if (_onboarding is not null) { _onboarding.Activate(); return; }
        var assets = new GuideAssets(_registry);
        _onboarding = new OnboardingWindow(TriggerKeyName, assets, Path.Combine(_paths.LocalDirectory, "Guide"));
        bool offerStartup = firstRun && StoreLike && !_settings.StartupOffered && !LaunchAtStartup;
        _onboarding.OfferStartup = offerStartup;
        var guide = _onboarding;
        _onboarding.Completed += () =>
        {
            Update(s => s.OnboardingCompleted = true);
        };
        _onboarding.ShowResultRequested += path => _shell.Reveal([path]);
        void OnJob(IReadOnlyList<string> sources, IReadOnlyList<string> outputs) => _onboarding?.OnJobFinished(sources, outputs);
        if (_interaction is not null) _interaction.JobFinished += OnJob;
        _onboarding.Closed += (_, _) =>
        {
            if (_interaction is not null) _interaction.JobFinished -= OnJob;
            assets.Dispose();
            _onboarding = null;
        };
        _onboarding.Show();
        _onboarding.Activate();
    }

    void ISettingsHost.QuitApp() => Quit();

    public void Quit()
    {
        Log.Info("Exiting");
        Shutdown(0);
    }

    /// <summary>Closes OrbitDrop and opens it again (with its window), once this copy has let go of the single-instance lock.</summary>
    public void RestartApp()
    {
        Log.Info("Restarting (language or Christmas look change)");
        _restartOnExit = true;
        Shutdown(0);
    }

    private void StartAgain()
    {
        try
        {
            if (AppPackage.IsPackaged)
            {
                // The Store copy starts through its app id, so it runs as the packaged app.
                Process.Start(new ProcessStartInfo("explorer.exe", @"shell:AppsFolder\" + global::Windows.ApplicationModel.Package.Current.Id.FamilyName + "!OrbitDrop") { UseShellExecute = true });
                return;
            }
            var psi = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            if (_profileRoot is not null) { psi.ArgumentList.Add("--profile"); psi.ArgumentList.Add(_profileRoot); }
            Process.Start(psi);
        }
        catch (Exception ex) { Log.Error("Couldn't start OrbitDrop again", ex); }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _saveDebounce?.Stop();
        _sync?.Dispose();
        _updates?.Stop();
        if (_store is not null && _instance?.IsFirst == true) SaveNow();
        _hotkey?.Dispose();
        StopInputTools();
        StopInputTools(); // never leave the keyboard and mouse locked; Windows' hover setting back as it was
        _interaction?.Dispose();
        _detector?.Dispose();
        _tray?.Dispose();
        _systemTheme?.Dispose();
        _messages?.Dispose();
        _instance?.Dispose();
        if (_restartOnExit) StartAgain();
        Log.Shutdown();
        base.OnExit(e);
    }

    // ------------------------------------------------------------------ ISettingsHost

    AppSettings ISettingsHost.Settings => _settings;

    public void Update(Action<AppSettings> change)
    {
        var before = _settings.Clone();
        change(_settings);
        _settings.Normalize();

        if (before.Theme != _settings.Theme || before.UseWindowsAccent != _settings.UseWindowsAccent || before.ReduceMotion != _settings.ReduceMotion
            || before.GlassLook != _settings.GlassLook || before.ChristmasLook != _settings.ChristmasLook)
            ApplyAppearance();
        if (before.ChristmasLook != _settings.ChristmasLook) TellChristmasLook(_settings.ChristmasLook);
        if (before.KeyboardShortcut != _settings.KeyboardShortcut || before.WheelShortcut != _settings.WheelShortcut) ApplyHotkey();
        if (before.ScreenTextOn != _settings.ScreenTextOn || before.ScreenTextShortcut != _settings.ScreenTextShortcut) ApplyScreenText();
        if (before.InputLockOn != _settings.InputLockOn || before.InputLockShortcut != _settings.InputLockShortcut) ApplyInputLock();
        if (before.ResortAfterRename != _settings.ResortAfterRename) ApplyResort();
        if (before.FocusFollowsMouse != _settings.FocusFollowsMouse || before.FocusRaise != _settings.FocusRaise
            || before.FocusDelayMs != _settings.FocusDelayMs || before.MouseToNewWindows != _settings.MouseToNewWindows) ApplyFocusFollowsMouse();
        if (before.ContextMenu != _settings.ContextMenu) ApplyContextMenu();
        if (_explorerPaste is not null) _explorerPaste.Enabled = _settings.PasteAsFile;
        if (!before.SleepApps.Select(a => (a.Process, a.WhileOpen)).SequenceEqual(_settings.SleepApps.Select(a => (a.Process, a.WhileOpen)))) AppSleep.Evaluate();
        if (before.SafeDrag != _settings.SafeDrag) ApplySafeDrag();
        if (before.TriggerKey != _settings.TriggerKey || before.ExtendedDragDetection != _settings.ExtendedDragDetection || before.WorkOnlyInExplorer != _settings.WorkOnlyInExplorer)
        {
            ApplyInteractionSettings();
            _tray?.SetTooltip(TrayTooltip);
        }
        Log.Detailed = _settings.DetailedLogging;
        ScheduleSave();
    }

    public bool LaunchAtStartup
    {
        get { try { return StartupRegistration.IsEnabled; } catch { return false; } }
        set
        {
            try { StartupRegistration.Set(value); Log.Info($"Launch at sign-in {(value ? "on" : "off")}"); }
            catch (Exception ex) { Log.Error("Could not change startup registration", ex); }
        }
    }

    public bool AccentFallbackActive => ThemeManager.Current.AccentFallbackActive;

    public IEnumerable<(string Category, string Detail)> Capabilities => _registry.Providers.SelectMany(p => p.DescribeCapabilities());

    public string VersionText =>
        $"Version {Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev"}";

    public string SettingsPath => _paths.SettingsFile;
    public string LogsPath => _paths.LogsDirectory;

    public string? LicensePath
    {
        get
        {
            string p = Path.Combine(AppContext.BaseDirectory, "LICENSE.txt");
            return File.Exists(p) ? p : null;
        }
    }

    public void PreviewWheel() => _interaction?.Preview();

    public void OpenPath(string path)
    {
        try
        {
            if (Directory.Exists(path) || File.Exists(path))
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            else if (Path.GetDirectoryName(path) is { } dir && Directory.Exists(dir))
                Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Error($"Could not open {path}", ex); }
    }

    public void ResetSettings()
    {
        bool onboarded = _settings.OnboardingCompleted;
        _settings = new AppSettings { OnboardingCompleted = onboarded };
        ApplyAppearance();
        ApplyInteractionSettings();
        Log.Detailed = false;
        SaveNow();
        Log.Info("Settings reset to defaults");
    }

    // ------------------------------------------------------------------ Updates (Settings → About and the tray menu)

    public string UpdateStatusText
    {
        get
        {
            if (AppPackage.IsPackaged) return $"You have version {UpdateManager.Current}. The Microsoft Store keeps OrbitDrop up to date.";
            if (_updates is null) return "";
            string last = _settings.LastUpdateCheck is { } t ? $" · checked {Ago(t)}" : "";
            return _updates.State switch
            {
                UpdateState.Checking => "Checking GitHub for a newer version…",
                UpdateState.Ready when _updates.Available is { } r =>
                    $"OrbitDrop {r.Version} is downloaded and installs by itself the next time you're not using OrbitDrop.",
                UpdateState.Available or UpdateState.Downloading or UpdateState.Installing when _updates.Available is { } r =>
                    UpdateManager.IsInstalled ? $"OrbitDrop {r.Version} is available. Installing takes a few seconds and keeps your settings."
                                              : $"OrbitDrop {r.Version} is available. This is the portable copy, so download it from GitHub.",
                UpdateState.Failed => $"{_updates.Error}{last}",
                _ when _settings.LastUpdateCheck is null => $"You have version {UpdateManager.Current}. Not checked yet.",
                _ => $"You're up to date (version {UpdateManager.Current}){last}",
            };
        }
    }

    public string UpdateButtonText => AppPackage.IsPackaged ? "Open Store" : _updates?.State switch
    {
        UpdateState.Checking => "Checking…",
        UpdateState.Downloading => "Downloading…",
        UpdateState.Installing => "Installing…",
        UpdateState.Available => UpdateManager.IsInstalled ? "Install update" : "Download",
        UpdateState.Ready => "Install now",
        _ => "Check now",
    };

    public bool UpdateBusy => _updates?.State is UpdateState.Checking or UpdateState.Downloading or UpdateState.Installing;

    /// <summary>The Store version has no updater of its own: these open the Store's Downloads page.</summary>
    public bool StoreManagedUpdates => StoreLike;

    public void UpdateButtonClicked()
    {
        if (AppPackage.IsPackaged) { UpdateManager.OpenUrl("ms-windows-store://downloadsandupdates"); return; }
        if (_updates is null) return;
        if (_updates.State is UpdateState.Available or UpdateState.Ready) _ = _updates.InstallAsync();
        else _ = _updates.CheckAsync(manual: true);
    }

    private IReadOnlyList<OrbitDrop.UI.Settings.WheelCategory>? _wheelCatalog;
    public IReadOnlyList<OrbitDrop.UI.Settings.WheelCategory> WheelCatalog => _wheelCatalog ??= WheelCatalogBuilder.Build(_registry);

    public bool UpdateAvailable => _updates?.Available is not null;

    public string UpdateMenuText => _updates?.Available is { } r
        ? $"{(UpdateManager.IsInstalled ? "Install" : "Download")} OrbitDrop {r.Version}"
        : "Check for updates";

    public void UpdateMenuClicked() => UpdateButtonClicked();

    /// <summary>
    /// OrbitDrop is in use: the wheel is open, something is converting, or one of its windows (Settings, editor,
    /// guide, Float shelf, a picker…) is open. Automatic updates wait for none of these to be true.
    /// </summary>
    private bool IsInUse()
    {
        if (_interaction?.IsActive == true || (_jobs?.ActiveJobs ?? 0) > 0) return true;
        if (UserFocus.IsFullScreenBusy()) return true; // a game or a film: no update restart until it's over
        foreach (Window w in Windows)
            if (w.IsVisible && w is not ToastWindow && w is not RadialWheel) return true;
        return false;
    }

    private static string Ago(DateTimeOffset t)
    {
        var d = DateTimeOffset.UtcNow - t;
        if (d < TimeSpan.FromMinutes(1)) return "just now";
        if (d < TimeSpan.FromHours(1)) return $"{(int)d.TotalMinutes} min ago";
        if (d < TimeSpan.FromDays(1)) return $"{(int)d.TotalHours} h ago";
        return t.ToLocalTime().ToString("d MMM");
    }

    private void ScheduleSave()
    {
        _saveDebounce ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _saveDebounce.Tick -= OnSaveTick;
        _saveDebounce.Tick += OnSaveTick;
        _saveDebounce.Stop();
        _saveDebounce.Start();
    }

    private void OnSaveTick(object? sender, EventArgs e)
    {
        _saveDebounce?.Stop();
        SaveNow();
    }

    private void SaveNow()
    {
        try { _store.Save(_settings); WriteSync(); }
        catch (Exception ex) { Log.Error("Could not save settings", ex); }
    }
}
