using System.Runtime.InteropServices;

namespace OrbitDrop.Conversion.Media;

/// <summary>
/// Reads a video with Media Foundation's Source Reader (part of Windows), hands each NV12 frame to the caller, and writes
/// H.264 + AAC again with the Sink Writer, by the graphics card when it can. Used by Make a GIF and the BPM reader.
/// </summary>
public static class SpeedUp
{
    /// <param name="frame">1.0: changes each NV12 frame (tightly packed, the source's size) into one of <paramref name="outWidth"/> ×
    /// <paramref name="outHeight"/> (Make it a Reel); null keeps the frames as they are.</param>
    public static void Run(string source, string destination, double speed, Action<double>? fraction, CancellationToken ct,
        Func<byte[], int, int, byte[]>? frame = null, int outWidth = 0, int outHeight = 0,
        Func<byte[], int, int, long, byte[]>? timedFrame = null, Action<short[], int, int>? sound = null, Func<int, int, (int W, int H)>? sizeFor = null, bool alwaysSound = false)
    {
        Mf.Check(Mf.MFStartup(0x00020070, 0));
        IMFSourceReader? reader = null;
        IMFSinkWriter? writer = null;
        try
        {
            Mf.Check(Mf.MFCreateAttributes(out var readerAttrs, 2));
            readerAttrs.SetUINT32(Mf.MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, 1);
            readerAttrs.SetUINT32(Mf.MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING, 1); // lets the reader hand over NV12
            Mf.Check(Mf.MFCreateSourceReaderFromURL(source, readerAttrs, out reader));
            reader.SetStreamSelection(Mf.AllStreams, false);

            // --- The video: its size and frame rate (from the stream, or, when an MP4 leaves it out, its first frames).
            // (The stream is selected only once the sound has been read, so its frames don't pile up meanwhile.)
            reader.GetNativeMediaType(Mf.FirstVideo, 0, out var nativeVideo);
            if (nativeVideo.GetUINT64(Mf.MF_MT_FRAME_SIZE, out ulong frameSize) != 0 || frameSize == 0)
                throw new InvalidDataException("Windows couldn't read this video's size.");
            long frameLength = Matroska.FrameRate(source) is > 0 and var own ? (long)Math.Round(10_000_000 / own) : 0; // Windows halves an MKV's rate
            if (frameLength == 0 && nativeVideo.GetUINT64(Mf.MF_MT_FRAME_RATE, out ulong rate) == 0 && rate >> 32 > 0 && (rate & 0xFFFFFFFF) > 0)
                frameLength = (long)(10_000_000.0 * (rate & 0xFFFFFFFF) / (rate >> 32));
            if (frameLength <= 0) frameLength = ProbeFrameLength(source, readerAttrs);
            if (frameLength <= 0) frameLength = 333_333; // 30 fps
            ulong fpsMilli = (ulong)Math.Round(10_000_000_000.0 / frameLength); // frames per 1000 s
            long sourceLength = Mf.Duration(reader);
            // About the source's own bitrate (the sound takes a little), so the picture looks as good as before.
            bool changes = frame is not null || timedFrame is not null;
            if (sizeFor is not null) (outWidth, outHeight) = sizeFor((int)(frameSize >> 32), (int)(frameSize & 0xFFFFFFFF));
            ulong outSize = changes && outWidth > 0 ? ((ulong)outWidth << 32) | (uint)outHeight : frameSize;
            uint bitrate = frame is not null ? 10_000_000 : sourceLength > 0
                ? (uint)Math.Clamp(new FileInfo(source).Length * 8.0 / (sourceLength / 10_000_000.0) - 160_000, 1_500_000, 40_000_000)
                : 8_000_000;
            if (timedFrame is not null) bitrate = Math.Max(bitrate, outSize >> 32 >= 1000 ? 8_000_000u : 5_000_000u); // grain and blur need room

            // The reader hands over plain NV12 frames; the writer takes those and makes H.264.
            Mf.Check(Mf.MFCreateMediaType(out var nv12));
            nv12.SetGUID(Mf.MF_MT_MAJOR_TYPE, Mf.MFMediaType_Video);
            nv12.SetGUID(Mf.MF_MT_SUBTYPE, Mf.MFVideoFormat_NV12);
            // Exactly the picture's size: decoders work in blocks of 16 (1080 → 1088), and those extra rows would show.
            nv12.SetUINT64(Mf.MF_MT_FRAME_SIZE, frameSize);
            Mf.Check(Mf.MFCreateMediaType(out var outVideo));
            outVideo.SetGUID(Mf.MF_MT_MAJOR_TYPE, Mf.MFMediaType_Video);
            outVideo.SetGUID(Mf.MF_MT_SUBTYPE, Mf.MFVideoFormat_H264);
            outVideo.SetUINT32(Mf.MF_MT_AVG_BITRATE, bitrate);
            outVideo.SetUINT64(Mf.MF_MT_FRAME_SIZE, outSize);
            outVideo.SetUINT64(Mf.MF_MT_FRAME_RATE, (fpsMilli << 32) | 1000);
            outVideo.SetUINT64(Mf.MF_MT_PIXEL_ASPECT_RATIO, (1UL << 32) | 1);
            outVideo.SetUINT32(Mf.MF_MT_INTERLACE_MODE, 2); // progressive

            // --- The sound (if any), decoded to 16-bit PCM at 48 kHz stereo, which Windows' AAC encoder takes.
            short[]? pcm = null;
            int sampleRate = 48000, channels = 2;
            if (reader.SetStreamSelectionSafe(Mf.FirstAudio, true))
            {
                Mf.Check(Mf.MFCreateMediaType(out var wantPcm));
                wantPcm.SetGUID(Mf.MF_MT_MAJOR_TYPE, Mf.MFMediaType_Audio);
                wantPcm.SetGUID(Mf.MF_MT_SUBTYPE, Mf.MFAudioFormat_PCM);
                wantPcm.SetUINT32(Mf.MF_MT_AUDIO_BITS_PER_SAMPLE, 16);
                wantPcm.SetUINT32(Mf.MF_MT_AUDIO_SAMPLES_PER_SECOND, 48000);
                wantPcm.SetUINT32(Mf.MF_MT_AUDIO_NUM_CHANNELS, 2);
                if (reader.SetCurrentMediaTypeSafe(Mf.FirstAudio, wantPcm))
                {
                    reader.GetCurrentMediaType(Mf.FirstAudio, out var got);
                    got.GetUINT32(Mf.MF_MT_AUDIO_SAMPLES_PER_SECOND, out uint r);
                    got.GetUINT32(Mf.MF_MT_AUDIO_NUM_CHANNELS, out uint c);
                    if (r is 44100 or 48000 && c is 1 or 2)
                    {
                        sampleRate = (int)r; channels = (int)c;
                        pcm = ReadAllPcm(reader, ct);
                    }
                }
                // A fresh reader for the pictures, from the start (simpler and surer than seeking back).
                Marshal.ReleaseComObject(reader);
                Mf.Check(Mf.MFCreateSourceReaderFromURL(source, readerAttrs, out reader));
                reader.SetStreamSelection(Mf.AllStreams, false);
            }
            // A video without sound that gets music: silence to mix it into.
            if (pcm is not { Length: > 0 } && alwaysSound && sourceLength > 0)
            {
                sampleRate = 48000; channels = 2;
                pcm = new short[(long)(sourceLength / 10_000_000.0 / speed * sampleRate) * channels];
            }
            if (pcm is { Length: > 0 }) sound?.Invoke(pcm, channels, sampleRate);

            // --- The new file: the video encoded as H.264, the sound as AAC.
            reader.SetStreamSelection(Mf.FirstVideo, true);
            reader.SetCurrentMediaType(Mf.FirstVideo, IntPtr.Zero, nv12);
            reader.GetCurrentMediaType(Mf.FirstVideo, out var decoded);
            int width = (int)(frameSize >> 32), height = (int)(frameSize & 0xFFFFFFFF);
            int stride = decoded.GetUINT32(Mf.MF_MT_DEFAULT_STRIDE, out uint ds) == 0 && (int)ds >= width ? (int)ds : width;
            // What the writer gets: tightly packed NV12 at exactly the picture's size (see Repack).
            Mf.Check(Mf.MFCreateMediaType(out var packed));
            packed.SetGUID(Mf.MF_MT_MAJOR_TYPE, Mf.MFMediaType_Video);
            packed.SetGUID(Mf.MF_MT_SUBTYPE, Mf.MFVideoFormat_NV12);
            packed.SetUINT64(Mf.MF_MT_FRAME_SIZE, outSize);
            packed.SetUINT64(Mf.MF_MT_FRAME_RATE, (fpsMilli << 32) | 1000);
            packed.SetUINT64(Mf.MF_MT_PIXEL_ASPECT_RATIO, (1UL << 32) | 1);
            packed.SetUINT32(Mf.MF_MT_INTERLACE_MODE, 2);
            packed.SetUINT32(Mf.MF_MT_DEFAULT_STRIDE, (uint)(outSize >> 32));
            // The colour description, so blacks and whites stay where they were (TV range vs full range and the like).
            foreach (var key in new[] { Mf.MF_MT_VIDEO_NOMINAL_RANGE, Mf.MF_MT_YUV_MATRIX, Mf.MF_MT_VIDEO_PRIMARIES, Mf.MF_MT_TRANSFER_FUNCTION })
            {
                if (nativeVideo.GetUINT32(key, out uint v) == 0 || decoded.GetUINT32(key, out v) == 0) { packed.SetUINT32(key, v); outVideo.SetUINT32(key, v); }
            }
            Mf.Check(Mf.MFCreateAttributes(out var writerAttrs, 2));
            writerAttrs.SetUINT32(Mf.MF_SINK_WRITER_DISABLE_THROTTLING, 1);
            writerAttrs.SetUINT32(Mf.MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, 1);
            Mf.Check(Mf.MFCreateSinkWriterFromURL(destination, IntPtr.Zero, writerAttrs, out writer));
            writer.AddStream(outVideo, out int videoOut);
            writer.SetInputMediaType(videoOut, packed, null);
            int audioOut = -1;
            IMFMediaType? pcmType = null;
            if (pcm is { Length: > 0 })
            {
                Mf.Check(Mf.MFCreateMediaType(out var aac));
                aac.SetGUID(Mf.MF_MT_MAJOR_TYPE, Mf.MFMediaType_Audio);
                aac.SetGUID(Mf.MF_MT_SUBTYPE, Mf.MFAudioFormat_AAC);
                aac.SetUINT32(Mf.MF_MT_AUDIO_BITS_PER_SAMPLE, 16);
                aac.SetUINT32(Mf.MF_MT_AUDIO_SAMPLES_PER_SECOND, (uint)sampleRate);
                aac.SetUINT32(Mf.MF_MT_AUDIO_NUM_CHANNELS, (uint)channels);
                aac.SetUINT32(Mf.MF_MT_AUDIO_AVG_BYTES_PER_SECOND, 20000); // 160 kbps
                writer.AddStream(aac, out audioOut);
                Mf.Check(Mf.MFCreateMediaType(out pcmType));
                pcmType.SetGUID(Mf.MF_MT_MAJOR_TYPE, Mf.MFMediaType_Audio);
                pcmType.SetGUID(Mf.MF_MT_SUBTYPE, Mf.MFAudioFormat_PCM);
                pcmType.SetUINT32(Mf.MF_MT_AUDIO_BITS_PER_SAMPLE, 16);
                pcmType.SetUINT32(Mf.MF_MT_AUDIO_SAMPLES_PER_SECOND, (uint)sampleRate);
                pcmType.SetUINT32(Mf.MF_MT_AUDIO_NUM_CHANNELS, (uint)channels);
                pcmType.SetUINT32(Mf.MF_MT_AUDIO_BLOCK_ALIGNMENT, (uint)(channels * 2));
                pcmType.SetUINT32(Mf.MF_MT_AUDIO_AVG_BYTES_PER_SECOND, (uint)(sampleRate * channels * 2));
                writer.SetInputMediaType(audioOut, pcmType, null);
            }
            writer.BeginWriting();

            // Interleave: before each video frame, the sound up to that moment (in 0.1 s pieces).
            long audioWritten = 0; // in sample frames
            int chunk = sampleRate / 10;
            long totalFrames = pcm is null ? 0 : pcm.Length / channels;
            void WriteAudioUntil(long time100ns)
            {
                if (audioOut < 0 || pcm is null) return;
                while (audioWritten < totalFrames && audioWritten * 10_000_000L / sampleRate <= time100ns)
                {
                    int n = (int)Math.Min(chunk, totalFrames - audioWritten);
                    var bytes = MemoryMarshal.AsBytes(pcm.AsSpan((int)(audioWritten * channels), n * channels));
                    var sample = Mf.SampleFrom(bytes);
                    sample.SetSampleTime(audioWritten * 10_000_000L / sampleRate);
                    sample.SetSampleDuration(n * 10_000_000L / sampleRate);
                    writer.WriteSample(audioOut, sample);
                    Marshal.ReleaseComObject(sample);
                    audioWritten += n;
                }
            }

            // Frames come in the order they're shown. Keep one for each slot of the new timeline: at 2×, every other one.
            long nextSlot = 0, first = -1;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                reader.ReadSample(Mf.FirstVideo, 0, out _, out int flags, out long time, out var sample);
                if (sample is not null)
                {
                    sample.GetSampleTime(out long t);
                    if (first < 0) first = t;
                    long newTime = (long)((t - first) / speed);
                    if (newTime + frameLength / 2 >= nextSlot)
                    {
                        var pixels = Repack(sample, width, height, stride);
                        if (frame is not null) pixels = frame(pixels, width, height);
                        if (timedFrame is not null) pixels = timedFrame(pixels, width, height, t - first);
                        // Slower than 1×: the same frame fills more than one slot.
                        do
                        {
                            var picture = Mf.SampleFrom(pixels);
                            picture.SetSampleTime(nextSlot);
                            picture.SetSampleDuration(frameLength);
                            WriteAudioUntil(nextSlot);
                            writer.WriteSample(videoOut, picture);
                            Marshal.ReleaseComObject(picture);
                            nextSlot += frameLength;
                        } while (speed < 0.999 && newTime + frameLength / 2 >= nextSlot);
                    }
                    Marshal.ReleaseComObject(sample);
                    if (sourceLength > 0) fraction?.Invoke(Math.Clamp((double)t / sourceLength, 0, 0.99));
                }
                if ((flags & 0x2) != 0) break; // end of stream
            }
            WriteAudioUntil(long.MaxValue);
            Mf.Check(writer.FinalizeWriting());
            fraction?.Invoke(1);
        }
        finally
        {
            if (writer is not null) Marshal.ReleaseComObject(writer);
            if (reader is not null) Marshal.ReleaseComObject(reader);
            Mf.MFShutdown();
        }
    }

    /// <summary>
    /// A decoded NV12 frame, tightly packed. Decoders work in 16-row blocks, so a 1080-row picture comes in a buffer
    /// of 1088 rows (and rows may be wider than the picture): the colour plane starts after the padded rows, which
    /// the encoder wouldn't know (it would show as a green band). Copies the picture's rows only.
    /// </summary>
    private static byte[] Repack(IMFSample sample, int width, int height, int stride)
    {
        sample.ConvertToContiguousBuffer(out var buffer);
        buffer.Lock(out IntPtr data, out _, out int length);
        try
        {
            (stride, int paddedRows) = Layout(length, width, height, stride);
            var output = new byte[width * height * 3 / 2];
            for (int y = 0; y < height; y++)
                Marshal.Copy(data + y * stride, output, y * width, width);
            IntPtr chroma = data + paddedRows * stride;
            for (int y = 0; y < height / 2; y++)
                Marshal.Copy(chroma + y * stride, output, width * height + y * width, width);
            return output;
        }
        finally
        {
            buffer.Unlock();
            Marshal.ReleaseComObject(buffer);
        }
    }

    /// <summary>
    /// How the decoder laid the frame out: bytes per row and rows before the colour part. Decoders work in blocks of 16,
    /// so a 1080-wide phone video often comes with 1088-byte rows without saying so (taking 1080 slants the picture).
    /// The buffer's size tells: the first usual layout that fills it exactly.
    /// </summary>
    public static (int Stride, int Rows) Layout(int length, int width, int height, int stride)
    {
        static int Up(int v, int a) => (v + a - 1) / a * a;
        int[] strides = [.. new[] { stride, width, Up(width, 16), Up(width, 32), Up(width, 64), Up(width, 128), Up(width, 256) }.Where(s => s >= width).Distinct()];
        int[] rows = [.. new[] { height, Up(height, 16), Up(height, 32), Up(height, 64), Up(height, 128) }.Distinct()];
        foreach (int s in strides)
            foreach (int r in rows)
                if ((long)s * r * 3 / 2 == length) return (s, r);
        int luma = (int)((long)length * 2 / 3);
        return (stride, Math.Max(height, luma / Math.Max(1, stride)));
    }

    /// <summary>One frame's length (100 ns units) from the first frames' times; 0 if it can't tell.</summary>
    private static long ProbeFrameLength(string source, IMFAttributes attrs)
    {
        Mf.Check(Mf.MFCreateSourceReaderFromURL(source, attrs, out var probe));
        try
        {
            probe.SetStreamSelection(Mf.AllStreams, false);
            probe.SetStreamSelection(Mf.FirstVideo, true);
            var times = new List<long>();
            for (int i = 0; i < 12; i++)
            {
                probe.ReadSample(Mf.FirstVideo, 0, out _, out int flags, out long t, out var sample);
                if (sample is not null)
                {
                    if (sample.GetSampleDuration(out long d) == 0 && d > 0) { Marshal.ReleaseComObject(sample); return d; }
                    times.Add(t);
                    Marshal.ReleaseComObject(sample);
                }
                if ((flags & 0x2) != 0) break;
            }
            // Frames may arrive out of order (B-frames): the smallest gap between sorted times is one frame.
            times.Sort();
            long gap = 0;
            for (int i = 1; i < times.Count; i++) { long g = times[i] - times[i - 1]; if (g > 0 && (gap == 0 || g < gap)) gap = g; }
            return gap;
        }
        finally { Marshal.ReleaseComObject(probe); }
    }

    /// <summary>A whole sound file (a song for the video's music) as 16-bit PCM: the samples, their rate and channels.</summary>
    public static (short[] Pcm, int Rate, int Channels) ReadSound(string path, CancellationToken ct)
    {
        Mf.Check(Mf.MFStartup(0x00020070, 0));
        IMFSourceReader? reader = null;
        try
        {
            Mf.Check(Mf.MFCreateAttributes(out var attrs, 1));
            Mf.Check(Mf.MFCreateSourceReaderFromURL(path, attrs, out reader));
            reader.SetStreamSelection(Mf.AllStreams, false);
            if (!reader.SetStreamSelectionSafe(Mf.FirstAudio, true)) throw new InvalidDataException("There's no sound in that file.");
            Mf.Check(Mf.MFCreateMediaType(out var want));
            want.SetGUID(Mf.MF_MT_MAJOR_TYPE, Mf.MFMediaType_Audio);
            want.SetGUID(Mf.MF_MT_SUBTYPE, Mf.MFAudioFormat_PCM);
            want.SetUINT32(Mf.MF_MT_AUDIO_BITS_PER_SAMPLE, 16);
            want.SetUINT32(Mf.MF_MT_AUDIO_SAMPLES_PER_SECOND, 48000);
            want.SetUINT32(Mf.MF_MT_AUDIO_NUM_CHANNELS, 2);
            if (!reader.SetCurrentMediaTypeSafe(Mf.FirstAudio, want)) throw new InvalidDataException("Windows can't read that sound file.");
            reader.GetCurrentMediaType(Mf.FirstAudio, out var got);
            got.GetUINT32(Mf.MF_MT_AUDIO_SAMPLES_PER_SECOND, out uint r);
            got.GetUINT32(Mf.MF_MT_AUDIO_NUM_CHANNELS, out uint c);
            got.GetUINT32(Mf.MF_MT_AUDIO_BITS_PER_SAMPLE, out uint bits);
            if (bits != 16 || c is < 1 or > 8 || r < 8000) throw new InvalidDataException("Windows can't read that sound file.");
            return (ReadAllPcm(reader, ct), (int)r, (int)c);
        }
        finally
        {
            if (reader is not null) Marshal.ReleaseComObject(reader);
            Mf.MFShutdown();
        }
    }

    internal static short[] ReadAllPcm(IMFSourceReader reader, CancellationToken ct)
    {
        var all = new List<short>(1 << 20);
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            reader.ReadSample(Mf.FirstAudio, 0, out _, out int flags, out _, out var sample);
            if (sample is not null)
            {
                sample.ConvertToContiguousBuffer(out var buffer);
                buffer.Lock(out IntPtr data, out _, out int length);
                try
                {
                    var shorts = new short[length / 2];
                    Marshal.Copy(data, shorts, 0, shorts.Length);
                    all.AddRange(shorts);
                }
                finally { buffer.Unlock(); }
                Marshal.ReleaseComObject(buffer);
                Marshal.ReleaseComObject(sample);
            }
            if ((flags & 0x2) != 0) break;
        }
        return all.ToArray();
    }
}

