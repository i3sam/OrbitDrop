using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using OrbitDrop.Infrastructure;
using OrbitDrop.UI.Toasts;
using OrbitDrop.Windows.Shell;

namespace OrbitDrop.App;

/// <summary>
/// "Paste as a file" (0.9.2): a copied picture or text, pasted with Ctrl + V in File Explorer or on the desktop, is saved
/// there as "Pasted image ….png" or "Pasted text ….txt" and selected. Free for everyone. Settings › Shortcuts.
/// </summary>
public partial class App
{
    private ExplorerPaste? _explorerPaste;

    private void StartPasteAsFile()
    {
        _explorerPaste = new ExplorerPaste(_messages!) { Enabled = _settings.PasteAsFile };
        _explorerPaste.Pasted += PasteAsFile;
    }

    private void PasteAsFile()
    {
        if (Quiet) return;
        bool desktop = DesktopInFront();
        ExplorerSelection.FromForegroundWindow(); // reads the folder that's open in front
        string? folder = desktop ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) : ExplorerSelection.LastFolder;
        var anchor = ScreenInfo.CursorPosition;
        if (folder is null || !Directory.Exists(folder))
        {
            OrbitDrop.UI.Launcher.PointerHint.Show("Open a folder first, then press Ctrl + V");
            return;
        }
        string stamp = DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss");
        try
        {
            string? saved = null;
            for (int attempt = 1; attempt <= 4 && saved is null; attempt++)
            {
                try
                {
                    if (SaveClipboardImage() is { } capture)
                        File.Copy(capture, saved = Unique(folder, $"Pasted image {stamp}.png"));
                    else if (Clipboard.ContainsText() && Clipboard.GetText() is { Length: > 0 } text)
                        File.WriteAllText(saved = Unique(folder, $"Pasted text {stamp}.txt"), text, new UTF8Encoding(false));
                    else return;
                }
                catch (COMException) when (attempt < 4) { Thread.Sleep(40 * attempt); }
            }
            if (saved is null) return;
            Log.Info($"Paste as a file: {Path.GetExtension(saved)} saved in the folder in front");
            _toasts.ShowMessage(ToastKind.Success, $"Saved as {Path.GetFileName(saved)}", "Pasted as a file. Rename it with F2.", anchor, TimeSpan.FromSeconds(3));
            if (!desktop) _shell.Reveal([saved]); // selects it in the window that's open (the desktop shows it by itself)
        }
        catch (Exception ex)
        {
            Log.Error("Paste as a file failed", ex);
            _toasts.ShowMessage(ToastKind.Error, "Couldn't paste it as a file", ex is UnauthorizedAccessException ? "Windows doesn't allow new files in this folder." : ex.Message, anchor);
        }
    }

    private static bool DesktopInFront()
    {
        var sb = new StringBuilder(32);
        return GetClassName(GetForegroundWindow(), sb, sb.Capacity) > 0 && sb.ToString() is "Progman" or "WorkerW";
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

    private static string Unique(string folder, string name)
    {
        string path = Path.Combine(folder, name), stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name);
        for (int n = 2; File.Exists(path); n++) path = Path.Combine(folder, $"{stem} ({n}){ext}");
        return path;
    }
}
