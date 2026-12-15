using System.Runtime.InteropServices;

namespace OrbitDrop.Conversion.Media;

/// <summary>
/// A video's size, frame rate and length, read by Media Foundation itself (no decoding). Windows' file properties
/// leave these empty for some containers (MKV and WebM report 0 × 0 and no frame rate), which made Compress keep the
/// full size, Trim shrink to 720p and Rotate guess the shape. Fields are 0 when unknown.
/// </summary>
public sealed record VideoProbe(uint Width, uint Height, double Fps, TimeSpan Duration)
{
    public static readonly VideoProbe Unknown = new(0, 0, 0, TimeSpan.Zero);

    public static VideoProbe Read(string path)
    {
        if (Mf.MFStartup(0x00020070, 0) < 0) return Unknown;
        IMFSourceReader? reader = null;
        try
        {
            if (Mf.MFCreateSourceReaderFromURL(path, null, out reader) < 0 || reader is null) return Unknown;
            var length = TimeSpan.FromTicks(Mf.Duration(reader));
            uint w = 0, h = 0;
            double fps = 0;
            try
            {
                reader.GetNativeMediaType(Mf.FirstVideo, 0, out var type);
                if (type.GetUINT64(Mf.MF_MT_FRAME_SIZE, out ulong size) == 0) { w = (uint)(size >> 32); h = (uint)size; }
                if (type.GetUINT64(Mf.MF_MT_FRAME_RATE, out ulong rate) == 0 && (rate & 0xFFFFFFFF) > 0)
                    fps = (rate >> 32) / (double)(rate & 0xFFFFFFFF);
                Marshal.ReleaseComObject(type);
            }
            catch (COMException) { /* no video stream */ }
            return new VideoProbe(w, h, fps is > 0 and < 1000 ? fps : 0, length);
        }
        catch (COMException) { return Unknown; }
        finally
        {
            if (reader is not null) Marshal.ReleaseComObject(reader);
            Mf.MFShutdown();
        }
    }
}
