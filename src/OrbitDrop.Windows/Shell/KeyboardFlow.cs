using System.Runtime.InteropServices;
using System.Text;

namespace OrbitDrop.Windows.Shell;

/// <summary>A system-wide shortcut, a key combination or a mouse button. Disposing lets it go.</summary>
public interface IShortcut : IDisposable
{
    /// <summary>False when another app already owns the combination.</summary>
    bool Registered { get; }
    uint Modifiers { get; }
    uint Key { get; }
}

public static class Shortcuts
{
    /// <summary>A key combination (RegisterHotKey) or a mouse button (<see cref="MouseShortcut"/>), by its virtual key.</summary>
    public static IShortcut Claim(MessageWindow window, uint modifiers, uint key, Action pressed) =>
        key is 0x04 or 0x05 or 0x06 ? new MouseShortcut(modifiers, key, pressed) : new GlobalHotkey(window, modifiers, key, pressed);
}

/// <summary>A system-wide shortcut registered on the message window (RegisterHotKey). Disposing unregisters it.</summary>
public sealed class GlobalHotkey : IShortcut
{
    public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000;
    public const uint VK_SPACE = 0x20;
    private const int WM_HOTKEY = 0x0312;
    private static int _nextId = 0x0D10;

    private readonly MessageWindow _window;
    private readonly int _id = Interlocked.Increment(ref _nextId);
    private readonly Action _pressed;
    /// <summary>Windows holds the key for us right now (false while asleep in one of the person's chosen apps).</summary>
    private bool _held;

    public GlobalHotkey(MessageWindow window, uint modifiers, uint key, Action pressed)
    {
        _window = window;
        _pressed = pressed;
        Modifiers = modifiers;
        Key = key;
        Registered = _held = RegisterHotKey(window.Handle, _id, modifiers | MOD_NOREPEAT, key);
        if (!Registered) return;
        window.Message += OnMessage;
        AppSleep.Changed += OnSleepChanged;
        if (AppSleep.Asleep) OnSleepChanged();
    }

    /// <summary>
    /// Asleep in one of the chosen apps (issue #11): the key goes back to Windows, so that app gets it (a key held with
    /// RegisterHotKey reaches nobody else). Awake again: it's taken back. Runs on the UI thread, like the registration.
    /// </summary>
    private void OnSleepChanged()
    {
        if (AppSleep.Asleep && _held) { UnregisterHotKey(_window.Handle, _id); _held = false; }
        else if (!AppSleep.Asleep && !_held) _held = RegisterHotKey(_window.Handle, _id, Modifiers | MOD_NOREPEAT, Key);
    }

    public uint Modifiers { get; }
    public uint Key { get; }

    /// <summary>False when another app already owns the combination.</summary>
    public bool Registered { get; }

    private bool OnMessage(int msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg != WM_HOTKEY || wParam.ToInt32() != _id) return false;
        if (!AppSleep.Asleep) _pressed();
        return true;
    }

    public void Dispose()
    {
        if (!Registered) return;
        _window.Message -= OnMessage;
        AppSleep.Changed -= OnSleepChanged;
        if (_held) { UnregisterHotKey(_window.Handle, _id); _held = false; }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}

/// <summary>
/// The files selected in the foreground File Explorer window or on the desktop, via the Shell automation objects
/// (Shell.Application). Must run on an STA thread. Returns an empty list when nothing usable is selected.
/// </summary>
public static class ExplorerSelection
{
    /// <summary>What happened, for the log: which window, which tab, how many items.</summary>
    public static string LastResult { get; private set; } = "";

    /// <summary>The folder open in that File Explorer tab (or the desktop), when there was one: where new files belong.</summary>
    public static string? LastFolder { get; private set; }

    /// <summary>
    /// The foreground was a File Explorer view that isn't a folder on disk (Gallery, Home, This PC…), where Shell
    /// automation may not see the selection: worth asking with Ctrl+C (<see cref="VsCodeSelection.ReadExplorerCopyAsync"/>).
    /// </summary>
    public static bool LastWasExplorerView { get; private set; }

