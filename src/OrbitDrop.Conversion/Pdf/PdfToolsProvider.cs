using System.Windows.Media;
using System.Windows.Media.Imaging;
using OrbitDrop.Conversion.Imaging;
using OrbitDrop.Core;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace OrbitDrop.Conversion.Pdf;

/// <summary>
/// PDF tools: merge several PDFs into one, split one into a PDF per page, rotate every page, and compress (the photos
/// inside are re-encoded smaller; text stays text). Built on PDFsharp 6.2.4 (MIT). Originals are never changed.
/// </summary>
public sealed class PdfToolsProvider : IOperationProvider
{
    public const string ProviderId = "pdf.tools";
    public string Id => ProviderId;

    private static readonly OperationGroup RotateGroup = new("pdf.rotate", "Rotate pages", "");

    /// <summary>Photos in a compressed PDF: at most this many pixels on the long side, at this JPEG quality.</summary>
    private const int CompressMaxSide = 1600, CompressQuality = 65;

    private sealed record Rotation(string Key, string Label, int Degrees, bool Mirror);
    private static readonly Rotation[] Rotations =
    [
        new("right", "Rotate right", 90, false),
        new("left", "Rotate left", 270, true),
        new("180", "Rotate 180°", 180, false),
    ];

    public IEnumerable<OperationDescriptor> GetOperations(FileSet files, OperationMode mode)
    {
        if (mode != OperationMode.Tools || files.IsEmpty || !files.All(PdfProvider.IsPdf)) yield break;
        if (files.Count > 1)
            yield return new("tool.pdf.merge", ProviderId, OperationMode.Tools, "Merge", "",
                "One PDF, in the order you picked", "", "Merging PDFs", 100);
        yield return new("tool.pdf.compress", ProviderId, OperationMode.Tools, "Compress", "",
            "Make the PDF smaller", "", "Compressing", 105);
        // 1.0 (a user, 2026-11-23: job portals take a PDF "of at most 49 KB"): compress until it fits under a size.
        int under = 106;
        foreach (var (key, label, _) in UnderSizes)
            yield return new($"tool.pdf.compress.under.{key}", ProviderId, OperationMode.Tools, label, null,
                $"Make the PDF smaller than {label}", "", "Compressing", under++, Group: UnderGroup);
        yield return new("tool.pdf.split", ProviderId, OperationMode.Tools, "Split", "",
            "A PDF for every page", "", "Splitting", 110);
        int order = 120;
        foreach (var r in Rotations)
            yield return new($"tool.pdf.rotate.{r.Key}", ProviderId, OperationMode.Tools, r.Label, "",
                "Every page", "", "Rotating pages", order++, r.Mirror, RotateGroup);
    }

    public Task ExecuteAsync(OperationDescriptor operation, FileSet files, OperationContext context,
        IProgress<FileOutcome> progress, CancellationToken ct) => StaWorker.RunAsync(() =>
    {
        if (operation.Id == "tool.pdf.merge")
        {
            try
            {
                string output = Merge(files, context, ct);
                for (int i = 0; i < files.Count; i++)
                    progress.Report(new FileOutcome(files[i], OutcomeStatus.Succeeded, i == 0 ? output : null));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { foreach (var f in files) progress.Report(new FileOutcome(f, OutcomeStatus.Failed, Message: Friendly(ex))); }
            return;
        }

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                progress.Report(operation.Id switch
                {
                    "tool.pdf.split" => Split(file, context, ct),
                    "tool.pdf.compress" => Compress(file, context, ct),
                    var id when id.StartsWith("tool.pdf.compress.under.") => CompressUnder(file, UnderSizes.Single(u => id == $"tool.pdf.compress.under.{u.Key}"), context, ct),
                    var id => Rotate(file, Rotations.Single(r => id == $"tool.pdf.rotate.{r.Key}"), context, ct),
                });
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { progress.Report(new FileOutcome(file, OutcomeStatus.Failed, Message: Friendly(ex))); }
        }
    }, "OrbitDrop PDF tools");

    // ------------------------------------------------------------------ operations

    private static string Merge(FileSet files, OperationContext context, CancellationToken ct)
    {
        var output = new PdfDocument();
        for (int i = 0; i < files.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            using var input = Open(files[i], PdfDocumentOpenMode.Import);
            foreach (var page in input.Pages) output.AddPage(page);
            context.ReportFileFraction?.Invoke((i + 1.0) / files.Count);
        }
        return SafeOutput.Write(files[0], context.Output, ".pdf", "merged", s => output.Save(s, closeStream: false), PdfProvider.ValidatePdf, ct);
    }

