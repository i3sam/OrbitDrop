using System.Windows.Media;
using System.Windows.Media.Imaging;
using OrbitDrop.Conversion.Imaging;
using OrbitDrop.Core;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace OrbitDrop.Conversion.Media;

/// <summary>
/// Video editing through Windows.Media.Editing (built into Windows): a still frame as PNG, and joining clips into one
/// MP4 in the order they were selected.
/// </summary>
public sealed class MediaEditingProvider : IOperationProvider
{
    public const string ProviderId = "media.editing";
    public string Id => ProviderId;

    /// <summary>GIFs cover the first <see cref="GifSeconds"/> s at <see cref="GifFps"/> fps, at most <see cref="GifSide"/> px.</summary>
    public const int GifSeconds = 10, GifFps = 10, GifSide = 480;

    public IEnumerable<OperationDescriptor> GetOperations(FileSet files, OperationMode mode)
    {
        // 1.0.1: an animated GIF plays, so it converts to a video; first on its Convert page.
        if (mode == OperationMode.Convert && files.All(GifToVideo.IsAnimated))
            yield return new("convert.gif.mp4", ProviderId, OperationMode.Convert, "MP4", null, "Convert to %1", "MP4", "Converting to MP4", 0);
        if (!files.All(MediaFoundationProvider.IsVideo)) yield break;
        if (mode == OperationMode.Convert)
            yield return new("convert.video.gif", ProviderId, OperationMode.Convert, "GIF", null, "Animated %1 (first 10 s)", "GIF", "Making GIF", 23);
        if (mode != OperationMode.Tools) yield break;
        yield return new("tool.video.snapshot", ProviderId, OperationMode.Tools, "Snapshot", "",
            "Save the middle frame as PNG", "", "Taking a snapshot", 135);
        if (files.Count > 1)
            yield return new("tool.video.join", ProviderId, OperationMode.Tools, "Join", "",
                "Join into one video, in this order", "", "Joining videos", 136);
    }

