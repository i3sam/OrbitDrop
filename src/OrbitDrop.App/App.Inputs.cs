using System.Windows;
using OrbitDrop.Core;
using OrbitDrop.Infrastructure;
using OrbitDrop.Tools;
using OrbitDrop.Windows.Interop;
using OrbitDrop.Windows.Shell;

namespace OrbitDrop.App;

/// <summary>The windows and pickers that collect choices for options that need them (see <see cref="InputBroker"/>).</summary>
public partial class App
{
    private void RegisterInputs()
    {
        _inputs.Register(ImageToolsProvider.EditId, AskSmallPhotoEditAsync);
        _inputs.Register(OrbitDrop.Tools.Metadata.MetadataProvider.InfoId, AskMetadataAsync);
        _inputs.Register(OrbitDrop.Conversion.Media.MediaFoundationProvider.TrimId, AskTrimAsync);
        _inputs.Register(ImageToolsProvider.ExactId, (op, files, _) => AskExactSizeAsync(files));
        _inputs.Register(FileUsersProvider.WhoId, (op, files, _) => ShowWhoIsUsingAsync(files)); // 1.0.5
        _inputs.Register(FileActionsProvider.CopyToPrefix + FileActionsProvider.ChooseSuffix, (op, files, _) => AskFolderAsync("Copy to", files));
        _inputs.Register(FileActionsProvider.MoveToPrefix + FileActionsProvider.ChooseSuffix, (op, files, _) => AskFolderAsync("Move to", files));
    }


    /// <summary>Before 1.0: the small photo editor; the edited full-resolution bitmap became the job's input.</summary>
    /// <summary>Info: the file's details (title, author, date taken…) in a window, to read or change.</summary>
    private async Task<(bool, object?)> AskMetadataAsync(OperationDescriptor op, FileSet files, Win32.POINT anchor)
    {
        var snapshot = await OrbitDrop.Tools.Metadata.FileProperties.ReadAsync(files[0]);
        var window = new OrbitDrop.UI.Metadata.MetadataWindow(snapshot);
        ShowInFront(window);
        var edit = await window.Result;
        return edit is { IsEmpty: false } ? (true, edit) : (false, null);
    }

    private async Task<(bool, object?)> AskSmallPhotoEditAsync(OperationDescriptor op, FileSet files, Win32.POINT anchor)
    {
        var image = OrbitDrop.Conversion.Imaging.WicImageCodec.Load(files[0]); // upright, BGRA32
        var editor = new OrbitDrop.UI.Editor.PhotoEditorWindow(image, Path.GetFileName(files[0]), _settings.ArrowHeadAtStart);
        ShowInFront(editor);
        var edited = await editor.Result;
        if (editor.ArrowHeadAtStart != _settings.ArrowHeadAtStart) Update(s => s.ArrowHeadAtStart = editor.ArrowHeadAtStart);
        return edited is null ? (false, null) : (true, edited);
    }









    /// <summary>1.0 · Resize › Exact size…: pixels and a KB range; the last numbers come back next time.</summary>
    private async Task<(bool, object?)> AskExactSizeAsync(FileSet files)
    {
        (int, int)? original = null;
        try { var (w, h) = OrbitDrop.Conversion.Imaging.SizeEstimate.Dimensions(files[0]); if (w > 0 && h > 0) original = (w, h); } catch { /* unreadable: no reference size */ }
        var window = new OrbitDrop.UI.Inputs.ExactSizeWindow(files.Count, original, ExactSize.Parse(_settings.LastExactSize));
        ShowInFront(window);
        var size = await window.Result;
        if (size is null) return (false, null);
        Update(s => s.LastExactSize = size.Save());
        return (true, size);
    }



    /// <summary>Opens the Trim window; the chosen range becomes the job's input.</summary>
    private async Task<(bool, object?)> AskTrimAsync(OperationDescriptor op, FileSet files, Win32.POINT anchor)
    {
        string file = files[0];
        var length = await OrbitDrop.Conversion.Media.MediaFoundationProvider.DurationAsync(file);
        var window = new OrbitDrop.UI.Trim.TrimWindow(file, length, OrbitDrop.Conversion.Media.MediaFoundationProvider.IsVideo(file));
        ShowInFront(window);
        var range = await window.Result;
        return range is null ? (false, null) : (true, range);
    }

