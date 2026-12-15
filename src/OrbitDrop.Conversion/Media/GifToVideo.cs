using System.Runtime.InteropServices;
using ImageMagick;

namespace OrbitDrop.Conversion.Media;

/// <summary>
/// 1.0.1 · Animated GIF → MP4 (asked for on Reddit, 2026-11-30: video → GIF existed, the way back didn't). The frames are
/// read by Magick.NET (already in OrbitDrop) and stacked on one canvas the way a browser shows them (each frame's place,
/// its transparency, and what happens to it afterwards), so only one full picture is in memory at a time. Encoded as
/// H.264 by Windows. The GIF's own timing is kept: every frame stays on screen as long as it did. See-through parts
/// become white, as on a web page. The GIF plays through once.
/// </summary>
public static class GifToVideo
{
    /// <summary>The encoder's smallest side; smaller GIFs (stickers, emoji) are enlarged by a whole number, so they stay crisp.</summary>
    private const int MinSide = 96;
    private const int MaxWidth = 3840, MaxHeight = 2160;
    /// <summary>Between 10 and 50 pictures a second, in 100 ns units.</summary>
    private const long Slowest = 1_000_000, Fastest = 200_000;

    /// <summary>True for a GIF with at least two pictures. Reads only as far as the second one.</summary>
    public static bool IsAnimated(string path)
    {
        if (!path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            using var fs = new BufferedStream(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), 16384);
            var head = new byte[13];
            if (fs.ReadAtLeast(head, 13, false) < 13 || head[0] != 'G' || head[1] != 'I' || head[2] != 'F') return false;
            if ((head[10] & 0x80) != 0) fs.Seek(3 << ((head[10] & 7) + 1), SeekOrigin.Current);
            int pictures = 0;
            while (true)
            {
                int block = fs.ReadByte();
                if (block == 0x2C)
                {
                    if (++pictures > 1) return true;
                    var place = new byte[9];
                    if (fs.ReadAtLeast(place, 9, false) < 9) return false;
                    if ((place[8] & 0x80) != 0) fs.Seek(3 << ((place[8] & 7) + 1), SeekOrigin.Current);
                    fs.ReadByte(); // LZW code size
                }
                else if (block == 0x21) fs.ReadByte(); // an extension's label
                else return false;                     // the end, or not a GIF any more
                for (int n = fs.ReadByte(); n > 0; n = fs.ReadByte()) fs.Seek(n, SeekOrigin.Current);
            }
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>How long a frame stays, in hundredths of a second: browsers show 0 and 1 as a tenth of a second.</summary>
    public static int Shown(int delay) => delay <= 1 ? 10 : delay;

    /// <summary>The video's frame length (100 ns units) that fits these delays exactly, when one between 10 and 50 fps does.</summary>
    public static long FrameLength(IReadOnlyCollection<int> delays)
    {
        int gcd = 0;
        foreach (int d in delays) { int a = gcd, b = d; while (b != 0) (a, b) = (b, a % b); gcd = a; }
        long length = Math.Max(1, gcd) * 100_000L;
        if (length > Slowest) length /= (length + Slowest - 1) / Slowest; // 2 fps → 10 fps, each picture repeated
        return Math.Max(length, Fastest);
    }

    /// <summary>The video's size: an even number of pixels each way, whole-number scaling only.</summary>
    public static (int Width, int Height, int Up, int Down) SizeFor(int width, int height)
    {
        int small = Math.Min(width, height), up = small < MinSide ? (MinSide + small - 1) / small : 1, down = 1;
        while (width * up > MaxWidth && up > 1 || height * up > MaxHeight && up > 1) up--;
        while (width / down > MaxWidth || height / down > MaxHeight) down++;
        int w = Math.Max(1, width * up / down), h = Math.Max(1, height * up / down);
        return (Math.Max(MinSide, w + (w & 1)), Math.Max(MinSide, h + (h & 1)), up, down);
    }

    public static void Run(string source, string destination, Action<double>? fraction, CancellationToken ct)
    {
        using var frames = new MagickImageCollection();
        try { frames.Read(source, MagickFormat.Gif); }
        catch (MagickException ex) { throw new InvalidDataException("This GIF is damaged, or Windows can't read it.", ex); }
        if (frames.Count < 2) throw new InvalidDataException("This GIF is a single picture, so there's nothing to play. Convert it to PNG or JPG instead.");

        int width = (int)Math.Max(frames[0].Page.Width, frames[0].Width), height = (int)Math.Max(frames[0].Page.Height, frames[0].Height);
        var delays = frames.Select(f => Shown((int)Math.Round(f.AnimationDelay * 100.0 / Math.Max(1, f.AnimationTicksPerSecond)))).ToList();
        long length = FrameLength(delays);
        var (w, h, up, down) = SizeFor(width, height);

        Mf.Check(Mf.MFStartup(0x00020070, 0));
        IMFSinkWriter? writer = null;
        try
        {
            ulong size = ((ulong)w << 32) | (uint)h, rate = ((ulong)Math.Round(10_000_000_000.0 / length) << 32) | 1000;
            IMFMediaType Video(Guid kind)
            {
                Mf.Check(Mf.MFCreateMediaType(out var t));
                t.SetGUID(Mf.MF_MT_MAJOR_TYPE, Mf.MFMediaType_Video);
                t.SetGUID(Mf.MF_MT_SUBTYPE, kind);
                t.SetUINT64(Mf.MF_MT_FRAME_SIZE, size);
                t.SetUINT64(Mf.MF_MT_FRAME_RATE, rate);
                t.SetUINT64(Mf.MF_MT_PIXEL_ASPECT_RATIO, (1UL << 32) | 1);
                t.SetUINT32(Mf.MF_MT_INTERLACE_MODE, 2); // progressive
                t.SetUINT32(Mf.MF_MT_VIDEO_NOMINAL_RANGE, 2); // 16–235, BT.709 (what Nv12 writes)
                t.SetUINT32(Mf.MF_MT_YUV_MATRIX, 1);
                t.SetUINT32(Mf.MF_MT_VIDEO_PRIMARIES, 2);
                t.SetUINT32(Mf.MF_MT_TRANSFER_FUNCTION, 5);
                return t;
            }
            var outType = Video(Mf.MFVideoFormat_H264);
            // GIFs are noisy (dithered colours) and often slow, which leaves few bits in all: room as if for 30 fps.
            outType.SetUINT32(Mf.MF_MT_AVG_BITRATE, (uint)Math.Clamp(w * (double)h * Math.Max(30, 10_000_000.0 / length) * 0.28, 1_500_000, 20_000_000));
            var inType = Video(Mf.MFVideoFormat_NV12);
            inType.SetUINT32(Mf.MF_MT_DEFAULT_STRIDE, (uint)w);

            Mf.Check(Mf.MFCreateAttributes(out var attrs, 2));
            attrs.SetUINT32(Mf.MF_SINK_WRITER_DISABLE_THROTTLING, 1);
            Mf.Check(Mf.MFCreateSinkWriterFromURL(destination, IntPtr.Zero, attrs, out writer));
            writer.AddStream(outType, out int stream);
            writer.SetInputMediaType(stream, inType, null);
            writer.BeginWriting();

            var canvas = new byte[width * height * 4]; // BGRA, see-through to start with
            byte[]? before = null;
            long time = 0, shownUntil = 0;
            for (int i = 0; i < frames.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var frame = frames[i];
                int fw = (int)frame.Width, fh = (int)frame.Height, x = frame.Page.X, y = frame.Page.Y;
                if (frame.GifDisposeMethod == GifDisposeMethod.Previous) before = (byte[])canvas.Clone();
                using (var pixels = frame.GetPixelsUnsafe())
                {
                    byte[] px = pixels.ToByteArray(PixelMapping.BGRA) ?? throw new InvalidDataException("This GIF is damaged.");
                    Stack(canvas, width, height, px, fw, fh, x, y);
                }

                shownUntil += delays[i] * 100_000L;
                if (time + length / 2 <= shownUntil)
                {
                    var nv12 = Nv12(canvas, width, height, w, h, up, down);
                    while (time + length / 2 <= shownUntil)
                    {
                        var sample = Mf.SampleFrom(nv12);
                        sample.SetSampleTime(time);
                        sample.SetSampleDuration(length);
                        writer.WriteSample(stream, sample);
                        Marshal.ReleaseComObject(sample);
                        time += length;
                    }
                }

                if (frame.GifDisposeMethod == GifDisposeMethod.Background) Clear(canvas, width, height, fw, fh, x, y);
                else if (frame.GifDisposeMethod == GifDisposeMethod.Previous && before is not null) canvas = before;
                fraction?.Invoke(Math.Min(0.99, (i + 1.0) / frames.Count));
            }
            Mf.Check(writer.FinalizeWriting());
            fraction?.Invoke(1);
        }
        finally
        {
            if (writer is not null) Marshal.ReleaseComObject(writer);
            Mf.MFShutdown();
        }
    }

    /// <summary>Draws a frame at its place; its see-through pixels leave what was there.</summary>
    private static void Stack(byte[] canvas, int width, int height, byte[] px, int fw, int fh, int x, int y)
    {
        for (int r = Math.Max(0, -y); r < fh && r + y < height; r++)
            for (int c = Math.Max(0, -x); c < fw && c + x < width; c++)
            {
                int s = (r * fw + c) * 4;
                if (px[s + 3] < 128) continue;
                int d = ((r + y) * width + c + x) * 4;
                canvas[d] = px[s]; canvas[d + 1] = px[s + 1]; canvas[d + 2] = px[s + 2]; canvas[d + 3] = 255;
            }
    }

    private static void Clear(byte[] canvas, int width, int height, int fw, int fh, int x, int y)
    {
        int left = Math.Max(0, x), right = Math.Min(width, x + fw);
        for (int r = Math.Max(0, y); r < Math.Min(height, y + fh) && right > left; r++) Array.Clear(canvas, (r * width + left) * 4, (right - left) * 4);
    }

    /// <summary>The canvas as NV12 (BT.709, 16–235) at the video's size, on white; a spare row or column repeats the edge.</summary>
    private static byte[] Nv12(byte[] canvas, int width, int height, int w, int h, int up, int down)
    {
        var rgb = new byte[w * h * 3];
        for (int y = 0; y < h; y++)
        {
            int sy = Math.Min(height - 1, y * down / up);
            for (int x = 0; x < w; x++)
            {
                int s = (sy * width + Math.Min(width - 1, x * down / up)) * 4, d = (y * w + x) * 3;
                bool solid = canvas[s + 3] != 0;
                rgb[d] = solid ? canvas[s] : (byte)255; rgb[d + 1] = solid ? canvas[s + 1] : (byte)255; rgb[d + 2] = solid ? canvas[s + 2] : (byte)255;
            }
        }
        var o = new byte[w * h + w * (h / 2)];
        for (int i = 0, d = 0; i < w * h; i++, d += 3)
            o[i] = (byte)Math.Clamp(16.5 + 0.0620 * rgb[d] + 0.6142 * rgb[d + 1] + 0.1826 * rgb[d + 2], 16, 235);
        for (int y = 0; y < h; y += 2)
            for (int x = 0; x < w; x += 2)
            {
                int p = (y * w + x) * 3, q = p + w * 3;
                double b = (rgb[p] + rgb[p + 3] + rgb[q] + rgb[q + 3]) / 4.0, g = (rgb[p + 1] + rgb[p + 4] + rgb[q + 1] + rgb[q + 4]) / 4.0, r = (rgb[p + 2] + rgb[p + 5] + rgb[q + 2] + rgb[q + 5]) / 4.0;
                int at = w * h + y / 2 * w + x;
                o[at] = (byte)Math.Clamp(128.5 - 0.1006 * r - 0.3386 * g + 0.4392 * b, 16, 240);
                o[at + 1] = (byte)Math.Clamp(128.5 + 0.4392 * r - 0.3989 * g - 0.0403 * b, 16, 240);
            }
        return o;
    }
}
