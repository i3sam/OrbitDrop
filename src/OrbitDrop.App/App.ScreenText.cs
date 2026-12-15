using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using OrbitDrop.Infrastructure;
using OrbitDrop.UI.Toasts;
using OrbitDrop.Windows.Shell;

namespace OrbitDrop.App;

/// <summary>
/// 1.0 · Text from the screen (free; a user, 2026-11-27: "select an area on the screen and OCR it and translate if
/// necessary… text from comics or non-English images / YouTube"). The key opens Windows' own snip (draw a box, on any
/// monitor), the snip is read with Windows' text recognition on this PC, and a small window shows the words with Copy
/// and Translate. Nothing is uploaded unless Translate is clicked (that opens Bing Translator in the browser).
/// </summary>
public partial class App
{
    private IShortcut? _screenTextHotkey;
    private bool _screenTextWaiting;

    /// <summary>Claims or lets go of the key, with the switch.</summary>
    private void ApplyScreenText()
    {
        _screenTextHotkey?.Dispose();
        _screenTextHotkey = null;
        if (_messages is null || !_settings.ScreenTextOn) return;
        if (!KeyCombo.TryParse(_settings.ScreenTextShortcut, out uint m, out uint k)) return;
        _screenTextHotkey = Shortcuts.Claim(_messages, m, k, OnScreenTextKey);
        Log.Info(_screenTextHotkey.Registered ? $"{_settings.ScreenTextShortcut} ready (text from the screen)" : $"{_settings.ScreenTextShortcut} is taken by another app");
    }

    private void OnScreenTextKey() => _ = ScreenTextAsync();

    /// <summary>Also from Settings' "Try it" button.</summary>
    internal async Task ScreenTextAsync()
    {
        if (Quiet || _screenTextWaiting) return;
        _screenTextWaiting = true;
        try
        {
            uint before = GetClipboardSequenceNumber();
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-screenclip:") { UseShellExecute = true }); }
            catch (Exception ex)
            {
                Log.Warn($"Text from the screen: the snip didn't open ({ex.Message})");
                _toasts.ShowMessage(ToastKind.Warning, "The snip didn't open", "Windows' Snipping Tool is needed for this. Get it free from the Microsoft Store.", ScreenInfo.CursorPosition, TimeSpan.FromSeconds(5));
                return;
            }
            // Wait for the snip to land on the clipboard (Esc in the snip: nothing comes, and after a minute we stop).
            BitmapSource? shot = null;
            var until = DateTime.UtcNow.AddSeconds(60);
            while (DateTime.UtcNow < until && shot is null)
            {
                await Task.Delay(200);
                if (GetClipboardSequenceNumber() == before) continue;
                before = GetClipboardSequenceNumber();
                try { if (System.Windows.Clipboard.ContainsImage()) shot = System.Windows.Clipboard.GetImage(); }
                catch (COMException) { /* another app has the clipboard open: look again in a moment */ }
            }
            if (shot is null) { Log.Info("Text from the screen: no snip"); return; }
            Log.Info($"Text from the screen: snip {shot.PixelWidth}×{shot.PixelHeight}");
            var words = await OrbitDrop.UI.Peek.PeekText.ReadAsync(shot);
            string text = string.Join(Environment.NewLine, words.GroupBy(w => w.Line).OrderBy(g => g.Key).Select(g => string.Join(" ", g.Select(w => w.Text)))).Trim();
            Log.Info($"Text from the screen: {text.Length} characters read");
            var window = new OrbitDrop.UI.Launcher.ScreenTextWindow(shot, text, OrbitDrop.UI.Peek.PeekText.Available);
            window.Show();
            window.Activate();
        }
        catch (Exception ex) { Log.Warn($"Text from the screen failed: {ex.Message}"); }
        finally { _screenTextWaiting = false; }
    }

    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
}