    /// <summary>A folder picker in front of everything; the chosen folder becomes the job's input.</summary>
    private Task<(bool, object?)> AskFolderAsync(string verb, FileSet files)
    {
        // An invisible, activated owner makes the dialog open in front (OrbitDrop has no window of its own).
        var owner = new Window
        {
            Width = 0, Height = 0, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = true,
            AllowsTransparency = true, Opacity = 0, Topmost = true, WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        owner.Show();
        owner.Activate();
        try
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog
            {
                Title = files.Count == 1 ? $"{verb}: choose a folder for {Path.GetFileName(Path.TrimEndingDirectorySeparator(files[0]))}" : $"{verb}: choose a folder for {files.Count} items",
                InitialDirectory = _settings.RecentFolders.FirstOrDefault(Directory.Exists) ?? Path.GetDirectoryName(files[0]),
            };
            return Task.FromResult<(bool, object?)>(dialog.ShowDialog(owner) == true ? (true, dialog.FolderName) : (false, null));
        }
        finally { owner.Close(); }
    }

    // ------------------------------------------------------------------ Float shelf

    private OrbitDrop.UI.Shelf.ShelfWindow? _shelf;

    /// <summary>One shelf at a time: floating more files adds them to the open one.</summary>
    private void ShowShelf(IReadOnlyList<string> paths)
    {
        if (_shelf is null)
        {
            _shelf = new OrbitDrop.UI.Shelf.ShelfWindow();
            _shelf.Closed += (_, _) => _shelf = null;
        }
        _shelf.Add(paths);
        Log.Info($"Floated {paths.Count} item(s)");
    }

    // ------------------------------------------------------------------ keyboard flow

    /// <summary>The wheel's keyboard shortcut for people: "Ctrl + Alt + Space", or the user's own.</summary>
    private string ShortcutName => KeyCombo.Display(_settings.WheelShortcut);

    /// <summary>Claims (or releases) the wheel's keyboard shortcut (Ctrl+Alt+Space unless the user picked another).</summary>
    private void ApplyHotkey()
    {
        _hotkey?.Dispose();
        _hotkey = null;
        if (!_settings.KeyboardShortcut || _messages is null) { Log.Info("Keyboard shortcut off"); return; }
        if (!KeyCombo.TryParse(_settings.WheelShortcut, out uint modifiers, out uint key)) KeyCombo.TryParse(KeyCombo.DefaultWheel, out modifiers, out key);
        // KeyCombo's modifier bits are RegisterHotKey's own (MOD_ALT 1, MOD_CONTROL 2, MOD_SHIFT 4, MOD_WIN 8).
        _hotkey = Shortcuts.Claim(_messages, modifiers, key, OnHotkey);
        Log.Info(_hotkey.Registered ? $"Keyboard shortcut {_settings.WheelShortcut} ready" : $"{_settings.WheelShortcut} is taken by another app");
    }

    public bool KeyboardShortcutAvailable => _hotkey?.Registered ?? true;

    private bool _readingSelection;

