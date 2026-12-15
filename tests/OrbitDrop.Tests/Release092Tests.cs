using OrbitDrop.Conversion.Imaging;

namespace OrbitDrop.Tests;

/// <summary>0.9.2: fixes and features from user emails (AVIF transparency, voice notes, copy instead of save, paste as a file).</summary>
public sealed class Release092Tests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    // ------------------------------------------------------------------ AVIF keeps its transparency

    [Fact]
    public void Avif_is_read_with_its_transparency()
    {
        var image = WicImageCodec.Load(Fixture("transparent-square.avif"));
        Assert.Equal(256, image.PixelWidth);
        var px = WicImageCodec.Pixels(image);
        byte Alpha(int x, int y) => px[(y * image.PixelWidth + x) * 4 + 3];
        Assert.Equal(0, Alpha(5, 5));       // the transparent corner stays transparent (Windows' reader made it opaque black)
        Assert.Equal(255, Alpha(128, 128)); // the square stays solid
        Assert.True(px[(128 * image.PixelWidth + 128) * 4 + 2] > 240); // and red
    }

    [Fact]
    public void Avif_is_accepted_without_the_store_extension()
    {
        Assert.True(WicImageCodec.IsSupportedInput("photo.avif"));
        Assert.True(WicImageCodec.FormatOf("photo.avif")!.SupportsAlpha);
    }
}
