using OrbitDrop.Conversion.Media;
using OrbitDrop.Core;

namespace OrbitDrop.Tests;

/// <summary>
/// 0.9.5 · Bug report: "video tools malfunctioning with MKV videos" (trim and convert to MP4). Windows reports no size
/// or frame rate for MKVs (and half the real frame rate through Media Foundation), can't read DTS or TrueHD sound, and
/// gives only a code for 10-bit H.264.
/// </summary>
public class MkvTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private static async Task<FileOutcome> Run(string id, string source, object? input = null)
    {
        var provider = new MediaFoundationProvider();
        var files = new FileSet([source]);
        var op = Enum.GetValues<OperationMode>().SelectMany(m => provider.GetOperations(files, m)).Single(d => d.Id == id);
        var c = new Collector();
        await provider.ExecuteAsync(op, files, Ctx.Default() with { Input = input }, c, CancellationToken.None);
        return Assert.Single(c.Outcomes);
    }

    private static string Copy(TempFolder t, string fixture)
    {
        string dst = t.File(fixture);
        File.Copy(Fixture(fixture), dst);
        return dst;
    }

    [Fact]
    public void Reads_the_tracks_of_an_mkv()
    {
        var tracks = Matroska.Tracks(Fixture("film-dts-60fps.mkv"));
        var video = Assert.Single(tracks, t => t.Type == Matroska.VideoTrack);
        Assert.Equal("V_MPEG4/ISO/AVC", video.CodecId);
        Assert.Equal((1280u, 720u), (video.Width, video.Height));
        Assert.Equal(60, Matroska.FrameRate(Fixture("film-dts-60fps.mkv")), 1);
        Assert.Equal("DTS", Matroska.UnreadableSound(Fixture("film-dts-60fps.mkv")));
        Assert.Null(Matroska.UnreadableSound(Fixture("anime-10bit.mkv"))); // AAC is fine
        Assert.Equal("H.264 (10-bit)", VideoFormat.Describe(Fixture("anime-10bit.mkv"))?.Name);
        Assert.True(VideoFormat.Describe(Fixture("anime-10bit.mkv"))?.Unsupported);
        Assert.Empty(Matroska.Tracks(Fixture("testpattern.mp4"))); // not Matroska
    }

    [MediaFact]
    public async Task A_film_with_dts_sound_still_becomes_an_mp4_and_says_why_it_is_silent()
    {
        using var t = new TempFolder();
        var o = await Run("convert.media.mp4", Copy(t, "film-dts-60fps.mkv"));
        Assert.Equal(OutcomeStatus.Succeeded, o.Status);
        Assert.Contains("DTS", o.Message);
        var made = VideoProbe.Read(o.Output!);
        Assert.Equal((1280u, 720u), (made.Width, made.Height));
        Assert.Equal(60, made.Fps, 0); // Windows' MKV reader says 30, and every other frame went
    }

    [MediaFact]
    public async Task Extracting_dts_sound_says_what_it_is()
    {
        using var t = new TempFolder();
        var o = await Run("convert.media.mp3", Copy(t, "film-dts-60fps.mkv"));
        Assert.Equal(OutcomeStatus.Failed, o.Status);
        Assert.Equal("This video's sound is DTS, which Windows can't read.", o.Message);
    }

    [MediaFact]
    public async Task Compress_and_trim_keep_an_mkvs_shape_and_frame_rate()
    {
        using var t = new TempFolder();
        string src = Copy(t, "film-dts-60fps.mkv");
        var small = await Run("tool.video.compress.480", src);
        Assert.Equal(OutcomeStatus.Succeeded, small.Status);
        var s = VideoProbe.Read(small.Output!);
        Assert.Equal((852u, 480u), (s.Width, s.Height)); // used to stay 1280 × 720: Windows gave the size as 0 × 0
        Assert.Equal(60, s.Fps, 0);

        var trimmed = await Run(MediaFoundationProvider.TrimId, src, new TrimRange(TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(800)));
        Assert.Equal(OutcomeStatus.Succeeded, trimmed.Status);
        var tr = VideoProbe.Read(trimmed.Output!);
        Assert.Equal((1280u, 720u), (tr.Width, tr.Height)); // used to become 720p's default shape
        Assert.Equal(60, tr.Fps, 0);
    }

    [MediaFact]
    public async Task Ten_bit_h264_in_an_mkv_says_why_instead_of_a_code()
    {
        using var t = new TempFolder();
        var o = await Run("convert.media.mp4", Copy(t, "anime-10bit.mkv"));
        Assert.Equal(OutcomeStatus.Failed, o.Status);
        Assert.Equal("This video is stored as H.264 (10-bit), which Windows can't convert.", o.Message);
    }

    [MediaFact]
    public async Task A_real_world_film_name_works()
    {
        // Media Foundation opens files by URL: '#', '%' and '&' must not cut the name short.
        using var t = new TempFolder();
        string src = t.File("Tom & Jerry's Film #1 (2024) 100% [1080p] — Director's Cut.mkv");
        File.Copy(Fixture("film-dts-60fps.mkv"), src);
        var o = await Run("tool.video.compress.480", src);
        Assert.Equal(OutcomeStatus.Succeeded, o.Status);
        Assert.Equal((852u, 480u), (VideoProbe.Read(o.Output!).Width, VideoProbe.Read(o.Output!).Height));
        Assert.Equal(60, Matroska.FrameRate(src), 1);
    }
}
