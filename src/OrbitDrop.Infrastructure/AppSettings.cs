using OrbitDrop.Core;

namespace OrbitDrop.Infrastructure;

public enum AppTheme { System, Light, Dark }
public enum WheelSize { Compact, Standard, Large, Small } // 1.0.1: Small
public enum TriggerKey { Shift, Ctrl }

/// <summary>
/// User preferences. Every property here is wired to real behaviour; nothing is decorative.
/// Bump <see cref="CurrentSchemaVersion"/> and extend <see cref="SettingsStore"/> migration when the shape changes.
/// </summary>
public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 1;
    public const int MaxRecentFolders = 4;
    public const int MaxLastUsed = 200;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    // General
    public bool ShowCompletionNotifications { get; set; } = true;
    /// <summary>
    /// 1.0.3 (owner, 2026-12-04: "a way to disable notifications for good"): off means OrbitDrop never shows a card on its
    /// own (tips, reminders, rating cards, update news), and a
    /// finished task's card goes away at once. Only problems still show, so a failed task is never silent.
    /// </summary>
    public bool Notifications { get; set; } = true;
    /// <summary>1.0.3: when OrbitDrop last showed a card on its own, so it's at most one a day (see App.MayNudge).</summary>
    public DateTimeOffset? LastNudge { get; set; }
    public bool RevealWhenDone { get; set; }
    public bool OnboardingCompleted { get; set; }

    // Appearance
    public AppTheme Theme { get; set; } = AppTheme.System;
    /// <summary>"auto" (Windows' display language), "en" or "ar". Takes effect when OrbitDrop starts.</summary>
    public string Language { get; set; } = "auto";
    public bool UseWindowsAccent { get; set; }
    public WheelSize WheelSize { get; set; } = WheelSize.Standard;
    public bool ReduceMotion { get; set; }
    /// <summary>1.0: Settings and OrbitDrop's windows use Windows 11's frosted glass (Appearance › Glass look).</summary>
    public bool GlassLook { get; set; } = true;
    /// <summary>The Christmas look (snowy icon, snow on the wheel and cards), December 1 to January 2. On by default.</summary>
    public bool ChristmasLook { get; set; } = true;

    // Shortcuts
    public TriggerKey TriggerKey { get; set; } = TriggerKey.Shift;
    /// <summary>A keyboard shortcut (<see cref="WheelShortcut"/>) opens the wheel for the files selected in File Explorer.</summary>
    public bool KeyboardShortcut { get; set; } = true;
    /// <summary>That shortcut, like "Ctrl+Alt+Space" (see <see cref="KeyCombo"/>).</summary>
    public string WheelShortcut { get; set; } = KeyCombo.DefaultWheel;
    /// <summary>Letting go of a drag in the wheel's centre keeps the wheel open, to choose with clicks instead of holding.</summary>
    public bool KeepOpenOnCentre { get; set; }
    /// <summary>
    /// The wheel's key (and your own shortcuts) work on the file under the pointer in File Explorer or on the desktop,
    /// without clicking it first: it gets selected, as a click would. Off: only on what's already selected.
    /// </summary>
    public bool PointAtFile { get; set; }
    /// <summary>1.0.1 (a user: "wanting to use Shift and hover"): with <see cref="PointAtFile"/> on, a quick tap of Shift opens the file's wheel.</summary>
    /// <summary>Ctrl+Alt+Space with nothing selected opens the wheel for what's on the clipboard: copied files or an image.</summary>
    public bool UseClipboard { get; set; } = true;
    /// <summary>Ctrl + V in File Explorer with a copied picture or text (no files) saves it there as a file (0.9.2).</summary>
    public bool PasteAsFile { get; set; } = true;
    /// <summary>"OrbitDrop" in File Explorer's right-click menu.</summary>
    public bool ContextMenu { get; set; } = true;

    /// <summary>1.0 · After a rename in File Explorer, the folder is refreshed so the file moves to its place in the sort order. Off until switched on.</summary>
    public bool ResortAfterRename { get; set; }

    // Wheel extras: off by default, so the wheel stays exactly as people know it unless they choose otherwise.
    /// <summary>The option last used for a kind of file moves to the top of its wheel.</summary>
    public bool LastUsedFirst { get; set; }
    /// <summary>Hovering a format or compress option shows the estimated result size.</summary>
    public bool ShowSizeEstimates { get; set; }
    /// <summary>The last option used, per wheel mode and kind of file ("Convert|.png" → "convert.image.webp").</summary>
    public Dictionary<string, string> LastUsed { get; set; } = [];

    // Results
    /// <summary>An Undo button on the "done" card: moves what was just made to the Recycle Bin.</summary>
    public bool OfferUndo { get; set; } = true;

    // Photo editor
    /// <summary>New arrows get their head where the drag starts, not where it ends (remembered from the editor).</summary>
    public bool ArrowHeadAtStart { get; set; }

    // Conversions
    public OutputLocation OutputLocation { get; set; } = OutputLocation.BesideOriginal;
    public string? OutputFolder { get; set; }
    public int JpegQuality { get; set; } = 92;

    /// <summary>Only drags that start in File Explorer or on the desktop open the wheel (off: any app's file drags do).</summary>
    public bool WorkOnlyInExplorer { get; set; }

    /// <summary>
    /// 1.0 · Fewer drags by accident (a user, 2026-11-25: a slightly wobbly click kept dragging, and so copying, files in
    /// File Explorer, even with OrbitDrop closed: "extend the drag acceptance area"). Windows starts a drag after the
    /// pointer moves 4 pixels with the button down; on, that becomes <see cref="SafeDragPixels"/>, for every app.
    /// </summary>
    public bool SafeDrag { get; set; }
    public const int SafeDragPixels = 14;
    /// <summary>What Windows used before Fewer drags by accident was turned on (0: never changed), to put it back.</summary>
    public int DragPixelsBefore { get; set; }

    // Advanced
    public bool ExtendedDragDetection { get; set; }
    public bool DetailedLogging { get; set; }

    // Updates: one anonymous request to GitHub Releases at most once a day, only while this is on.
    public bool CheckForUpdates { get; set; } = true;
    public DateTimeOffset? LastUpdateCheck { get; set; }
    /// <summary>Download and install updates without asking, at a moment OrbitDrop isn't in use.</summary>
    public bool AutoInstallUpdates { get; set; } = true;

    // Wheel: options and groups the user turned off (see WheelFilter).
    public string[] HiddenOptions { get; set; } = [];
    /// <summary>Slice order the user arranged (see WheelOrder); empty means the default order.</summary>
    public string[] OptionOrder { get; set; } = [];

    /// <summary>1.0 · Resize › Exact size…: the last numbers ("200|230|crop|35|49"; empty parts were left out).</summary>
    public string LastExactSize { get; set; } = "";

    // Actions: the last few folders used with Copy to / Move to (most recent first).
    public string[] RecentFolders { get; set; } = [];

    // Rating: jobs that produced a result, and whether OrbitDrop has asked for a rating (it asks once, ever).
    public int SuccessfulJobs { get; set; }
    public bool RatingAsked { get; set; }

    /// <summary>The Discord invite was opened from OrbitDrop (anywhere): no more invitations.</summary>
    public bool CommunityJoined { get; set; }
    /// <summary>The "Join our community" card in Settings › General was closed with its X.</summary>
    public bool CommunityCardClosed { get; set; }

    /// <summary>"Start with Windows" was offered (on the guide's last step, or in a card after it), once.</summary>
    public bool StartupOffered { get; set; }

    /// <summary>1.0 · Settings pages whose "new" dot has been seen ("PeekPage@1.0"): the dot goes once the page was opened.</summary>
    public string[] SeenNew { get; set; } = [];

    /// <summary>
    /// 1.0 · Text from the screen (a user, 2026-11-27: "select an area on the screen and OCR it, and translate if
    /// necessary", for comics, pictures and videos): one key, draw a box, and the words in it are ready to copy or
    /// translate. Free. Off until switched on, so the key stays free for other apps.
    /// </summary>
    public bool ScreenTextOn { get; set; }
    public const string DefaultScreenTextShortcut = "Ctrl+Alt+O";
    public string ScreenTextShortcut { get; set; } = DefaultScreenTextShortcut;

    /// <summary>
    /// Apps OrbitDrop sleeps in (Settings › Keys, free; GitHub issue #11): while one is in front (or open), no OrbitDrop
    /// key, mouse button, wheel, snippet or corner reacts, and its keys are handed back to that app.
    /// </summary>
    public SleepApp[] SleepApps { get; set; } = [];

    /// <summary>0.9.6 · Input lock (Settings › Keys, free): its key locks the keyboard and the mouse; the same key unlocks.</summary>
    public bool InputLockOn { get; set; }

    public const string DefaultInputLockShortcut = "Ctrl+Alt+L";
    public string InputLockShortcut { get; set; } = DefaultInputLockShortcut;

    /// <summary>Input lock locks the mouse too (off: only the keyboard, so a film can still be paused with the mouse).</summary>
    public bool InputLockMouse { get; set; } = true;

    /// <summary>0.9.6 · Focus follows the mouse (Settings › Keys, free): the window under the pointer becomes the active one.</summary>
    public bool FocusFollowsMouse { get; set; }

    /// <summary>The window under the pointer also comes to the front (off: it's active but stays where it is).</summary>
    public bool FocusRaise { get; set; } = true;

    /// <summary>How long the pointer rests on a window before it becomes active, in milliseconds.</summary>
    public int FocusDelayMs { get; set; } = 150;

    /// <summary>With focus following the mouse: the pointer moves onto a window that just opened, so it keeps the focus.</summary>
    public bool MouseToNewWindows { get; set; } = true;

    /// <summary>"What's new" opens after an update (Settings › Advanced). Off: the update only says so in a small card.</summary>
    public bool ShowWhatsNew { get; set; } = true;

    /// <summary>The folder this PC syncs its shared settings with (see SettingsSync); null: not syncing. Stays on this PC.</summary>
    public string? SyncFolder { get; set; }

    /// <summary>The OrbitDrop version that last ran on this PC, so settings are backed up once after each update.</summary>
    public string LastRunVersion { get; set; } = "";

    /// <summary>Settings opened from search, newest first (shown when the search box is empty). Kept on this PC.</summary>
    public string[] RecentSettings { get; set; } = [];

    public AppSettings Clone()
    {
        var copy = (AppSettings)MemberwiseClone();
        copy.LastUsed = new Dictionary<string, string>(LastUsed, StringComparer.Ordinal);
        copy.SleepApps = SleepApps.Select(a => a.Clone()).ToArray();
        return copy;
    }

    /// <summary>
    /// Groups that no longer exist (0.5.4 folded Copy path into Actions › Open and Search the web into Actions › Share):
    /// a hidden old group stays hidden as its options.
    /// </summary>
    private static readonly Dictionary<string, string[]> RetiredGroups = new(StringComparer.Ordinal)
    {
        ["group:actions.copy"] = ["action.copy-path", "action.copy-name"],
        ["group:image.search"] = ["action.image-search.google", "action.image-search.bing", "action.image-search.tineye"],
    };

    /// <summary>Clamps values that may have been hand-edited into an invalid range.</summary>
    public void Normalize()
    {
        JpegQuality = Math.Clamp(JpegQuality, 50, 100);
        if (!Enum.IsDefined(Theme)) Theme = AppTheme.System;
        if (Language != "auto") Language = OrbitDrop.Core.Loc.Known(Language) ?? "auto";
        if (!Enum.IsDefined(WheelSize)) WheelSize = WheelSize.Standard;
        if (!Enum.IsDefined(TriggerKey)) TriggerKey = TriggerKey.Shift;
        WheelShortcut = KeyCombo.Normalize(WheelShortcut) ?? KeyCombo.DefaultWheel;
        if (OutputLocation == OutputLocation.Folder && string.IsNullOrWhiteSpace(OutputFolder))
            OutputLocation = OutputLocation.BesideOriginal;
        HiddenOptions = (HiddenOptions ?? []).SelectMany(k => RetiredGroups.TryGetValue(k ?? "", out var members) ? members : [k])
            .Where(k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.Ordinal).ToArray();
        OptionOrder = (OptionOrder ?? []).Where(k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.Ordinal).ToArray();
        LastUsed = (LastUsed ?? []).Where(p => !string.IsNullOrWhiteSpace(p.Key) && !string.IsNullOrWhiteSpace(p.Value))
            .Take(MaxLastUsed).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        RecentFolders = (RecentFolders ?? []).Where(f => !string.IsNullOrWhiteSpace(f)).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxRecentFolders).ToArray();
        // "" is a key turned off in Settings: that wheel then opens only from the OrbitDrop wheel's key, pressed again.
        ScreenTextShortcut = KeyCombo.Normalize(ScreenTextShortcut) ?? DefaultScreenTextShortcut;
        InputLockShortcut = KeyCombo.Normalize(InputLockShortcut) ?? DefaultInputLockShortcut;
        FocusDelayMs = Math.Clamp(FocusDelayMs, 0, 1000);
        SleepApps = SleepApp.Clean(SleepApps);
        LastRunVersion ??= "";
        RecentSettings = (RecentSettings ?? []).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.Ordinal).Take(6).ToArray();
        SyncFolder = string.IsNullOrWhiteSpace(SyncFolder) ? null : SyncFolder.Trim();
    }
}