    /// <summary>"report.pdf" → a "report (pages)" folder with "Page 01.pdf" … next to it.</summary>
    private static FileOutcome Split(string file, OperationContext context, CancellationToken ct)
    {
        using var input = Open(file, PdfDocumentOpenMode.Import);
        int count = input.PageCount;
        if (count < 2) return new(file, OutcomeStatus.Skipped, Message: "This PDF has only one page");
        int digits = count.ToString().Length;
        string folder = SafeOutput.WriteFolder(file, context.Output, $"{Path.GetFileNameWithoutExtension(file)} (pages)", dir =>
        {
            for (int i = 0; i < count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var one = new PdfDocument();
                one.AddPage(input.Pages[i]);
                one.Save(Path.Combine(dir, $"Page {(i + 1).ToString().PadLeft(digits, '0')}.pdf"));
                context.ReportFileFraction?.Invoke((i + 1.0) / count);
            }
        }, ct);
        return new(file, OutcomeStatus.Succeeded, folder);
    }

    private static FileOutcome Rotate(string file, Rotation rotation, OperationContext context, CancellationToken ct)
    {
        using var doc = Open(file, PdfDocumentOpenMode.Modify);
        foreach (var page in doc.Pages) page.Rotate = ((page.Rotate + rotation.Degrees) % 360 + 360) % 360;
        string output = SafeOutput.Write(file, context.Output, null, "rotated", s => doc.Save(s, closeStream: false), PdfProvider.ValidatePdf, ct);
        return new(file, OutcomeStatus.Succeeded, output);
    }

    /// <summary>
    /// Re-encodes the JPEG photos inside the PDF (at most <see cref="CompressMaxSide"/> px, quality
    /// <see cref="CompressQuality"/>) and compresses everything else as tightly as possible. Text, vector graphics and
    /// other images are untouched. Kept only if it actually got smaller.
    /// </summary>
    private static FileOutcome Compress(string file, OperationContext context, CancellationToken ct)
    {
        long before = new FileInfo(file).Length;
        using var buffer = Shrunk(file, CompressMaxSide, CompressQuality, context, ct);
        if (buffer.Length >= before * 0.97)
            return new(file, OutcomeStatus.Skipped, Message: "This PDF is already as small as it can get");
        string output = SafeOutput.Write(file, context.Output, null, "compressed", s => buffer.WriteTo(s), PdfProvider.ValidatePdf, ct);
        return new(file, OutcomeStatus.Succeeded, output);
    }

    private static readonly OperationGroup UnderGroup = new("pdf.under", "Compress to", "");

    /// <summary>The "Compress to" sizes (KB counted as 1,000 bytes, so portals counting either way accept them).</summary>
    private static readonly (string Key, string Label, long Bytes)[] UnderSizes =
    [
        ("1mb", "1 MB", 1_000_000), ("500kb", "500 KB", 500_000), ("200kb", "200 KB", 200_000), ("100kb", "100 KB", 100_000), ("50kb", "50 KB", 50_000),
    ];

    /// <summary>Steps from gentle to strong (photos' long side, JPEG quality); the first that fits is kept.</summary>
    private static readonly (int MaxSide, int Quality)[] UnderSteps = [(1600, 65), (1400, 55), (1200, 48), (1000, 42), (850, 36), (700, 30), (560, 25)];

    private static FileOutcome CompressUnder(string file, (string Key, string Label, long Bytes) target, OperationContext context, CancellationToken ct)
    {
        long before = new FileInfo(file).Length;
        if (before <= target.Bytes) return new(file, OutcomeStatus.Skipped, Message: $"Already under {target.Label}");
        MemoryStream? best = null;
        foreach (var (side, quality) in UnderSteps)
        {
            ct.ThrowIfCancellationRequested();
            var attempt = Shrunk(file, side, quality, context, ct);
            if (best is null || attempt.Length < best.Length) { best?.Dispose(); best = attempt; } else attempt.Dispose();
            if (best.Length <= target.Bytes) break;
        }
        using (best)
        {
            if (best!.Length > target.Bytes)
                return new(file, OutcomeStatus.Failed, Message: $"Couldn't get it under {target.Label} (smallest: {best.Length / 1024} KB). Most of it is text or drawings, which can't shrink more.");
            string output = SafeOutput.Write(file, context.Output, null, "compressed", s => best.WriteTo(s), PdfProvider.ValidatePdf, ct);
            return new(file, OutcomeStatus.Succeeded, output, Message: $"{best.Length / 1024} KB");
        }
    }