    private async void OnHotkey()
    {
        if (Quiet || _readingSelection) return;
        if (_interaction?.CycleIfOpenFromKeyboard() == true) return; // pressed again: next mode
        IReadOnlyList<string>? pointed = null;
        if (_settings.PointAtFile)
        {
            _readingSelection = true;
            try { pointed = await PointedFilesAsync("Keyboard shortcut"); }
            finally { _readingSelection = false; }
            if (Quiet || _interaction?.IsActive == true) return; // something else opened meanwhile
        }
        IReadOnlyList<string> files = pointed ?? ExplorerSelection.FromForegroundWindow();
        if (pointed is null) Log.Info($"Keyboard shortcut: {ExplorerSelection.LastResult}");
        if (files.Count == 0 && ExplorerSelection.LastWasExplorerView && _messages is not null)
        {
            // Gallery, Home and other views that aren't a folder keep their selection to themselves: copy it.
            _readingSelection = true;
            bool likely = true;
            try
            {
                // Ctrl + C only copies files while the keyboard is on one. When it isn't, the copy is given a moment,
                // not a second.
                likely = await ExplorerPointer.KeyboardOnAnItemAsync() != false;
                files = await VsCodeSelection.ReadExplorerCopyAsync(_messages.Handle, likely);
            }
            catch (Exception ex) { Log.Warn($"Reading the File Explorer selection with Ctrl+C failed: {ex.Message}"); }
            finally { _readingSelection = false; }
            Log.Info($"Keyboard shortcut: File Explorer view without a folder (Gallery, Home…), copied {files.Count} item(s){(likely ? "" : " (the keyboard wasn't on a file: short wait)")}");
        }
        bool vsCode = files.Count == 0 && _messages is not null && VsCodeSelection.IsForeground(out _);
        if (vsCode)
        {
            _readingSelection = true;
            try { files = await VsCodeSelection.ReadAsync(_messages!.Handle); }
            catch (Exception ex) { Log.Warn($"Reading the VS Code selection failed: {ex.Message}"); }
            finally { _readingSelection = false; }
            Log.Info($"Keyboard shortcut in VS Code: {files.Count} item(s)");
        }
        if (files.Count == 0 && !vsCode && _settings.UseClipboard && FromClipboard(ExplorerSelection.LastFolder) is { } clip)
        {
            Log.Info($"Keyboard shortcut: nothing selected, using the clipboard ({clip.Files.Count} item(s))");
            _interaction?.OpenForSelection(clip.Files, clip.OutputFolder, clip.Label);
            return;
        }
        if (files.Count == 0)
        {
            // A quiet hint by the pointer, not a notification (0.9.2: "I REALLY hate the constant notifications").
            OrbitDrop.UI.Launcher.PointerHint.Show(vsCode ? "Select files in VS Code's Explorer first"
                : _settings.UseClipboard ? "Select files first (or copy an image)" : "Select files first");
            Log.Info("Keyboard shortcut: nothing selected (hint by the pointer)");
            return;
        }
        _interaction?.OpenForSelection(new FileSet(files));
    }

    /// <summary>
    /// "Use the file under the pointer" (Settings › Shortcuts): the file the pointer rests on in File Explorer or on the
    /// desktop is selected first, as a click would do (one of several selected files leaves them all selected), and
    /// that window's selection is what the key works on. Null when the setting is off or the pointer isn't on a file:
    /// the selection in the window in front is used, as always.
    /// </summary>
    private async Task<IReadOnlyList<string>?> PointedFilesAsync(string what)
    {
        if (!_settings.PointAtFile) return null;
        try
        {
            var pick = await ExplorerPointer.PickAsync();
            if (pick is null) { Log.Info($"{what}: {ExplorerPointer.LastResult}; using what's selected"); return null; }
            var files = ExplorerSelection.FromWindow(pick.Window);
            Log.Info($"{what}: {ExplorerPointer.LastResult} ({ExplorerSelection.LastResult})");
            // A view that isn't a folder (Gallery) only shares its selection through Ctrl + C, which goes to the window in front.
            if (files.Count == 0 && pick.Window != GetForegroundWindow()) return null;
            return files;
        }
        catch (Exception ex) { Log.Warn($"{what}: couldn't use the file under the pointer: {ex.Message}"); return null; }
    }

    /// <summary>"OrbitDrop" in File Explorer's right-click menu (Settings → Shortcuts): registered or removed to match.</summary>
    private void ApplyContextMenu()
    {
        if (_testProfile) { Log.Info("Right-click menu left as it is (test profile)"); return; }
        string version = $"{UpdateManager.Current.Major}.{UpdateManager.Current.Minor}.{UpdateManager.Current.Patch}";
        bool ok = ContextMenu.Apply(_settings.ContextMenu, AppPackage.IsPackaged, AppContext.BaseDirectory, version,
            Loc.Translated ? Loc.T("Lock with OrbitDrop") : null, Loc.Translated ? Loc.T("Edit with OrbitDrop") : null);
        Log.Info($"Right-click menu {(_settings.ContextMenu ? "on" : "off")}{(ok ? "" : " (couldn't update the registration)")}");
    }

    /// <summary>The right-click menu sent files (WM_COPYDATA, checked by <see cref="ContextMenu.TryReadFiles"/>): open the wheel for them.</summary>
    private bool OnShellMessage(int msg, IntPtr wParam, IntPtr lParam)
    {
        if (ContextMenu.TryReadFiles(msg, lParam, out int kind) is not { } files) return false;
        Log.Info($"Right-click menu: {files.Count} item(s)");
 if (files.Count > 0 && !Quiet) Dispatcher.BeginInvoke(() => _interaction?.OpenForSelection(new FileSet(files)));
        return true;
    }


    /// <summary>Puts a Copy to / Move to destination at the top of the recent folders.</summary>
    private void RememberFolder(string folder) =>
        Dispatcher.BeginInvoke(() => Update(s => s.RecentFolders = [folder, .. s.RecentFolders]));


    /// <summary>
    /// Shows a window centred on the screen and brings it forward. OrbitDrop runs in the background, so Windows
    /// may otherwise open it behind File Explorer.
    /// </summary>
    private static void ShowInFront(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.Show();
        OnPointerMonitor(window, keepIfThere: false); // on the screen the person is using
        window.Topmost = true;
        window.Activate();
        window.Topmost = false;
        Log.Info($"Opened {window.GetType().Name}");
    }
}