// ---------------------------------------------------------------- Media Foundation, just what SpeedUp needs

internal static class Mf
{
    public const int FirstVideo = unchecked((int)0xFFFFFFFC), FirstAudio = unchecked((int)0xFFFFFFFD), AllStreams = unchecked((int)0xFFFFFFFE);
    public const int MediaSource = unchecked((int)0xFFFFFFFF);

    public static readonly Guid MF_MT_MAJOR_TYPE = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    public static readonly Guid MF_MT_SUBTYPE = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    public static readonly Guid MF_MT_FRAME_RATE = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
    public static readonly Guid MF_MT_AUDIO_BITS_PER_SAMPLE = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
    public static readonly Guid MF_MT_AUDIO_SAMPLES_PER_SECOND = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
    public static readonly Guid MF_MT_AUDIO_NUM_CHANNELS = new("37e48bf5-645e-4c5b-89de-ada9e29b696a");
    public static readonly Guid MF_MT_AUDIO_AVG_BYTES_PER_SECOND = new("1aab75c8-cfef-451c-ab95-ac034b8e1731");
    public static readonly Guid MF_MT_AUDIO_BLOCK_ALIGNMENT = new("322de230-9eeb-43bd-ab7a-ff412251541d");
    public static readonly Guid MFMediaType_Audio = new("73647561-0000-0010-8000-00AA00389B71");
    public static readonly Guid MFAudioFormat_PCM = new("00000001-0000-0010-8000-00AA00389B71");
    public static readonly Guid MFAudioFormat_AAC = new("00001610-0000-0010-8000-00AA00389B71");
    public static readonly Guid MF_SINK_WRITER_DISABLE_THROTTLING = new("08b845d8-2b74-4afe-9d53-be16d2d5ae4f");
    public static readonly Guid MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS = new("a634a91c-822b-41b9-a494-4de4643612b0");
    public static readonly Guid MF_MT_VIDEO_NOMINAL_RANGE = new("c21b8ee5-b956-4071-8daf-325edf5cab11");
    public static readonly Guid MF_MT_YUV_MATRIX = new("3e23d450-2c75-4d25-a00e-b91670d12327");
    public static readonly Guid MF_MT_VIDEO_PRIMARIES = new("dbfbe4d7-0740-4ee0-8192-850ab0e21935");
    public static readonly Guid MF_MT_TRANSFER_FUNCTION = new("5fb0fce9-be5c-4935-a811-ec838f8eed93");
    public static readonly Guid MF_MT_DEFAULT_STRIDE = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    public static readonly Guid MF_MT_FRAME_SIZE = new("1652c33d-d6b2-4012-b834-72030849a37d");
    public static readonly Guid MF_MT_AVG_BITRATE = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
    public static readonly Guid MF_MT_PIXEL_ASPECT_RATIO = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
    public static readonly Guid MF_MT_INTERLACE_MODE = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
    public static readonly Guid MFMediaType_Video = new("73646976-0000-0010-8000-00AA00389B71");
    public static readonly Guid MFVideoFormat_NV12 = new("3231564E-0000-0010-8000-00AA00389B71");
    public static readonly Guid MFVideoFormat_H264 = new("34363248-0000-0010-8000-00AA00389B71");
    public static readonly Guid MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING = new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");
    public static readonly Guid MF_PD_DURATION = new("6c990d33-bb8e-477a-8598-0d5d96fcd88a");

