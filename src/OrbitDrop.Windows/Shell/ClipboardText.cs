using System.Runtime.InteropServices;
using System.Windows;

namespace OrbitDrop.Windows.Shell;

/// <summary>
/// Clipboard text that survives the clipboard being busy. Clipboard history, password managers and remote desktop
/// hold the clipboard for a moment, and Windows then refuses it; we try again for about a second. Call on the UI thread.
/// </summary>
public static class ClipboardText
{
    public static bool TrySet(string text)
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            try { Clipboard.SetDataObject(text, copy: true); return true; }
            catch (COMException) { }
            catch (ExternalException) { }
            // Windows sometimes sets the text and still reports a failure.
            if (TryGet() == text) return true;
            Thread.Sleep(80);
        }
        return false;
    }

    public static string? TryGet()
    {
        for (int attempt = 0; attempt < 6; attempt++)
        {
            try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
            catch (COMException) { Thread.Sleep(60); }
            catch (ExternalException) { Thread.Sleep(60); }
        }
        return null;
    }
}