    public static IReadOnlyList<string> FromForegroundWindow() => FromWindow(GetForegroundWindow());

    /// <summary>
    /// The files selected in <paramref name="foreground"/>: a File Explorer window (its tab in front) or the desktop.
    /// It needn't be the window in front ("Use the file under the pointer" works on the window under the pointer).
    /// </summary>
    public static IReadOnlyList<string> FromWindow(IntPtr foreground)
    {
        LastFolder = null;
        LastWasExplorerView = false;
        string cls = ClassOf(foreground);
        if (cls is not ("Progman" or "WorkerW" or "CabinetWClass")) { LastResult = $"foreground is {cls}, not File Explorer"; return []; }
        LastWasExplorerView = cls == "CabinetWClass";

        // Explorer can briefly refuse automation calls while it's busy (RPC_E_CALL_REJECTED and the like): retry.
        for (int attempt = 1; ; attempt++)
        {
            try { return Read(foreground, cls); }
            catch (Exception ex) when (attempt < 4)
            {
                LastResult = $"attempt {attempt} failed: {ex.Message}";
                Thread.Sleep(60 * attempt);
            }
            catch (Exception ex) { LastResult = $"failed: {ex.Message}"; return []; }
        }
    }

    /// <summary>The Shell's own handle on a File Explorer window (its tab in front) or on the desktop; null when it has none.</summary>
    private static dynamic? ViewOf(IntPtr foreground, string cls, out int tabs)
    {
        tabs = 0;
        var type = Type.GetTypeFromProgID("Shell.Application");
        if (type is null) return null;
        dynamic shell = Activator.CreateInstance(type)!;
        if (cls is "Progman" or "WorkerW")
        {
            // The desktop is a shell view too: SWC_DESKTOP (8) with SWFO_NEEDDISPATCH (1).
            object location = 0, root = Type.Missing;
            return shell.Windows().FindWindowSW(ref location, ref root, 8, out int _, 1);
        }
        // Windows 11 tabs share one top-level window. The active tab is the topmost ShellTabWindowClass child;
        // each tab's browser reports its own tab window, so match on that (the title is only a fallback).
        IntPtr activeTab = FindWindowEx(foreground, IntPtr.Zero, "ShellTabWindowClass", null);
        var matches = new List<dynamic>();
        foreach (dynamic w in shell.Windows())
        {
            try { if (new IntPtr((long)w.HWND) == foreground) matches.Add(w); } catch { /* not an Explorer view */ }
        }
        tabs = matches.Count;
        dynamic? view = matches.FirstOrDefault(m => activeTab != IntPtr.Zero && TabWindowOf((object)m) == activeTab);
        if (view is null && matches.Count > 0)
        {
            string title = TitleOf(foreground);
            view = matches.FirstOrDefault(m => title.StartsWith((string)m.LocationName, StringComparison.OrdinalIgnoreCase)) ?? matches[0];
        }
        return view;
    }