    public async Task ExecuteAsync(OperationDescriptor operation, FileSet files, OperationContext context,
        IProgress<FileOutcome> progress, CancellationToken ct)
    {
        if (operation.Id == "tool.video.join")
        {
            try
            {
                string output = await JoinAsync(files, context, ct);
                for (int i = 0; i < files.Count; i++) progress.Report(new FileOutcome(files[i], OutcomeStatus.Succeeded, i == 0 ? output : null));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                foreach (var f in files) progress.Report(new FileOutcome(f, OutcomeStatus.Failed, Message: Friendly(ex)));
            }
            return;
        }

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                string output = operation.Id switch
                {
                    "convert.gif.mp4" => await GifToMp4Async(file, context, ct),
                    "convert.video.gif" => await GifAsync(file, context, ct),
                    _ => await SnapshotAsync(file, context, ct),
                };
                progress.Report(new FileOutcome(file, OutcomeStatus.Succeeded, output));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { progress.Report(new FileOutcome(file, OutcomeStatus.Failed, Message: Friendly(ex))); }
        }
    }

    private static async Task<string> SnapshotAsync(string file, OperationContext context, CancellationToken ct)
    {
        var storage = await StorageFile.GetFileFromPathAsync(file);
        var clip = await MediaClip.CreateFromFileAsync(storage);
        var props = await storage.Properties.GetVideoPropertiesAsync();
        var composition = new MediaComposition();
        composition.Clips.Add(clip);
        var at = TimeSpan.FromTicks(clip.OriginalDuration.Ticks / 2);
        var (pw, ph) = SizeOf(file, props);
        int w = (int)(pw > 0 ? pw : 1280), h = (int)(ph > 0 ? ph : 720);
        using var thumb = await composition.GetThumbnailAsync(at, w, h, VideoFramePrecision.NearestFrame).AsTask(ct);
        using var source = thumb.AsStreamForRead();
        using var buffer = new MemoryStream();
        await source.CopyToAsync(buffer, ct);
        byte[] data = buffer.ToArray();

        string output = "";
        await StaWorker.RunAsync(() =>
        {
            using var ms = new MemoryStream(data);
            var frame = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            BitmapSource image = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            output = WicImageCodec.WriteOutput(image, file, WicImageCodec.Png, $"frame {Stamp(at)}", context, ct);
        }, "OrbitDrop snapshot");
        return output;
    }

    /// <summary>Samples frames with the composition's thumbnail engine and writes a looping animated GIF.</summary>
    /// <summary>The GIF's size: the video's, made to fit <paramref name="side"/> (never bigger), even numbers.</summary>
    private static (int W, int H) FitWithin(int w, int h, int side)
    {
        double s = Math.Min(1, Math.Min((double)side / Math.Max(1, w), (double)side / Math.Max(1, h)));
        return (Math.Max(2, (int)Math.Round(w * s)), Math.Max(2, (int)Math.Round(h * s)));
    }

    /// <summary>A BGRA picture made smaller (each new pixel the average of the ones it covers), or copied as is.</summary>
    internal static byte[] Shrink(byte[] src, int sw, int sh, int dw, int dh)
    {
        if (sw == dw && sh == dh) return src;
        var dst = new byte[dw * dh * 4];
        for (int y = 0; y < dh; y++)
        {
            int y0 = y * sh / dh, y1 = Math.Max(y0 + 1, (y + 1) * sh / dh);
            for (int x = 0; x < dw; x++)
            {
                int x0 = x * sw / dw, x1 = Math.Max(x0 + 1, (x + 1) * sw / dw);
                int b = 0, g = 0, r = 0, a = 0, n = 0;
                for (int yy = y0; yy < y1 && yy < sh; yy++)
                    for (int xx = x0, i = (yy * sw + x0) * 4; xx < x1 && xx < sw; xx++, i += 4) { b += src[i]; g += src[i + 1]; r += src[i + 2]; a += src[i + 3]; n++; }
                int o = (y * dw + x) * 4;
                n = Math.Max(1, n);
                dst[o] = (byte)(b / n); dst[o + 1] = (byte)(g / n); dst[o + 2] = (byte)(r / n); dst[o + 3] = (byte)(a / n);
            }
        }
        return dst;
    }

    private static async Task<string> GifAsync(string file, OperationContext context, CancellationToken ct)
    {
        // 12-11 (owner: "the gif is frozen, it's not moving like the original"): the frames used to come from
        // MediaComposition.GetThumbnailsAsync, which for some MP4s (the Editor's own GIF exports among them) hands back the
        // same picture for every time asked. Now the video is decoded frame by frame, in order (the same reader every video
        // edit uses), keeping one frame per GIF slot.
        var (w, h) = (0, 0);
        long step = 10_000_000 / GifFps, limit = GifSeconds * 10_000_000L, next = 0, length = 0;
        var frames = new List<byte[]>();
        string scratch = Path.Combine(Path.GetTempPath(), $"orbitdrop-gif-{Guid.NewGuid():N}.mp4");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            length = VideoProbe.Read(file).Duration.Ticks;
            await Task.Run(() => SpeedUp.Run(file, scratch, 1, null, stop.Token, timedFrame: (nv12, fw, fh, t) =>
            {
                if (w == 0) (w, h) = FitWithin(fw, fh, GifSide);
                if (t + step / 2 >= next && next < limit)
                {
                    var small = Shrink(Nv12.ToBgra(nv12, fw, fh, fh >= 700 || fw >= 1200), fw, fh, w, h);
                    // A video slower than the GIF's rate: the same frame fills every slot until the next one.
                    while (t + step / 2 >= next && next < limit) { frames.Add(small); next += step; }
                    if (length > 0) context.ReportFileFraction?.Invoke(Math.Min(0.8, 0.8 * t / Math.Min(length, limit)));
                }
                if (next >= limit) stop.Cancel(); // the first 10 seconds are in: no need to read the rest
                return nv12;
            }), CancellationToken.None);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { } // stopped after 10 seconds on purpose
        finally { try { File.Delete(scratch); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        ct.ThrowIfCancellationRequested();

        byte[] gif = [];
        await StaWorker.RunAsync(() =>
        {
            var encoder = new GifBitmapEncoder();
            foreach (var data in frames)
            {
                var frame = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, data, w * 4);
                // GIF is 8-bit: give each frame its own 256-colour palette computed from that frame.
                BitmapSource rgb = new FormatConvertedBitmap(frame, PixelFormats.Bgr32, null, 0);
                var indexed = new FormatConvertedBitmap(rgb, PixelFormats.Indexed8, new BitmapPalette(rgb, 256), 0);
                encoder.Frames.Add(BitmapFrame.Create(indexed)); // timing is added afterwards: WPF ignores GIF frame metadata
            }
            if (encoder.Frames.Count < 2) throw new InvalidDataException("Windows couldn't read enough frames from this video to make a GIF.");
            using var output = new MemoryStream();
            encoder.Save(output);
            gif = GifLoop.AddTimingAndLoop(output.ToArray(), 100 / GifFps);
        }, "OrbitDrop GIF");

        return SafeOutput.Write(file, context.Output, ".gif", null, s => s.Write(gif),
            temp => File.ReadAllBytes(temp) is var b && b.Length > 6 && b[0] == 'G' && b[1] == 'I' && b[2] == 'F' ? null : "the GIF is invalid", ct);
    }

    private static Task<string> GifToMp4Async(string file, OperationContext context, CancellationToken ct) =>
        Task.Run(() => SafeOutput.WriteToPath(file, context.Output, ".mp4", null,
            writeToTemp: temp => GifToVideo.Run(file, temp, context.ReportFileFraction, ct),
            validate: temp => MediaFoundationProvider.ValidateContainer(temp, ".mp4"),
            ct, hideWhileWriting: false, tempKeepsExtension: true), ct);

    /// <summary>The picture size; Windows leaves it empty for MKV and WebM, so then Media Foundation is asked (0.9.5).</summary>
    private static (uint W, uint H) SizeOf(string file, VideoProperties props) =>
        props.Width > 0 && props.Height > 0 ? (props.Width, props.Height) : VideoProbe.Read(file) is var p ? (p.Width, p.Height) : (0, 0);

    private static string Stamp(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\.mm\.ss") : t.ToString(@"m\.ss");

    private static async Task<string> JoinAsync(FileSet files, OperationContext context, CancellationToken ct)
    {
        var composition = new MediaComposition();
        uint width = 0, height = 0;
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            var storage = await StorageFile.GetFileFromPathAsync(file);
            composition.Clips.Add(await MediaClip.CreateFromFileAsync(storage));
            if (width == 0)
            {
                var props = await storage.Properties.GetVideoPropertiesAsync();
                var (pw, ph) = SizeOf(file, props);
                (width, height) = MediaFoundationProvider.FitWithin(pw, ph, 3840, 2160);
            }
        }

        // The composition's own profile carries everything its renderer needs (frame rate, pixel aspect …);
        // a hand-built one fails with MF_E_ATTRIBUTENOTFOUND. Only the size and bitrate are adjusted.
        var profile = composition.CreateDefaultEncodingProfile();
        if (width > 0 && height > 0 && profile.Video is not null)
        {
            profile.Video.Width = width;
            profile.Video.Height = height;
            profile.Video.Bitrate = (uint)Math.Clamp(width * height * 4.0, 1_000_000, 16_000_000);
        }

        return await Task.Run(() => SafeOutput.WriteToPath(files[0], context.Output, ".mp4", "joined",
            writeToTemp: temp =>
            {
                var destination = StorageFile.GetFileFromPathAsync(temp).AsTask().GetAwaiter().GetResult();
                var progress = new Progress<double>(p => context.ReportFileFraction?.Invoke(p / 100.0));
                var result = composition.RenderToFileAsync(destination, MediaTrimmingPreference.Precise, profile).AsTask(ct, progress).GetAwaiter().GetResult();
                if (result != TranscodeFailureReason.None) throw new InvalidDataException("Windows couldn't join these videos.");
            },
            validate: temp => MediaFoundationProvider.ValidateContainer(temp, ".mp4"),
            ct, hideWhileWriting: false, tempKeepsExtension: true), ct);
    }

    private static string Friendly(Exception ex) => ex switch
    {
        InvalidDataException => ex.Message,
        FileNotFoundException => "The file no longer exists.",
        UnauthorizedAccessException => "Windows denied access (read-only folder or file in use).",
        _ when ex.HResult == unchecked((int)0xC00D36C4) => "Windows doesn't support this video's format.",
        _ => $"Windows reported an error (0x{ex.HResult:X8}{(string.IsNullOrWhiteSpace(ex.Message) ? "" : ": " + ex.Message.Trim())})",
    };

    public IEnumerable<(string Category, string Detail)> DescribeCapabilities()
    {
        yield return ("Video editing", "Snapshot (middle frame as PNG) · join videos into one MP4 · animated GIF to MP4");
    }
}