    [DllImport("mfplat.dll")] public static extern int MFStartup(int version, int flags);
    [DllImport("mfplat.dll")] public static extern int MFShutdown();
    [DllImport("mfplat.dll")] public static extern int MFCreateAttributes(out IMFAttributes attributes, int size);
    [DllImport("mfplat.dll")] public static extern int MFCreateMediaType(out IMFMediaType type);
    [DllImport("mfplat.dll")] public static extern int MFCreateSample(out IMFSample sample);
    [DllImport("mfplat.dll")] public static extern int MFCreateMemoryBuffer(int length, out IMFMediaBuffer buffer);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] public static extern int MFCreateSourceReaderFromURL(string url, IMFAttributes? attributes, out IMFSourceReader reader);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] public static extern int MFCreateSinkWriterFromURL(string url, IntPtr byteStream, IMFAttributes? attributes, out IMFSinkWriter writer);

    public static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

    public static IMFSample SampleFrom(ReadOnlySpan<byte> bytes)
    {
        Check(MFCreateMemoryBuffer(bytes.Length, out var buffer));
        buffer.Lock(out IntPtr data, out _, out _);
        Marshal.Copy(bytes.ToArray(), 0, data, bytes.Length);
        buffer.Unlock();
        buffer.SetCurrentLength(bytes.Length);
        Check(MFCreateSample(out var sample));
        sample.AddBuffer(buffer);
        Marshal.ReleaseComObject(buffer);
        return sample;
    }

    /// <summary>The source's length in 100 ns units (0 when Windows doesn't say).</summary>
    public static long Duration(IMFSourceReader reader)
    {
        var pv = new PropVariant();
        try
        {
            var key = MF_PD_DURATION;
            if (reader.GetPresentationAttribute(MediaSource, ref key, ref pv) < 0) return 0;
            return pv.Type == 21 /* VT_UI8 */ ? pv.Value : 0;
        }
        finally { PropVariantClear(ref pv); }
    }

    public static bool SetStreamSelectionSafe(this IMFSourceReader r, int stream, bool on)
    {
        try { r.SetStreamSelection(stream, on); return true; } catch (COMException) { return false; }
    }

    public static bool SetCurrentMediaTypeSafe(this IMFSourceReader r, int stream, IMFMediaType type)
    {
        try { r.SetCurrentMediaType(stream, IntPtr.Zero, type); return true; } catch (COMException) { return false; }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PropVariant { public ushort Type; public ushort R1, R2, R3; public long Value; public IntPtr Extra; }

    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant pv);
}