    /// <summary>
    /// Selects the file in row <paramref name="index"/> of the list in <paramref name="window"/> (File Explorer or the
    /// desktop), as a click would: it becomes the only selection, with the keyboard on it. The rows are numbered as the
    /// list shows them, which is how UI Automation names them ("Use the file under the pointer" finds the row that way).
    /// Only when the file in that row really is called <paramref name="name"/>: if the two don't agree (another kind of
    /// view, a list that just changed), nothing is touched and it says no. Must run on an STA thread.
    /// </summary>
    public static bool SelectAt(IntPtr window, int index, string name)
    {
        string cls = ClassOf(window);
        if (cls is not ("Progman" or "WorkerW" or "CabinetWClass")) return false;
        IntPtr pidl = IntPtr.Zero, folder = IntPtr.Zero;
        try
        {
            object? browser = ViewOf(window, cls, out _);
            if (browser is not IServiceProvider sp) { LastResult = "no Explorer view found"; return false; }
            Guid service = SID_STopLevelBrowser, iid = IID_IShellBrowser;
            if (sp.QueryService(ref service, ref iid, out IntPtr unknown) != 0 || unknown == IntPtr.Zero) { LastResult = "the view has no browser"; return false; }
            IShellBrowser shellBrowser;
            try { shellBrowser = (IShellBrowser)Marshal.GetObjectForIUnknown(unknown); }
            finally { Marshal.Release(unknown); }
            if (shellBrowser.QueryActiveShellView(out object active) != 0 || active is not IFolderView list) { LastResult = "this view isn't a list of files"; return false; }
            if (list.ItemCount(SVGIO_ALLVIEW, out int count) != 0 || index < 0 || index >= count) { LastResult = "no such row in the list"; return false; }
            Guid shellFolder = IID_IShellFolder, shellItem = IID_IShellItem;
            if (list.Item(index, out pidl) != 0 || pidl == IntPtr.Zero || list.GetFolder(ref shellFolder, out folder) != 0 || folder == IntPtr.Zero
                || SHCreateItemWithParent(IntPtr.Zero, folder, pidl, ref shellItem, out IShellItem item) != 0)
            { LastResult = "couldn't read the file in that row"; return false; }
            // The name as the list shows it (with or without its extension, as the person has it set).
            if (!string.Equals(NameOf(item, SIGDN_PARENTRELATIVE), name, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(NameOf(item, SIGDN_NORMALDISPLAY), name, StringComparison.OrdinalIgnoreCase))
            { LastResult = "the row under the pointer isn't the file the Shell has there"; return false; }
            if (list.SelectItem(index, SVSI_SELECT | SVSI_DESELECTOTHERS | SVSI_FOCUSED) != 0) { LastResult = "File Explorer didn't select it"; return false; }
            LastResult = "selected the file under the pointer";
            return true;
        }
        catch (Exception ex) { LastResult = $"couldn't select the file under the pointer: {ex.Message}"; return false; }
        finally
        {
            if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
            if (folder != IntPtr.Zero) Marshal.Release(folder);
        }

        static string? NameOf(IShellItem item, uint form)
        {
            if (item.GetDisplayName(form, out IntPtr text) != 0 || text == IntPtr.Zero) return null;
            try { return Marshal.PtrToStringUni(text); }
            finally { Marshal.FreeCoTaskMem(text); }
        }
    }

    /// <summary>
    /// 1.0 · "Re-sort the folder after a rename" (a user: "I've always wanted my renamed items to move to the proper
    /// position after renaming them"): the name of the file with the keyboard on it in <paramref name="window"/>'s list,
    /// or null. Read just before the refresh, so the same file can be selected again after it. STA thread.
    /// </summary>
    public static string? FocusedName(IntPtr window)
    {
        try
        {
            if (ListOf(window) is not { } list || list.GetFocusedItem(out int index) != 0 || index < 0) return null;
            return NameAt(list, index);
        }
        catch { return null; }
    }

    /// <summary>
    /// Refreshes the list in one File Explorer window (as F5 does, without pressing it), so a renamed file moves to where
    /// the folder's sort order puts it. Nothing else is touched. STA thread.
    /// </summary>
    public static bool RefreshList(IntPtr window)
    {
        try
        {
            if (ActiveView(window) is not IShellView view) { LastResult = "no Explorer view to refresh"; return false; }
            return view.Refresh() == 0;
        }
        catch (Exception ex) { LastResult = $"couldn't refresh: {ex.Message}"; return false; }
    }

    /// <summary>Selects the file called <paramref name="name"/> again after a refresh and scrolls it into view. STA thread.</summary>
    public static bool Reselect(IntPtr window, string name)
    {
        try
        {
            if (ListOf(window) is not { } list || list.ItemCount(SVGIO_ALLVIEW, out int count) != 0) return false;
            for (int i = 0; i < count; i++)
                if (string.Equals(NameAt(list, i), name, StringComparison.OrdinalIgnoreCase))
                    return list.SelectItem(i, SVSI_SELECT | SVSI_DESELECTOTHERS | SVSI_FOCUSED | SVSI_ENSUREVISIBLE) == 0;
        }
        catch { /* the list changed under us: leave it */ }
        return false;
    }

    private static object? ActiveView(IntPtr window)
    {
        string cls = ClassOf(window);
        if (cls != "CabinetWClass") return null;
        object? browser = ViewOf(window, cls, out _);
        if (browser is not IServiceProvider sp) return null;
        Guid service = SID_STopLevelBrowser, iid = IID_IShellBrowser;
        if (sp.QueryService(ref service, ref iid, out IntPtr unknown) != 0 || unknown == IntPtr.Zero) return null;
        IShellBrowser shellBrowser;
        try { shellBrowser = (IShellBrowser)Marshal.GetObjectForIUnknown(unknown); }
        finally { Marshal.Release(unknown); }
        return shellBrowser.QueryActiveShellView(out object active) == 0 ? active : null;
    }

    private static IFolderView? ListOf(IntPtr window) => ActiveView(window) as IFolderView;

    private static string? NameAt(IFolderView list, int index)
    {
        IntPtr pidl = IntPtr.Zero, folder = IntPtr.Zero;
        try
        {
            Guid shellFolder = IID_IShellFolder, shellItem = IID_IShellItem;
            if (list.Item(index, out pidl) != 0 || pidl == IntPtr.Zero || list.GetFolder(ref shellFolder, out folder) != 0 || folder == IntPtr.Zero
                || SHCreateItemWithParent(IntPtr.Zero, folder, pidl, ref shellItem, out IShellItem item) != 0) return null;
            if (item.GetDisplayName(SIGDN_PARENTRELATIVE, out IntPtr text) != 0 || text == IntPtr.Zero) return null;
            try { return Marshal.PtrToStringUni(text); }
            finally { Marshal.FreeCoTaskMem(text); }
        }
        finally
        {
            if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
            if (folder != IntPtr.Zero) Marshal.Release(folder);
        }
    }

    /// <summary>Only <c>Refresh</c> is used; the methods before it keep its place in the interface.</summary>
    [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellView
    {
        [PreserveSig] int GetWindow(out IntPtr hwnd);
        [PreserveSig] int ContextSensitiveHelp(int enter);
        [PreserveSig] int TranslateAccelerator(IntPtr msg);
        [PreserveSig] int EnableModeless(int enable);
        [PreserveSig] int UIActivate(uint state);
        [PreserveSig] int Refresh();
    }

    private const uint SVGIO_ALLVIEW = 2, SVSI_SELECT = 0x1, SVSI_DESELECTOTHERS = 0x4, SVSI_ENSUREVISIBLE = 0x8, SVSI_FOCUSED = 0x10;
    private const uint SIGDN_NORMALDISPLAY = 0, SIGDN_PARENTRELATIVE = 0x80080001;
    private static readonly Guid IID_IShellFolder = new("000214E6-0000-0000-C000-000000000046");
    private static readonly Guid IID_IShellItem = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");

    /// <summary>Only <c>QueryActiveShellView</c> is used; the methods before it keep its place in the interface.</summary>
    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        [PreserveSig] int GetWindow(out IntPtr hwnd);
        [PreserveSig] int ContextSensitiveHelp(int enter);
        [PreserveSig] int InsertMenusSB(IntPtr shared, IntPtr widths);
        [PreserveSig] int SetMenuSB(IntPtr shared, IntPtr oleMenu, IntPtr active);
        [PreserveSig] int RemoveMenusSB(IntPtr shared);
        [PreserveSig] int SetStatusTextSB(IntPtr text);
        [PreserveSig] int EnableModelessSB(int enable);
        [PreserveSig] int TranslateAcceleratorSB(IntPtr msg, ushort id);
        [PreserveSig] int BrowseObject(IntPtr pidl, uint flags);
        [PreserveSig] int GetViewStateStream(uint mode, out IntPtr stream);
        [PreserveSig] int GetControlWindow(uint id, out IntPtr hwnd);
        [PreserveSig] int SendControlMsg(uint id, uint msg, IntPtr wParam, IntPtr lParam, out IntPtr result);
        [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object view);
    }

    /// <summary>A folder's list of files as it is on screen: its rows by number, and selecting one.</summary>
    [ComImport, Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFolderView
    {
        [PreserveSig] int GetCurrentViewMode(out uint mode);
        [PreserveSig] int SetCurrentViewMode(uint mode);
        [PreserveSig] int GetFolder(ref Guid riid, out IntPtr folder);
        [PreserveSig] int Item(int index, out IntPtr pidl);
        [PreserveSig] int ItemCount(uint flags, out int count);
        [PreserveSig] int Items(uint flags, ref Guid riid, out IntPtr items);
        [PreserveSig] int GetSelectionMarkedItem(out int index);
        [PreserveSig] int GetFocusedItem(out int index);
        [PreserveSig] int GetItemPosition(IntPtr pidl, IntPtr point);
        [PreserveSig] int GetSpacing(IntPtr point);
        [PreserveSig] int GetDefaultSpacing(IntPtr point);
        [PreserveSig] int GetAutoArrange();
        [PreserveSig] int SelectItem(int index, uint flags);
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig] int BindToHandler(IntPtr context, ref Guid handler, ref Guid riid, out IntPtr result);
        [PreserveSig] int GetParent(out IntPtr parent);
        [PreserveSig] int GetDisplayName(uint form, out IntPtr name);
    }

    [DllImport("shell32.dll")]
    private static extern int SHCreateItemWithParent(IntPtr parentPidl, IntPtr parentFolder, IntPtr pidl, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

    private static IReadOnlyList<string> Read(IntPtr foreground, string cls)
    {
        LastResult = "";
        dynamic? view = ViewOf(foreground, cls, out int tabs);
        if (cls == "CabinetWClass") LastResult = $"{tabs} tab(s)";
        if (view is null) { LastResult = "no Explorer view found"; return []; }

        try { string? folder = view.Document.Folder.Self.Path; if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) LastFolder = folder; } catch { /* a virtual folder (This PC, a ZIP …) */ }
        if (LastFolder is not null) LastWasExplorerView = false; // a real folder: its selection is complete
        var paths = new List<string>();
        foreach (dynamic item in view.Document.SelectedItems())
        {
            string? path = item.Path;
            if (!string.IsNullOrEmpty(path) && (File.Exists(path) || Directory.Exists(path))) paths.Add(path);
        }
        LastResult = $"{(cls == "CabinetWClass" ? "File Explorer" : "desktop")}: {paths.Count} selected ({LastResult})";
        return paths;
    }

    /// <summary>The tab window behind one Explorer browser: IServiceProvider → IShellBrowser → IOleWindow::GetWindow.</summary>
    private static IntPtr TabWindowOf(object browser)
    {
        try
        {
            if (browser is not IServiceProvider sp) return IntPtr.Zero;
            Guid service = SID_STopLevelBrowser, iid = IID_IShellBrowser;
            if (sp.QueryService(ref service, ref iid, out IntPtr shellBrowser) != 0 || shellBrowser == IntPtr.Zero) return IntPtr.Zero;
            try
            {
                IntPtr getWindow = Marshal.ReadIntPtr(Marshal.ReadIntPtr(shellBrowser), 3 * IntPtr.Size); // IOleWindow::GetWindow
                var call = Marshal.GetDelegateForFunctionPointer<GetWindowFn>(getWindow);
                return call(shellBrowser, out IntPtr hwnd) == 0 ? hwnd : IntPtr.Zero;
            }
            finally { Marshal.Release(shellBrowser); }
        }
        catch { return IntPtr.Zero; }
    }

    private static readonly Guid SID_STopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private static readonly Guid IID_IShellBrowser = new("000214E2-0000-0000-C000-000000000046");

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetWindowFn(IntPtr self, out IntPtr hwnd);

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        [PreserveSig] int QueryService(ref Guid service, ref Guid riid, out IntPtr obj);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);

    private static string ClassOf(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        return GetClassName(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : "";
    }

    private static string TitleOf(IntPtr hwnd)
    {
        var sb = new StringBuilder(512);
        return GetWindowText(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : "";
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
}
