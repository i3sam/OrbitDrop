using System.Diagnostics;
using System.Windows;
using OrbitDrop.Core;

namespace OrbitDrop.Tools;

/// <summary>
/// Save a link as PDF (0.9.1, free): Convert › PDF on a web link (a copied link with Ctrl + Alt + Space, a link
/// dragged from the browser, or a .url shortcut). The PDF is named after the page and goes where results go.
/// </summary>
public sealed class WebPagePdfProvider : IOperationProvider
{
    public const string ProviderId = "web-pdf";
    public const string SaveId = "convert.link.pdf";
    public string Id => ProviderId;

    public IEnumerable<OperationDescriptor> GetOperations(FileSet files, OperationMode mode)
    {
        if (mode != OperationMode.Convert || files.IsEmpty || files.Count > 20 || !files.All(f => f.EndsWith(".url", StringComparison.OrdinalIgnoreCase))) yield break; // by name only: no reading here
        yield return new(SaveId, ProviderId, OperationMode.Convert, "PDF", null, "Save the page as %1", "PDF", "Saving the page as PDF", 8, DoneTitle: "Page saved as PDF");
    }

    public async Task ExecuteAsync(OperationDescriptor operation, FileSet files, OperationContext context, IProgress<FileOutcome> progress, CancellationToken ct)
    {
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            if (WebLink.Read(file) is not { } url) { progress.Report(new FileOutcome(file, OutcomeStatus.Skipped, Message: "Not a web link.")); continue; }
            string temp = Path.Combine(Path.GetTempPath(), "OrbitDrop", "page-" + Guid.NewGuid().ToString("N")[..8] + ".pdf");
            Directory.CreateDirectory(Path.GetDirectoryName(temp)!);
            try
            {
                string? title = await WebPagePdf.SaveAsync(url, temp, ct);
                // Named after the page: "How to bake bread.pdf", where the link's results go.
                string named = Path.Combine(Path.GetDirectoryName(file)!, WebLink.NameFor(url, title) + ".url");
                string output = SafeOutput.Write(named, context.Output, ".pdf", null, stream => { using var page = File.OpenRead(temp); page.CopyTo(stream); },
                    t => File.ReadAllBytes(t) is { Length: > 4 } b && b[0] == '%' && b[1] == 'P' && b[2] == 'D' && b[3] == 'F' ? null : "not a PDF", ct);
                progress.Report(new FileOutcome(file, OutcomeStatus.Succeeded, output));
            }
            catch (OperationCanceledException) { throw; }
            catch (WebPagePdf.NoEngineException ex)
            {
                // Nothing on this PC can open pages: the same for every link, so say so once and offer the engine.
                foreach (var rest in files.SkipWhile(f => f != file)) progress.Report(new FileOutcome(rest, OutcomeStatus.Failed, Message: ex.Message));
                OfferEngine();
                return;
            }
            catch (Exception ex) { progress.Report(new FileOutcome(file, OutcomeStatus.Failed, Message: ex.Message)); }
            finally { try { File.Delete(temp); } catch { } }
        }
    }

    /// <summary>Neither the web engine nor a browser like Chrome: offers Microsoft's free installer (2 MB) for the engine.</summary>
    private static void OfferEngine()
    {
        var ui = Application.Current?.Dispatcher;
        ui?.BeginInvoke(() =>
        {
            var answer = MessageBox.Show("To save web pages as PDF, OrbitDrop uses Windows' own web engine (WebView2), and it isn't on this PC.\n\nGet it free from Microsoft now? It's a small download (about 2 MB), and saving pages works right after.",
                "Save as PDF", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);
            if (answer == MessageBoxResult.Yes)
                try { Process.Start(new ProcessStartInfo(WebPagePdf.InstallLink) { UseShellExecute = true }); } catch { }
        });
    }

    public IEnumerable<(string Category, string Detail)> DescribeCapabilities()
    {
        yield return ("Web pages", "Save a link as PDF (Windows' web engine, or a browser like Chrome)");
    }
}
