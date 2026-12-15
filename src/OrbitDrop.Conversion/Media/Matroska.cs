using System.Text;

namespace OrbitDrop.Conversion.Media;

/// <summary>
/// The tracks of an MKV or WebM file (Matroska), read from its header: which codec the picture and the sound use.
/// Windows explains a failed MKV no better than "0x80004005", so this says what the file is, and which part
/// (the picture or only the sound) Windows can't read.
/// </summary>
public static class Matroska
{
    public sealed record Track(int Type, string CodecId, byte[] CodecPrivate, uint Width, uint Height, ulong FrameNs);

    public const int VideoTrack = 1, AudioTrack = 2;

    /// <summary>True when the file starts with the EBML signature MKV and WebM share.</summary>
    public static bool Is(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> head = stackalloc byte[4];
            return fs.Read(head) == 4 && head[0] == 0x1A && head[1] == 0x45 && head[2] == 0xDF && head[3] == 0xA3;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>The tracks, or empty when the file isn't Matroska or its track list can't be found in the first 8 MB.</summary>
    public static IReadOnlyList<Track> Tracks(string path)
    {
        if (!Is(path)) return [];
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var data = new byte[(int)Math.Min(fs.Length, 8L * 1024 * 1024)];
            fs.ReadExactly(data);
            return Parse(data);
        }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    /// <summary>Public for tests: the tracks in a file's first bytes.</summary>
    public static IReadOnlyList<Track> Parse(byte[] data)
    {
        var tracks = new List<Track>();
        Walk(data, 0, data.Length, tracks, null);
        return tracks;
    }

    // Element ids (with their length marker bits, as Matroska writes them).
    private const uint Ebml = 0x1A45DFA3, Segment = 0x18538067, Tracks_ = 0x1654AE6B, TrackEntry = 0xAE, Cluster = 0x1F43B675,
        TrackType = 0x83, CodecId = 0x86, CodecPrivate = 0x63A2, Video = 0xE0, PixelWidth = 0xB0, PixelHeight = 0xBA, DefaultDuration = 0x23E383;

    private sealed class Entry { public int Type; public string Codec = ""; public byte[] Private = []; public uint W, H; public ulong FrameNs; }

    /// <returns>False once a cluster (the pictures themselves) is reached: the tracks always come before.</returns>
    private static bool Walk(byte[] d, int at, int end, List<Track> tracks, Entry? entry)
    {
        while (at < end)
        {
            if (!ReadId(d, ref at, out uint id) || !ReadSize(d, ref at, out long size)) return false;
            long stop = size < 0 ? end : Math.Min(end, at + size); // unknown size: to the end of what's read
            int bodyEnd = (int)stop;
            switch (id)
            {
                case Cluster: return false;
                case Ebml: break; // the header: nothing needed
                case Segment or Tracks_:
                    if (!Walk(d, at, bodyEnd, tracks, null)) return false;
                    if (id == Tracks_) return false; // all tracks read
                    break;
                case TrackEntry:
                {
                    var e = new Entry();
                    Walk(d, at, bodyEnd, tracks, e);
                    tracks.Add(new Track(e.Type, e.Codec, e.Private, e.W, e.H, e.FrameNs));
                    break;
                }
                case Video when entry is not null: Walk(d, at, bodyEnd, tracks, entry); break;
                case TrackType when entry is not null: entry.Type = (int)UInt(d, at, bodyEnd); break;
                case CodecId when entry is not null: entry.Codec = Encoding.ASCII.GetString(d, at, bodyEnd - at).TrimEnd('\0'); break;
                case CodecPrivate when entry is not null: entry.Private = d[at..bodyEnd]; break;
                case PixelWidth when entry is not null: entry.W = (uint)UInt(d, at, bodyEnd); break;
                case PixelHeight when entry is not null: entry.H = (uint)UInt(d, at, bodyEnd); break;
                case DefaultDuration when entry is not null: entry.FrameNs = UInt(d, at, bodyEnd); break;
            }
            if (size < 0) return true; // an element of unknown size runs to the end: nothing after it at this level
            at = bodyEnd;
        }
        return true;
    }

    private static bool ReadId(byte[] d, ref int at, out uint id)
    {
        id = 0;
        if (at >= d.Length) return false;
        int length = Leading(d[at]);
        if (length is < 1 or > 4 || at + length > d.Length) return false;
        for (int i = 0; i < length; i++) id = (id << 8) | d[at + i];
        at += length;
        return true;
    }

    /// <param name="size">-1 for "unknown" (all value bits set), which live recordings write.</param>
    private static bool ReadSize(byte[] d, ref int at, out long size)
    {
        size = 0;
        if (at >= d.Length) return false;
        int length = Leading(d[at]);
        if (length is < 1 or > 8 || at + length > d.Length) return false;
        long value = d[at] & (0xFF >> length);
        bool allOnes = value == (0xFF >> length);
        for (int i = 1; i < length; i++) { value = (value << 8) | d[at + i]; allOnes &= d[at + i] == 0xFF; }
        at += length;
        size = allOnes ? -1 : value;
        return true;
    }

    private static int Leading(byte b)
    {
        for (int i = 0; i < 8; i++) if ((b & (0x80 >> i)) != 0) return i + 1;
        return 0;
    }

    private static ulong UInt(byte[] d, int from, int to)
    {
        ulong v = 0;
        for (int i = from; i < to && i < from + 8; i++) v = (v << 8) | d[i];
        return v;
    }

    // ------------------------------------------------------------------ for people

    /// <summary>The picture's format, with the ones Windows has no decoder for marked unsupported.</summary>
    public static VideoFormat? DescribeVideo(Track t)
    {
        string c = t.CodecId;
        if (c == "V_MPEG4/ISO/AVC")
        {
            int profile = t.CodecPrivate.Length > 1 ? t.CodecPrivate[1] : 0; // avcC: version, then the profile
            return profile switch
            {
                110 => new("H.264 (10-bit)", c, true),
                122 => new("H.264 (4:2:2 colour)", c, true),
                244 => new("H.264 (4:4:4 colour)", c, true),
                _ => new("H.264", c, false),
            };
        }
        if (c.StartsWith("V_MPEGH/ISO/HEVC", StringComparison.Ordinal)) return new("HEVC (H.265)", c, false);
        if (c.StartsWith("V_MPEG4/ISO/", StringComparison.Ordinal)) return new("MPEG-4 Part 2", c, false);
        if (c == "V_MS/VFW/FOURCC" && t.CodecPrivate.Length >= 20)
        {
            // A BITMAPINFOHEADER: the codec's four letters are at byte 16.
            string four = Encoding.ASCII.GetString(t.CodecPrivate, 16, 4);
            return four.ToUpperInvariant() switch
            {
                "XVID" or "DIVX" or "DX50" or "FMP4" or "MP4V" => new("MPEG-4 Part 2", four, false),
                "MJPG" => new("Motion JPEG", four, true),
                "H264" or "AVC1" or "X264" => new("H.264", four, false),
                "WMV3" or "WVC1" => new("Windows Media Video", four, false),
                _ => new($"an old Windows format ({four.Trim()})", four, true),
            };
        }
        return c switch
        {
            "V_VP8" => new("VP8", c, false),
            "V_VP9" => new("VP9", c, false),
            "V_AV1" => new("AV1", c, false),
            "V_MPEG2" => new("MPEG-2", c, false),
            "V_MPEG1" => new("MPEG-1", c, false),
            "V_MJPEG" => new("Motion JPEG", c, true),
            "V_PRORES" => new("Apple ProRes", c, true),
            "V_FFV1" => new("FFV1", c, true),
            "V_THEORA" => new("Theora", c, true),
            "V_UNCOMPRESSED" => new("uncompressed video", c, true),
            _ when c.StartsWith("V_REAL/", StringComparison.Ordinal) => new("RealVideo", c, true),
            _ when c.Length > 2 => new(c[2..], c, false),
            _ => null,
        };
    }

    /// <summary>The sound's name when Windows can't read it (DTS, Dolby TrueHD…); null when it can.</summary>
    public static string? UnreadableSound(Track t) => t.CodecId switch
    {
        var c when c.StartsWith("A_DTS", StringComparison.Ordinal) => "DTS",
        "A_TRUEHD" or "A_MLP" => "Dolby TrueHD",
        var c when c.StartsWith("A_REAL/", StringComparison.Ordinal) => "RealAudio",
        "A_WAVPACK4" => "WavPack",
        "A_TTA1" => "TTA",
        _ => null,
    };

    /// <summary>The first video track's format, or null.</summary>
    public static VideoFormat? VideoOf(string path) =>
        Tracks(path).FirstOrDefault(t => t.Type == VideoTrack) is { } v ? DescribeVideo(v) : null;

    /// <summary>The name of the first sound track's format when Windows can't read it; null otherwise.</summary>
    public static string? UnreadableSound(string path) =>
        Tracks(path).FirstOrDefault(t => t.Type == AudioTrack) is { } a ? UnreadableSound(a) : null;

    /// <summary>
    /// The picture's frame rate from the file's own header (0 when it doesn't say). Windows' MKV reader reports half
    /// the real rate, so a 60 fps recording came out at 30 with every other frame gone.
    /// </summary>
    public static double FrameRate(string path) =>
        Tracks(path).FirstOrDefault(t => t.Type == VideoTrack) is { FrameNs: > 0 } v && 1e9 / v.FrameNs is var fps and > 1 and < 1000
            ? Math.Round(fps, 3) : 0;
}
