using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace OrbitDrop.UI.Peek;

/// <summary>One word Peek read in a picture: its text, where it is (in the picture's pixels) and which line it's on.</summary>
public sealed record PeekWord(string Text, Rect Box, int Line);

/// <summary>
/// Copy text in Peek (0.9.1): reads the words in a photo, screenshot or PDF page with Windows' own text recognition
/// (offline, in the person's Windows languages), and turns a stretch of them back into text.
/// </summary>
public static class PeekText
{
    private static readonly Lazy<OcrEngine?> Engine = new(() =>
    {
        try { return OcrEngine.TryCreateFromUserProfileLanguages(); } catch { return null; }
    });

    /// <summary>Windows can read text here (a language with text recognition is installed).</summary>
    public static bool Available => Engine.Value is not null;

    /// <summary>The words in <paramref name="picture"/>, line by line in reading order; empty when there are none.</summary>
    public static async Task<IReadOnlyList<PeekWord>> ReadAsync(BitmapSource picture, CancellationToken ct = default)
    {
        if (Engine.Value is not { } engine) return [];
        if (!picture.IsFrozen && picture.CanFreeze) picture.Freeze();
        var (pixels, w, h, k) = await Task.Run(() => Pixels(picture), ct);
        ct.ThrowIfCancellationRequested();
        using var bitmap = new SoftwareBitmap(BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Premultiplied);
        bitmap.CopyFromBuffer(pixels.AsBuffer());
        var result = await engine.RecognizeAsync(bitmap);
        ct.ThrowIfCancellationRequested();
        var words = new List<PeekWord>();
        int line = 0;
        foreach (var l in result.Lines)
        {
            foreach (var word in l.Words)
            {
                var r = word.BoundingRect;
                words.Add(new PeekWord(word.Text, new Rect(r.X / k, r.Y / k, r.Width / k, r.Height / k), line));
            }
            line++;
        }
        return words;
    }

    /// <summary>
    /// The picture as BGRA pixels on white (see-through parts would read as black, hiding black text), no bigger than
    /// text recognition takes; <c>k</c> is how much it was scaled down.
    /// </summary>
    internal static (byte[] Pixels, int W, int H, double K) Pixels(BitmapSource picture, int? maxSide = null)
    {
        BitmapSource source = picture;
        double k = 1;
        int max = maxSide ?? (int)OcrEngine.MaxImageDimension;
        if (Math.Max(source.PixelWidth, source.PixelHeight) > max)
        {
            k = (double)max / Math.Max(source.PixelWidth, source.PixelHeight);
            source = new TransformedBitmap(source, new ScaleTransform(k, k));
        }
        if (source.Format != PixelFormats.Pbgra32) source = new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
        int w = source.PixelWidth, h = source.PixelHeight, stride = w * 4;
        var pixels = new byte[stride * h];
        source.CopyPixels(pixels, stride, 0);
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int clear = 255 - pixels[i + 3];
            if (clear == 0) continue;
            pixels[i] = (byte)(pixels[i] + clear);
            pixels[i + 1] = (byte)(pixels[i + 1] + clear);
            pixels[i + 2] = (byte)(pixels[i + 2] + clear);
            pixels[i + 3] = 255;
        }
        return (pixels, w, h, k);
    }

    /// <summary>
    /// The words from <paramref name="from"/> to <paramref name="to"/> (either order) as text: words on a line joined
    /// with spaces (none between Chinese, Japanese or Korean characters), lines with line breaks.
    /// </summary>
    public static string TextOf(IReadOnlyList<PeekWord> words, int from, int to)
    {
        if (words.Count == 0 || from < 0 || to < 0) return "";
        int a = Math.Clamp(Math.Min(from, to), 0, words.Count - 1), b = Math.Clamp(Math.Max(from, to), 0, words.Count - 1);
        var text = new StringBuilder();
        for (int i = a; i <= b; i++)
        {
            if (i > a)
            {
                if (words[i].Line != words[i - 1].Line) text.Append(Environment.NewLine);
                else if (!(Wide(words[i - 1].Text[^1]) && Wide(words[i].Text[0]))) text.Append(' ');
            }
            text.Append(words[i].Text);
        }
        return text.ToString();
    }

    public static string AllText(IReadOnlyList<PeekWord> words) => TextOf(words, 0, words.Count - 1);

    /// <summary>Chinese, Japanese and Korean characters: written without spaces between words.</summary>
    private static bool Wide(char c) => c is >= '぀' and <= 'ヿ' or >= '㐀' and <= '鿿' or >= '가' and <= '힯' or >= '豈' and <= '﫿';

    /// <summary>
    /// The word under <paramref name="p"/> (its box grown by <paramref name="slack"/>), or -1. With
    /// <paramref name="nearest"/>, the closest word when none is under it (dragging past the end of a line).
    /// </summary>
    public static int WordAt(IReadOnlyList<PeekWord> words, Point p, double slack, bool nearest)
    {
        int best = -1;
        double bestDistance = double.MaxValue;
        for (int i = 0; i < words.Count; i++)
        {
            var box = words[i].Box;
            double grow = slack + box.Height * 0.15;
            var hit = new Rect(box.X - grow, box.Y - grow, box.Width + grow * 2, box.Height + grow * 2);
            if (hit.Contains(p)) return i;
            if (!nearest) continue;
            // Lines count more than columns: a point beside a line belongs to that line.
            double dx = p.X < box.Left ? box.Left - p.X : p.X > box.Right ? p.X - box.Right : 0;
            double dy = p.Y < box.Top ? box.Top - p.Y : p.Y > box.Bottom ? p.Y - box.Bottom : 0;
            double distance = dx + dy * 4;
            if (distance < bestDistance) { bestDistance = distance; best = i; }
        }
        return best;
    }
}
