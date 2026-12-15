using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using OrbitDrop.Core;

namespace OrbitDrop.Tools;

/// <summary>
/// Save a link as PDF (0.9.1, free): opens the page invisibly and prints it to a PDF, the way a browser's "Save as
/// PDF" does. It doesn't need the Edge browser:
/// <list type="number">
/// <item>Windows' own web engine (WebView2). It's part of Windows 11, came to almost every Windows 10 PC with Windows
/// Update, and stays when the Edge browser is removed.</item>
/// <item>Else any Chrome-type browser on the PC (Chrome, Brave, Vivaldi, Edge), started hidden for a moment.</item>
/// <item>Else <see cref="NoEngineException"/>, and OrbitDrop offers Microsoft's free installer for the web engine.</item>
/// </list>
/// Pages that need you signed in are saved as a visitor sees them.
/// </summary>
public static class WebPagePdf
{
    public const string InstallLink = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";

    public sealed class NoEngineException() : Exception("Saving web pages needs Windows' web engine (WebView2) or a browser such as Chrome.");

    /// <summary>Which way it was saved, for the log.</summary>
    public static string LastEngine { get; private set; } = "";

    /// <summary>Saves the page as a PDF at <paramref name="pdf"/> and returns its title (null when it has none).</summary>
    public static async Task<string?> SaveAsync(Uri url, string pdf, CancellationToken ct)
    {
        Exception? webViewProblem = null;
        if (WebEngineVersion() is not null)
        {
            try
            {
                var ui = Application.Current?.Dispatcher ?? throw new InvalidOperationException("No window thread");
                string? title = await ui.InvokeAsync(() => ViaWebViewAsync(url, pdf, ct)).Task.Unwrap();
                LastEngine = "web engine";
                return title;
            }
            catch (OperationCanceledException) { throw; }
            catch (PageException) { throw; }
            catch (Exception ex) { webViewProblem = ex; }
        }
        if (Browser() is { } browser)
        {
            await ViaBrowserAsync(browser, url, pdf, ct);
            LastEngine = Path.GetFileNameWithoutExtension(browser);
            return null;
        }
        throw webViewProblem ?? new NoEngineException();
    }

    /// <summary>The page couldn't be opened (no connection, the site is down).</summary>
    public sealed class PageException(string message) : Exception(message);

    /// <summary>Windows' web engine's version, or null when it isn't on this PC.</summary>
    public static string? WebEngineVersion()
    {
        try { return CoreWebView2Environment.GetAvailableBrowserVersionString(); }
        catch (Exception) { return null; }
    }

    private static async Task<string?> ViaWebViewAsync(Uri url, string pdf, CancellationToken ct)
    {
        // An invisible window for the engine to live in, off screen, never shown.
        var host = new Window { Width = 1280, Height = 1000, Left = -32000, Top = -32000, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None };
        var hwnd = new WindowInteropHelper(host).EnsureHandle();
        CoreWebView2Controller? controller = null;
        try
        {
            string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OrbitDrop", "WebEngine");
            var env = await CoreWebView2Environment.CreateAsync(null, data);
            controller = await env.CreateCoreWebView2ControllerAsync(hwnd);
            controller.Bounds = new System.Drawing.Rectangle(0, 0, 1280, 1000);
            var web = controller.CoreWebView2;
            web.Settings.AreDefaultScriptDialogsEnabled = false;
            web.Settings.IsStatusBarEnabled = false;
            web.NewWindowRequested += (_, e) => e.Handled = true; // no pop-ups
            var loaded = new TaskCompletionSource<CoreWebView2WebErrorStatus?>(TaskCreationOptions.RunContinuationsAsynchronously);
            web.NavigationCompleted += (_, e) => loaded.TrySetResult(e.IsSuccess ? null : e.WebErrorStatus);
            web.Navigate(url.AbsoluteUri);
            var finished = await Task.WhenAny(loaded.Task, Task.Delay(TimeSpan.FromSeconds(45), ct));
            ct.ThrowIfCancellationRequested();
            if (finished != loaded.Task) throw new PageException("The page took too long to open.");
            if (await loaded.Task is { } error)
                throw new PageException(error is CoreWebView2WebErrorStatus.Disconnected or CoreWebView2WebErrorStatus.HostNameNotResolved or CoreWebView2WebErrorStatus.CannotConnect
                    ? "The page didn't open: check the internet connection." : $"The page didn't open ({error}).");
            // Pictures further down often load only when scrolled to: go down the page and back up first.
            await web.ExecuteScriptAsync("window.scrollTo(0, document.body ? document.body.scrollHeight : 0)");
            await Task.Delay(1400, ct);
            await web.ExecuteScriptAsync("window.scrollTo(0, 0)");
            await Task.Delay(300, ct);
            string? title = null;
            try { title = JsonSerializer.Deserialize<string>(await web.ExecuteScriptAsync("document.title")); } catch (Exception) { }
            var settings = env.CreatePrintSettings();
            settings.ShouldPrintBackgrounds = true;
            settings.ShouldPrintHeaderAndFooter = false;
            if (!await web.PrintToPdfAsync(pdf, settings) || !File.Exists(pdf)) throw new IOException("The web engine couldn't save the page.");
            return string.IsNullOrWhiteSpace(title) ? null : title;
        }
        finally
        {
            controller?.Close();
            host.Close();
        }
    }

    /// <summary>A Chrome-type browser (they can all print a page to PDF in the background), or null.</summary>
    public static string? Browser()
    {
        foreach (string exe in new[] { "chrome.exe", "brave.exe", "vivaldi.exe", "msedge.exe" })
        {
            foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                try
                {
                    using var key = root.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exe}");
                    if (key?.GetValue(null) is string path && File.Exists(path.Trim('"'))) return path.Trim('"');
                }
                catch (Exception) { }
            }
        }
        return null;
    }

    /// <summary>For --web-pdf-test: the browser way only (the second choice), to check it on a PC that has the web engine.</summary>
    public static Task SaveWithBrowserForTestAsync(Uri url, string pdf, CancellationToken ct) =>
        ViaBrowserAsync(Browser() ?? throw new NoEngineException(), url, pdf, ct);

    private static async Task ViaBrowserAsync(string browser, Uri url, string pdf, CancellationToken ct)
    {
        // Its own empty profile, so it never touches (or waits for) the browser the person has open.
        string profile = Path.Combine(Path.GetTempPath(), "OrbitDrop", "page-" + Guid.NewGuid().ToString("N")[..8]);
        var start = new ProcessStartInfo(browser) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in new[] { "--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--hide-scrollbars",
                     $"--user-data-dir={profile}", "--no-pdf-header-footer", "--virtual-time-budget=10000", $"--print-to-pdf={pdf}", url.AbsoluteUri })
            start.ArgumentList.Add(a);
        try
        {
            using var process = Process.Start(start) ?? throw new IOException("The browser didn't start.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(75));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { try { process.Kill(entireProcessTree: true); } catch { } ct.ThrowIfCancellationRequested(); throw new PageException("The page took too long to open."); }
            if (!File.Exists(pdf) || new FileInfo(pdf).Length == 0) throw new PageException("The page didn't open: check the internet connection.");
        }
        finally { try { Directory.Delete(profile, recursive: true); } catch { } }
    }
}
