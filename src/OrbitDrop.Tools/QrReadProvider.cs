using OrbitDrop.Conversion;
using OrbitDrop.Conversion.Imaging;
using OrbitDrop.Core;
using ZXing;
using ZXing.Common;

namespace OrbitDrop.Tools;

/// <summary>
/// 1.0 · Read QR codes (owner's pick, 2026-11-20, free): drag a screenshot or photo with a QR code, let go on "Read QR",
/// and what it says is copied (a link, Wi-Fi details, a phone number…), shown on the card. Nothing is opened by itself:
/// a QR code can point anywhere, so the person decides. Offline, with ZXing.Net (Apache 2.0), like Peek's QR scan.
/// </summary>
public sealed class QrReadProvider : IOperationProvider
{
    public const string ProviderId = "image.qr-read";
    public const string ReadId = "tool.image.read-qr";
    public string Id => ProviderId;

    public IEnumerable<OperationDescriptor> GetOperations(FileSet files, OperationMode mode)
    {
        if (mode != OperationMode.Tools || files.IsEmpty || files.Count > 20 || !files.All(WicImageCodec.IsSupportedInput)) yield break;
        yield return new(ReadId, ProviderId, OperationMode.Tools, "Read QR", "", "Read the QR code", "", "Reading the QR code", 99, DoneTitle: "QR code read");
    }

    public Task ExecuteAsync(OperationDescriptor operation, FileSet files, OperationContext context,
        IProgress<FileOutcome> progress, CancellationToken ct) => StaWorker.RunAsync(() =>
    {
        var found = new List<string>();
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var image = WicImageCodec.Load(file);
                var codes = Read(WicImageCodec.Pixels(image), image.PixelWidth, image.PixelHeight);
                if (codes.Count == 0) { progress.Report(new FileOutcome(file, OutcomeStatus.Skipped, Message: "No QR code found in this picture.")); continue; }
                found.AddRange(codes);
                progress.Report(new FileOutcome(file, OutcomeStatus.Succeeded, Message: Describe(codes[0]) + (codes.Count > 1 ? $" (+{codes.Count - 1} more)" : "") + " · copied"));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { progress.Report(new FileOutcome(file, OutcomeStatus.Failed, Message: ImageConversionProvider.Friendly(ex))); }
        }
        if (found.Count > 0)
            try { context.Shell?.SetClipboardText(string.Join(Environment.NewLine, found)); } catch { /* the card shows it anyway */ }
    }, "OrbitDrop QR reader");

    /// <summary>Every QR code's text in BGRA pixels (usually none or one).</summary>
    public static IReadOnlyList<string> Read(byte[] bgra, int width, int height)
    {
        var reader = new BarcodeReaderGeneric
        {
            AutoRotate = true,
            Options = new DecodingOptions { PossibleFormats = [BarcodeFormat.QR_CODE], TryHarder = true },
        };
        var results = reader.DecodeMultiple(new RGBLuminanceSource(bgra, width, height, RGBLuminanceSource.BitmapFormat.BGRA32)) ?? [];
        return results.Select(r => r.Text).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().ToList();
    }

    /// <summary>What the card says: "Link: example.com/tickets", "Wi-Fi: HomeNet (password copied)", or the text.</summary>
    public static string Describe(string text)
    {
        if (Uri.TryCreate(text, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps))
            return "Link: " + (u.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.Host[4..] : u.Host) + u.PathAndQuery.TrimEnd('/');
        if (text.StartsWith("WIFI:", StringComparison.OrdinalIgnoreCase))
        {
            var parts = text[5..].Split(';').Select(p => p.Trim()).ToList();
            string? Field(string key) => parts.FirstOrDefault(p => p.StartsWith(key + ":", StringComparison.OrdinalIgnoreCase)) is { } f ? f[(key.Length + 1)..] : null;
            string name = Field("S") is { Length: > 0 } s ? s : "Wi-Fi";
            return $"Wi-Fi: {name}" + (string.IsNullOrEmpty(Field("P")) ? "" : " (the password is in what's copied)");
        }
        if (text.StartsWith("tel:", StringComparison.OrdinalIgnoreCase)) return "Phone: " + text[4..];
        if (text.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) return "Email: " + text[7..].Split('?')[0];
        return text.Length > 60 ? text[..57] + "…" : text;
    }
}