// The interfaces, in their vtable order. Methods SpeedUp never calls are placeholders that keep the slots right.
#pragma warning disable IDE1006, CA1707

[ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFAttributes
{
    void _GetItem(); void _GetItemType(); void _CompareItem(); void _Compare();
    [PreserveSig] int GetUINT32(in Guid key, out uint value);
    [PreserveSig] int GetUINT64(in Guid key, out ulong value);
    void _GetDouble(); void _GetGUID(); void _GetStringLength(); void _GetString(); void _GetAllocatedString();
    void _GetBlobSize(); void _GetBlob(); void _GetAllocatedBlob(); void _GetUnknown(); void _SetItem(); void _DeleteItem(); void _DeleteAllItems();
    void SetUINT32(in Guid key, uint value);
    void SetUINT64(in Guid key, ulong value);
    void _SetDouble();
    void SetGUID(in Guid key, in Guid value);
    void _SetString(); void _SetBlob(); void _SetUnknown(); void _LockStore(); void _UnlockStore(); void _GetCount(); void _GetItemByIndex();
    void CopyAllItems(IMFAttributes destination);
}

[ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFMediaType
{
    void _GetItem(); void _GetItemType(); void _CompareItem(); void _Compare();
    [PreserveSig] int GetUINT32(in Guid key, out uint value);
    [PreserveSig] int GetUINT64(in Guid key, out ulong value);
    void _GetDouble(); void _GetGUID(); void _GetStringLength(); void _GetString(); void _GetAllocatedString();
    void _GetBlobSize(); void _GetBlob(); void _GetAllocatedBlob(); void _GetUnknown(); void _SetItem(); void _DeleteItem(); void _DeleteAllItems();
    void SetUINT32(in Guid key, uint value);
    void SetUINT64(in Guid key, ulong value);
    void _SetDouble();
    void SetGUID(in Guid key, in Guid value);
    void _SetString(); void _SetBlob(); void _SetUnknown(); void _LockStore(); void _UnlockStore(); void _GetCount(); void _GetItemByIndex();
    void CopyAllItems(IMFMediaType destination);
    void _GetMajorType(); void _IsCompressedFormat(); void _IsEqual(); void _GetRepresentation(); void _FreeRepresentation();
}

[ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFSample
{
    void _GetItem(); void _GetItemType(); void _CompareItem(); void _Compare(); void _GetUINT32(); void _GetUINT64();
    void _GetDouble(); void _GetGUID(); void _GetStringLength(); void _GetString(); void _GetAllocatedString();
    void _GetBlobSize(); void _GetBlob(); void _GetAllocatedBlob(); void _GetUnknown(); void _SetItem(); void _DeleteItem(); void _DeleteAllItems();
    void _SetUINT32(); void _SetUINT64(); void _SetDouble(); void _SetGUID(); void _SetString(); void _SetBlob(); void _SetUnknown();
    void _LockStore(); void _UnlockStore(); void _GetCount(); void _GetItemByIndex(); void _CopyAllItems();
    void _GetSampleFlags(); void _SetSampleFlags();
    [PreserveSig] int GetSampleTime(out long time);
    void SetSampleTime(long time);
    [PreserveSig] int GetSampleDuration(out long duration);
    void SetSampleDuration(long duration);
    void _GetBufferCount(); void _GetBufferByIndex();
    void ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
    void AddBuffer(IMFMediaBuffer buffer);
    void _RemoveBufferByIndex(); void _RemoveAllBuffers(); void _GetTotalLength(); void _CopyToBuffer();
}

[ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFMediaBuffer
{
    void Lock(out IntPtr buffer, out int maxLength, out int currentLength);
    void Unlock();
    void _GetCurrentLength();
    void SetCurrentLength(int length);
    void _GetMaxLength();
}

[ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFSourceReader
{
    void _GetStreamSelection();
    void SetStreamSelection(int stream, [MarshalAs(UnmanagedType.Bool)] bool selected);
    void GetNativeMediaType(int stream, int index, out IMFMediaType type);
    void GetCurrentMediaType(int stream, out IMFMediaType type);
    void SetCurrentMediaType(int stream, IntPtr reserved, IMFMediaType type);
    void SetCurrentPosition(ref Guid format, ref Mf.PropVariant position);
    void ReadSample(int stream, int control, out int actualStream, out int flags, out long timestamp, out IMFSample? sample);
    void _Flush(); void _GetServiceForStream();
    [PreserveSig] int GetPresentationAttribute(int stream, ref Guid key, ref Mf.PropVariant value);
}

[ComImport, Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFSinkWriter
{
    void AddStream(IMFMediaType type, out int stream);
    void SetInputMediaType(int stream, IMFMediaType type, IMFAttributes? encoding);
    void BeginWriting();
    void WriteSample(int stream, IMFSample sample);
    void _SendStreamTick(); void _PlaceMarker(); void _NotifyEndOfSegment(); void _Flush();
    [PreserveSig] int FinalizeWriting(); // IMFSinkWriter::Finalize
    void _GetServiceForStream(); void _GetStatistics();
}
#pragma warning restore IDE1006, CA1707

