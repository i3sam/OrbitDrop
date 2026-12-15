using ImageMagick;
using ImageMagick.Drawing;
using OrbitDrop.Conversion;
using OrbitDrop.Conversion.Imaging;
using OrbitDrop.Core;
using Xunit;

namespace OrbitDrop.Tests;

/// <summary>0.9.4: more image formats (DDS, TGA, PSD, EXR, HDR, QOI, JPEG 2000 and older ones), through Magick.NET.</summary>
public class MoreFormatsTests
{
    private static List<string> Ids(params string[] files) =>
        new ImageConversionProvider().GetOperations(new FileSet(files), OperationMode.Convert).Select(o => o.Id).ToList();

    [Fact]
    public void Game_and_3D_formats_are_made_from_the_More_slice()
    {
        var ops = new ImageConversionProvider().GetOperations(new FileSet(["photo.png"]), OperationMode.Convert).ToList();
        var more = ops.Where(o => o.Group?.Id == "image.more-formats").Select(o => o.Label).ToList();
        Assert.Equal(["DDS", "TGA", "QOI", "JP2"], more);
        Assert.DoesNotContain("convert.image.dds", Ids("texture.dds")); // already DDS
        Assert.Contains("convert.image.png", Ids("texture.dds", "sprite.tga"));
    }

    [Theory]
    [InlineData(".dds")] [InlineData(".tga")] [InlineData(".targa")] [InlineData(".psd")] [InlineData(".psb")] [InlineData(".exr")]
    [InlineData(".hdr")] [InlineData(".qoi")] [InlineData(".jp2")] [InlineData(".j2k")] [InlineData(".pcx")] [InlineData(".sgi")]
    [InlineData(".ppm")] [InlineData(".pgm")] [InlineData(".pbm")] [InlineData(".pam")] [InlineData(".pfm")] [InlineData(".xpm")]
    [InlineData(".xbm")] [InlineData(".wbmp")] [InlineData(".dpx")] [InlineData(".fits")] [InlineData(".ff")] [InlineData(".ras")]
    public async Task Each_format_opens_and_converts_to_png(string ext)
    {
        using var t = new TempFolder();
        string file = t.File("Game texture & co" + ext);
        // A real file in that format, written by Magick.NET.
        using (var image = new MagickImage(MagickColors.Orange, 64, 48))
        {
            image.Draw(new Drawables().FillColor(MagickColors.Blue).Rectangle(8, 8, 40, 30));
            image.Write(file, MagickCodec.Inputs[ext].Format);
        }
        Assert.True(WicImageCodec.IsSupportedInput(file));
        var o = Assert.Single(await Runner.Run(new ImageConversionProvider(), "convert.image.png", file));
        Assert.True(o.Status == OutcomeStatus.Succeeded, o.Message);
        await StaWorker.RunAsync(() =>
        {
            var png = WicImageCodec.Load(o.Output!);
            Assert.Equal((64, 48), (png.PixelWidth, png.PixelHeight));
        });
    }

    [Theory]
    [InlineData("dds")] [InlineData("tga")] [InlineData("qoi")] [InlineData("jp2")]
    public async Task A_png_with_transparency_becomes_each_new_format_and_reads_back(string target)
    {
        using var t = new TempFolder();
        string png = t.Image("sprite.png", 64, 64, hole: true);
        var o = Assert.Single(await Runner.Run(new ImageConversionProvider(), "convert.image." + target, png));
        Assert.True(o.Status == OutcomeStatus.Succeeded, o.Message);
        Assert.Equal(t.File("sprite." + target), o.Output);
        await StaWorker.RunAsync(() =>
        {
            var back = WicImageCodec.Load(o.Output!);
            Assert.Equal((64, 64), (back.PixelWidth, back.PixelHeight));
            var px = WicImageCodec.Pixels(back);
            Assert.True(px[(32 * 64 + 32) * 4 + 3] < 40, "the hole stays see-through");
            Assert.Equal(255, px[3]);
        });
    }

    [Fact]
    public async Task A_damaged_file_says_so()
    {
        using var t = new TempFolder();
        string bad = t.File("broken.dds");
        File.WriteAllBytes(bad, [1, 2, 3, 4, 5]);
        var o = Assert.Single(await Runner.Run(new ImageConversionProvider(), "convert.image.png", bad));
        Assert.Equal(OutcomeStatus.Failed, o.Status);
        Assert.False(string.IsNullOrWhiteSpace(o.Message));
    }
}

/// <summary>Found by the 0.9.4 format test (557 conversions): GIF's soft edges and tiny WebPs.</summary>
public class GifAndSmallWebpTests
{
    private static System.Windows.Media.Imaging.BitmapSource Pixels(int w, int h, Func<int, int, (byte B, byte G, byte R, byte A)> at)
    {
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var (b, g, r, a) = at(x, y);
                int i = (y * w + x) * 4;
                px[i] = b; px[i + 1] = g; px[i + 2] = r; px[i + 3] = a;
            }
        var img = System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, px, w * 4);
        img.Freeze();
        return img;
    }

    [Fact]
    public async Task Gif_soft_edges_become_clear_or_solid_without_hidden_colours()
    {
        await StaWorker.RunAsync(() =>
        {
            // Left half: barely visible (alpha 40) over a hidden olive colour; right half: mostly visible red (alpha 200).
            var src = Pixels(8, 4, (x, _) => x < 4 ? ((byte)0, (byte)128, (byte)128, (byte)40) : ((byte)0, (byte)0, (byte)255, (byte)200));
            var px = WicImageCodec.Pixels(WicImageCodec.GifEdges(src));
            Assert.Equal(0, px[3]);                // see-through stays see-through, not olive
            Assert.Equal(255, px[4 * 4 + 3]);      // mostly visible becomes solid
            Assert.Equal(255, px[4 * 4 + 2]);      // red stays red
            Assert.InRange(px[4 * 4 + 1], 50, 60); // mixed with white as it looked (255 · 55/255)
        });
    }

    [Fact]
    public async Task A_small_icon_becomes_a_lossless_webp()
    {
        await StaWorker.RunAsync(() =>
        {
            var icon = Pixels(24, 24, (x, y) => x == y ? ((byte)0, (byte)0, (byte)230, (byte)255) : x > y ? ((byte)90, (byte)110, (byte)100, (byte)255) : ((byte)0, (byte)0, (byte)0, (byte)0));
            using var ms = new MemoryStream();
            WebpCodec.Encode(icon, ms, 85);
            string file = Path.Combine(Path.GetTempPath(), $"od-icon-{Guid.NewGuid():N}.webp");
            File.WriteAllBytes(file, ms.ToArray());
            try { Assert.Equal(WicImageCodec.Pixels(icon), WicImageCodec.Pixels(WebpCodec.TryDecode(file)!)); }
            finally { File.Delete(file); }
        });
    }
}