    /// <summary>The PDF with its JPEG photos at most <paramref name="maxSide"/> px at <paramref name="quality"/>, everything else compressed tightly.</summary>
    private static MemoryStream Shrunk(string file, int maxSide, int quality, OperationContext context, CancellationToken ct)
    {
        using var doc = Open(file, PdfDocumentOpenMode.Modify);
        doc.Options.CompressContentStreams = true;
        doc.Options.NoCompression = false;
        doc.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
        doc.Options.UseFlateDecoderForJpegImages = PdfUseFlateDecoderForJpegImages.Never;

        var images = doc.Internals.GetAllObjects().OfType<PdfDictionary>()
            .Where(d => d.Elements.GetName("/Subtype") == "/Image" && d.Stream is not null).ToList();
        for (int i = 0; i < images.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            try { ShrinkJpeg(images[i], maxSide, quality); }
            catch (Exception) { } // an image that can't be re-encoded is left exactly as it was
            context.ReportFileFraction?.Invoke((i + 1.0) / Math.Max(1, images.Count) * 0.9);
        }

        var buffer = new MemoryStream();
        doc.Save(buffer, closeStream: false);
        return buffer;
    }

    /// <summary>A plain RGB or greyscale JPEG image object, re-encoded smaller in place (if that helps).</summary>
    private static void ShrinkJpeg(PdfDictionary image, int maxSide, int quality)
    {
        var filter = image.Elements["/Filter"];
        bool jpeg = filter is PdfName { Value: "/DCTDecode" } || filter is PdfArray { Elements.Count: 1 } a && a.Elements[0] is PdfName { Value: "/DCTDecode" };
        if (!jpeg || image.Elements.GetInteger("/BitsPerComponent") != 8) return;
        if (image.Elements.ContainsKey("/Decode") || image.Elements.ContainsKey("/Mask")) return; // keep exact colour and masking
        int components = Components(image.Elements["/ColorSpace"]);
        if (components is not (1 or 3)) return; // CMYK, indexed and the like stay as they are

        byte[] original = image.Stream.Value;
        BitmapSource bitmap;
        using (var ms = new MemoryStream(original, writable: false))
            bitmap = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        bitmap = new FormatConvertedBitmap(bitmap, components == 1 ? PixelFormats.Gray8 : PixelFormats.Bgr24, null, 0);
        double k = Math.Min(1.0, (double)maxSide / Math.Max(bitmap.PixelWidth, bitmap.PixelHeight));
        if (k < 1.0) bitmap = new TransformedBitmap(bitmap, new ScaleTransform(k, k));

        byte[] smaller = WicImageCodec.EncodeToBytes(bitmap, WicImageCodec.Jpg, quality);
        if (smaller.Length >= original.Length * 0.9) return;
        image.Stream.Value = smaller;
        image.Elements.SetInteger("/Width", bitmap.PixelWidth);
        image.Elements.SetInteger("/Height", bitmap.PixelHeight);
        image.Elements.SetName("/Filter", "/DCTDecode");
        image.Elements.Remove("/DecodeParms");
        image.Elements.SetInteger("/Length", smaller.Length);
    }

    private static int Components(PdfItem? colorSpace)
    {
        if (colorSpace is PdfReference r) colorSpace = r.Value;
        return colorSpace switch
        {
            PdfName { Value: "/DeviceRGB" } => 3,
            PdfName { Value: "/DeviceGray" } => 1,
            PdfArray { Elements.Count: 2 } a when a.Elements[0] is PdfName { Value: "/ICCBased" } =>
                (a.Elements[1] is PdfReference icc ? icc.Value : a.Elements[1]) is PdfDictionary d ? d.Elements.GetInteger("/N") : 0,
            _ => 0,
        };
    }

    // ------------------------------------------------------------------ helpers

    private static PdfDocument Open(string file, PdfDocumentOpenMode mode) => PdfAccess.OpenForEditing(file, null, mode);

    private static string Friendly(Exception ex) => ex switch
    {
        InvalidDataException => ex.Message,
        FileNotFoundException => "The file no longer exists.",
        UnauthorizedAccessException => "Windows denied access (read-only folder or file in use).",
        PdfReaderException => "This PDF couldn't be read (it may be damaged).",
        _ => ImageConversionProvider.Friendly(ex),
    };
}
