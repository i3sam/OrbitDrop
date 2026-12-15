using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageMagick;
using OrbitDrop.Conversion.Media;
using OrbitDrop.Core;
using Windows.Media.Editing;
using Windows.Storage;

namespace OrbitDrop.Tests;

/// <summary>1.0.1 · Animated GIF → MP4: the GIF's own timing, its stacked and see-through frames, and odd or tiny sizes.</summary>
public sealed class GifToVideoTests
{
    /// <summary>A GIF of plain colours; delays in hundredths of a second.</summary>
    private static string Make(TempFolder t, string name, uint w, uint h, params (string Colour, uint Delay)[] frames)
    {
        using var gif = new MagickImageCollection();
        foreach (var (colour, delay) in frames)
            gif.Add(new MagickImage(new MagickColor(colour), w, h) { AnimationDelay = delay, AnimationTicksPerSecond = 100 });
        string path = t.File(name);
        gif.Write(path, MagickFormat.Gif);
        return path;
    }

    private static async Task<(double Seconds, uint W, uint H)> Info(string mp4)
    {
        var file = await StorageFile.GetFileFromPathAsync(mp4);
        var p = await file.Properties.GetVideoPropertiesAsync();
        return (p.Duration.TotalSeconds, p.Width, p.Height);
    }

    /// <summary>The colour in the middle of the picture at a moment of the video.</summary>
    private static async Task<(int R, int G, int B)> ColourAt(string mp4, double seconds, double fx = 0.5, double fy = 0.5)
    {
        var file = await StorageFile.GetFileFromPathAsync(mp4);
        var composition = new MediaComposition();
        composition.Clips.Add(await MediaClip.CreateFromFileAsync(file));
        using var thumb = await composition.GetThumbnailAsync(TimeSpan.FromSeconds(seconds), 0, 0, VideoFramePrecision.NearestFrame);
        using var ms = new MemoryStream();
        await thumb.AsStreamForRead().CopyToAsync(ms);
        ms.Position = 0;
        var frame = new FormatConvertedBitmap(BitmapDecoder.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgr32, null, 0);
        var px = new byte[4];
        frame.CopyPixels(new System.Windows.Int32Rect((int)(frame.PixelWidth * fx), (int)(frame.PixelHeight * fy), 1, 1), px, 4, 0);
        return (px[2], px[1], px[0]);
    }

    private static void Near((int R, int G, int B) got, int r, int g, int b) =>
        Assert.True(Math.Abs(got.R - r) < 28 && Math.Abs(got.G - g) < 28 && Math.Abs(got.B - b) < 28, $"got {got}, wanted ({r}, {g}, {b})");

    [MediaFact]
    public async Task Gif_becomes_an_mp4_with_the_same_timing_and_colours()
    {
        using var t = new TempFolder();
        string gif = Make(t, "party & friends (final).gif", 320, 240, ("#E02020", 50), ("#20A040", 100), ("#2040E0", 50));
        var o = Assert.Single(await Runner.Run(new MediaEditingProvider(), "convert.gif.mp4", gif));
        Assert.True(o.Status == OutcomeStatus.Succeeded, o.Message);
        Assert.Equal(t.File("party & friends (final).mp4"), o.Output);
        Assert.Null(MediaFoundationProvider.ValidateContainer(o.Output!, ".mp4"));
        var (seconds, w, h) = await Info(o.Output!);
        Assert.InRange(seconds, 1.9, 2.1);
        Assert.Equal((320u, 240u), (w, h));
        Near(await ColourAt(o.Output!, 0.25), 0xE0, 0x20, 0x20);
        Near(await ColourAt(o.Output!, 1.0), 0x20, 0xA0, 0x40);
        Near(await ColourAt(o.Output!, 1.75), 0x20, 0x40, 0xE0);
    }

    [MediaFact]
    public async Task Odd_and_tiny_sizes_work()
    {
        using var t = new TempFolder();
        var odd = Assert.Single(await Runner.Run(new MediaEditingProvider(), "convert.gif.mp4", Make(t, "odd.gif", 321, 199, ("#E02020", 20), ("#2040E0", 20))));
        Assert.True(odd.Status == OutcomeStatus.Succeeded, odd.Message);
        var (_, w, h) = await Info(odd.Output!);
        Assert.Equal((322u, 200u), (w, h));
        var tiny = Assert.Single(await Runner.Run(new MediaEditingProvider(), "convert.gif.mp4", Make(t, "emoji.gif", 28, 28, ("#E02020", 20), ("#2040E0", 20))));
        Assert.True(tiny.Status == OutcomeStatus.Succeeded, tiny.Message);
        Near(await ColourAt(tiny.Output!, 0.1), 0xE0, 0x20, 0x20);
    }

