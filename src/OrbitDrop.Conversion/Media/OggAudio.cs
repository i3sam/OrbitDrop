using Concentus;
using Concentus.Enums;
using Concentus.Oggfile;
using NVorbis;

namespace OrbitDrop.Conversion.Media;

/// <summary>
/// OGG audio, read and written in managed code: Windows' Media Foundation can't write it and only reads it with an
/// optional Store extension. Opus (WhatsApp, Telegram and Discord voice notes: .ogg/.opus) is read and written with
/// Concentus (BSD); Vorbis (most other .ogg files) is read with NVorbis (MIT). New OGG files are Opus, at 48 kHz.
/// </summary>
public static class OggAudio
{
    public static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase) { ".ogg", ".opus", ".oga" };

    public static bool Handles(string path) => Extensions.Contains(Path.GetExtension(path));

    /// <summary>The first Ogg page carries "OpusHead" for Opus and "\x01vorbis" for Vorbis.</summary>
    public static bool IsOpus(string path)
    {
        var head = new byte[64];
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        int n = fs.Read(head, 0, head.Length);
        if (n < 4 || head[0] != 'O' || head[1] != 'g' || head[2] != 'g' || head[3] != 'S')
            throw new InvalidDataException("This isn't an OGG audio file.");
        return System.Text.Encoding.ASCII.GetString(head, 0, n).Contains("OpusHead");
    }

    /// <summary>Decodes the file to a 16-bit PCM WAV at <paramref name="wavPath"/>.</summary>
    public static void DecodeToWav(string path, string wavPath, Action<double>? fraction, CancellationToken ct)
    {
        using var output = new FileStream(wavPath, FileMode.Create, FileAccess.Write);
        if (IsOpus(path))
        {
            const int Rate = 48000, Channels = 2; // Opus always decodes at 48 kHz; mono streams come out as two equal channels
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var decoder = OpusCodecFactory.CreateDecoder(Rate, Channels);
            var ogg = new OpusOggReadStream(decoder, input);
            WriteWavHeader(output, Rate, Channels, 0);
            long bytes = 0;
            while (ogg.HasNextPacket)
            {
                ct.ThrowIfCancellationRequested();
                short[]? packet = ogg.DecodeNextPacket();
                if (packet is null || packet.Length == 0) continue;
                var buffer = new byte[packet.Length * 2];
                Buffer.BlockCopy(packet, 0, buffer, 0, buffer.Length);
                output.Write(buffer);
                bytes += buffer.Length;
                if (input.Length > 0) fraction?.Invoke(Math.Min(1, input.Position / (double)input.Length));
            }
            if (bytes == 0) throw new InvalidDataException("This OGG file has no sound in it.");
            FinishWav(output, Rate, Channels, bytes);
        }
        else
        {
            using var vorbis = new VorbisReader(path);
            int rate = vorbis.SampleRate, channels = vorbis.Channels;
            WriteWavHeader(output, rate, channels, 0);
            var samples = new float[rate * channels / 4];
            var pcm = new byte[samples.Length * 2];
            long bytes = 0, total = Math.Max(1, vorbis.TotalSamples);
            int read;
            while ((read = vorbis.ReadSamples(samples, 0, samples.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                for (int i = 0; i < read; i++)
                {
                    short s = (short)Math.Clamp((int)Math.Round(samples[i] * 32767f), short.MinValue, short.MaxValue);
                    pcm[i * 2] = (byte)s; pcm[i * 2 + 1] = (byte)(s >> 8);
                }
                output.Write(pcm, 0, read * 2);
                bytes += read * 2;
                fraction?.Invoke(Math.Min(1, vorbis.SamplePosition / (double)total));
            }
            if (bytes == 0) throw new InvalidDataException("This OGG file has no sound in it.");
            FinishWav(output, rate, channels, bytes);
        }
        fraction?.Invoke(1);
    }

    /// <summary>Encodes a 16-bit 48 kHz PCM WAV (mono or stereo) as Ogg Opus.</summary>
    public static void EncodeOpus(string wavPath, string oggPath, int bitrate, CancellationToken ct)
    {
        byte[] wav = File.ReadAllBytes(wavPath);
        var (offset, length) = WavPcm.DataChunk(wav);
        var (channels, rate, bits) = Format(wav);
        if (bits != 16 || rate != 48000 || channels is < 1 or > 2) throw new InvalidDataException($"OGG needs 16-bit 48 kHz sound (got {bits}-bit {rate} Hz, {channels} channels).");
        var samples = new short[length / 2];
        Buffer.BlockCopy(wav, offset, samples, 0, samples.Length * 2);
        var encoder = OpusCodecFactory.CreateEncoder(rate, channels, OpusApplication.OPUS_APPLICATION_AUDIO);
        encoder.Bitrate = bitrate;
        using var output = new FileStream(oggPath, FileMode.Create, FileAccess.Write);
        var tags = new OpusTags();
        tags.Fields[OpusTagName.Title] = Path.GetFileNameWithoutExtension(oggPath);
        var ogg = new OpusOggWriteStream(encoder, output, tags, rate);
        const int Chunk = 48000; // a second at a time, per channel
        for (int i = 0; i < samples.Length; i += Chunk * channels)
        {
            ct.ThrowIfCancellationRequested();
            int count = Math.Min(Chunk * channels, samples.Length - i);
            ogg.WriteSamples(samples, i, count);
        }
        ogg.Finish();
    }

    /// <summary>Channels, sample rate and bits from the WAV's "fmt " chunk, wherever it is (Windows puts a JUNK chunk first).</summary>
    private static (int Channels, int Rate, int Bits) Format(byte[] wav)
    {
        for (int pos = 12; pos + 8 <= wav.Length;)
        {
            string id = System.Text.Encoding.ASCII.GetString(wav, pos, 4);
            int size = BitConverter.ToInt32(wav, pos + 4);
            if (id == "fmt " && pos + 24 <= wav.Length)
                return (BitConverter.ToInt16(wav, pos + 10), BitConverter.ToInt32(wav, pos + 12), BitConverter.ToInt16(wav, pos + 22));
            if (size < 0) break;
            pos += 8 + size + (size & 1);
        }
        return (0, 0, 0);
    }

    private static void WriteWavHeader(Stream s, int rate, int channels, long dataBytes)
    {
        using var w = new BinaryWriter(s, System.Text.Encoding.ASCII, leaveOpen: true);
        w.Write("RIFF"u8); w.Write((int)Math.Min(int.MaxValue, 36 + dataBytes)); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate);
        w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
        w.Write("data"u8); w.Write((int)Math.Min(int.MaxValue, dataBytes));
    }

    private static void FinishWav(FileStream s, int rate, int channels, long dataBytes)
    {
        s.Position = 0;
        WriteWavHeader(s, rate, channels, dataBytes);
        s.Position = s.Length;
    }
}