    [MediaFact]
    public async Task Frames_stack_and_see_through_parts_are_white()
    {
        using var t = new TempFolder();
        using var gif = new MagickImageCollection();
        // A see-through canvas with a red square in the corner; then a small blue one further in, stacked on top of it.
        var first = new MagickImage(MagickColors.Transparent, 200, 200) { AnimationDelay = 50, GifDisposeMethod = GifDisposeMethod.None };
        using (var red = new MagickImage(new MagickColor("#E02020"), 80, 80)) first.Composite(red, 0, 0, CompositeOperator.Over);
        var second = new MagickImage(new MagickColor("#2040E0"), 60, 60) { AnimationDelay = 50, GifDisposeMethod = GifDisposeMethod.None, Page = new MagickGeometry(120, 120, 200, 200) };
        gif.Add(first); gif.Add(second);
        string path = t.File("stack.gif");
        gif.Write(path, MagickFormat.Gif);

        var o = Assert.Single(await Runner.Run(new MediaEditingProvider(), "convert.gif.mp4", path));
        Assert.True(o.Status == OutcomeStatus.Succeeded, o.Message);
        Near(await ColourAt(o.Output!, 0.25, 0.75, 0.75), 255, 255, 255);
        Near(await ColourAt(o.Output!, 0.75, 0.75, 0.75), 0x20, 0x40, 0xE0);
        Near(await ColourAt(o.Output!, 0.75, 0.2, 0.2), 0xE0, 0x20, 0x20); // still there under the second frame
    }

    [Fact]
    public void Only_animated_gifs_offer_it()
    {
        using var t = new TempFolder();
        string moving = Make(t, "moving.gif", 40, 40, ("#E02020", 10), ("#2040E0", 10)), still = Make(t, "still.gif", 40, 40, ("#E02020", 10));
        string fake = t.File("fake.gif"); File.WriteAllText(fake, "not a GIF at all");
        bool Offers(params string[] files) => new MediaEditingProvider().GetOperations(new FileSet(files), OperationMode.Convert).Any(d => d.Id == "convert.gif.mp4");
        Assert.True(GifToVideo.IsAnimated(moving));
        Assert.True(Offers(moving));
        Assert.False(Offers(still));
        Assert.False(Offers(fake));
        Assert.False(Offers(moving, still));
    }

    [Theory]
    [InlineData(new[] { 10, 10 }, 1_000_000)] // 10 fps
    [InlineData(new[] { 4, 4, 4 }, 400_000)]  // 25 fps
    [InlineData(new[] { 50, 100 }, 1_000_000)] // half seconds: 10 fps, pictures repeated
    [InlineData(new[] { 3, 4 }, 200_000)]     // no common rate up to 50 fps: 50
    public void The_frame_rate_fits_the_gif(int[] delays, long length) => Assert.Equal(length, GifToVideo.FrameLength(delays));

    [Fact]
    public void No_delay_plays_like_a_browser() { Assert.Equal(10, GifToVideo.Shown(0)); Assert.Equal(10, GifToVideo.Shown(1)); Assert.Equal(2, GifToVideo.Shown(2)); }

    /// <summary>
    /// 12-11 (owner: "it exports and the gif is frozen, it's not moving like the original"): the Editor's GIF round trip,
    /// GIF → MP4 (to edit) → GIF, keeps the movement: the frames change colour when the original's did, at its timing.
    /// </summary>
    [MediaFact]
    public async Task Gif_round_trip_through_the_editor_keeps_moving()
    {
        using var t = new TempFolder();
        string gif = Make(t, "dance (edited).gif", 336, 400, ("#E02020", 70), ("#20A040", 70), ("#2040E0", 70), ("#E0C020", 35));
        var mp4 = Assert.Single(await Runner.Run(new MediaEditingProvider(), "convert.gif.mp4", gif));
        Assert.True(mp4.Status == OutcomeStatus.Succeeded, mp4.Message);
        File.Move(gif, t.File("original.gif"));
        var back = Assert.Single(await Runner.Run(new MediaEditingProvider(), "convert.video.gif", mp4.Output!));
        Assert.True(back.Status == OutcomeStatus.Succeeded, back.Message);

        using var frames = new MagickImageCollection(back.Output!);
        frames.Coalesce();
        Assert.InRange(frames.Count, 22, 26); // 2.45 s at 10 frames a second
        (int R, int G, int B) Mid(int i) { var p = frames[i].GetPixels().GetPixel((int)frames[i].Width / 2, (int)frames[i].Height / 2).ToColor()!; return (p.R, p.G, p.B); } // Q8: 0–255
        Near(Mid(3), 0xE0, 0x20, 0x20);   // 0.3 s: red
        Near(Mid(10), 0x20, 0xA0, 0x40);  // 1.0 s: green
        Near(Mid(17), 0x20, 0x40, 0xE0);  // 1.7 s: blue
        Near(Mid(frames.Count - 1), 0xE0, 0xC0, 0x20); // the end: yellow
        Assert.Equal(((uint)336, (uint)400), (frames[0].Width, frames[0].Height)); // under 480 on each side: its own size
    }
}
