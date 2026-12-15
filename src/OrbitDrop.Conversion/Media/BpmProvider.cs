using OrbitDrop.Core;

namespace OrbitDrop.Conversion.Media;

/// <summary>
/// 1.0 · Find the BPM (free; a user, 2026-11-23: "add a BPM detail or finder to the audio menu of any video or sound").
/// The sound is read with Windows (Media Foundation), turned into how sharply the loudness rises moment to moment, and
/// the repeat that fits best between 70 and 180 beats a minute wins. The card says the tempo; it's also copied.
/// </summary>
public sealed class BpmProvider : IOperationProvider
{
    public const string ProviderId = "media.bpm";
    public const string BpmId = "tool.audio.bpm";
    public string Id => ProviderId;

    public IEnumerable<OperationDescriptor> GetOperations(FileSet files, OperationMode mode)
    {
        if (mode != OperationMode.Tools || files.Count > 10) yield break;
        if (!files.All(f => MediaFoundationProvider.IsAudio(f) || MediaFoundationProvider.IsVideo(f))) yield break;
        yield return new(BpmId, ProviderId, OperationMode.Tools, "Find the BPM", "", "How fast the beat is, in beats a minute", "", "Listening for the beat", 138);
    }

    public Task ExecuteAsync(OperationDescriptor operation, FileSet files, OperationContext context, IProgress<FileOutcome> progress, CancellationToken ct) => Task.Run(() =>
    {
        var found = new List<string>();
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var (pcm, rate, channels) = SpeedUp.ReadSound(file, ct);
                double? bpm = Estimate(pcm, rate, channels);
                if (bpm is not { } b) { progress.Report(new FileOutcome(file, OutcomeStatus.Skipped, Message: "No steady beat was found (speech, or too quiet).")); continue; }
                string text = $"{Math.Round(b)} BPM";
                found.Add(files.Count == 1 ? text : $"{Path.GetFileName(file)}: {text}");
                progress.Report(new FileOutcome(file, OutcomeStatus.Succeeded, Message: $"{text} (copied)"));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { progress.Report(new FileOutcome(file, OutcomeStatus.Failed, Message: ex is InvalidDataException ? ex.Message : "Windows couldn't read the sound in this file.")); }
        }
        if (found.Count > 0) context.Shell.SetClipboardText(string.Join(Environment.NewLine, found));
    }, ct);

    /// <summary>The tempo of 16-bit PCM (any rate and channels), or null when there's no steady beat. Up to 90 s from the middle is used.</summary>
    public static double? Estimate(short[] pcm, int rate, int channels)
    {
        int frames = pcm.Length / Math.Max(1, channels);
        if (frames < rate * 4) return null; // under 4 s: not enough to hear a beat
        // Up to 90 s from the middle (intros and fades say little about the beat).
        int use = Math.Min(frames, rate * 90), start = (frames - use) / 2;
        const int hop = 512, win = 1024;
        int n = (use - win) / hop;
        if (n < 64) return null;
        // Onsets by spectral flux: for each short window, how much louder each pitch band got since the window before
        // (only rises count). A new piano chord or a drum hit shows up even when the overall loudness hardly moves.
        var onset = new double[n];
        var window = new double[win];
        for (int j = 0; j < win; j++) window[j] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * j / (win - 1));
        var re = new double[win]; var im = new double[win];
        var prev = new double[win / 2];
        for (int i = 0; i < n; i++)
        {
            int f0 = start + i * hop;
            for (int j = 0; j < win; j++)
            {
                int at = (f0 + j) * channels;
                double v = 0;
                for (int c = 0; c < channels; c++) v += pcm[at + c];
                re[j] = v / (channels * 32768.0) * window[j]; im[j] = 0;
            }
            Fft(re, im);
            double flux = 0;
            for (int k = 1; k < win / 2; k++)
            {
                double mag = Math.Log(1 + 100 * Math.Sqrt(re[k] * re[k] + im[k] * im[k]));
                if (i > 0) flux += Math.Max(0, mag - prev[k]);
                prev[k] = mag;
            }
            onset[i] = flux;
        }
        // Minus a running average (one second), so loud and quiet parts count the same.
        int span = Math.Max(1, (int)(rate / (double)hop));
        var local = new double[n];
        double run = 0;
        for (int i = 0; i < n; i++)
        {
            run += onset[i];
            if (i >= span) run -= onset[i - span];
            local[i] = Math.Max(0, onset[i] - run / Math.Min(i + 1, span));
        }
        onset = local;
        if (onset.Sum() <= 1e-9) return null;

        // A little smoothing, so a beat that falls between two frames still lines up with itself.
        var smooth = new double[n];
        for (int i = 1; i < n - 1; i++) smooth[i] = 0.25 * onset[i - 1] + 0.5 * onset[i] + 0.25 * onset[i + 1];
        onset = smooth;

        double fps = (double)rate / hop;
        int minLag = (int)Math.Ceiling(fps * 60 / 180), maxLag = (int)Math.Floor(fps * 60 / 70);
        double Ac(double lag)
        {
            // Between two whole frames: a mix of both, so 18.46 frames is as good as 18 or 19.
            int l = (int)Math.Floor(lag); double t = lag - l;
            if (l + 1 >= n) return 0;
            double s0 = 0, s1 = 0;
            for (int i = l + 1; i < n; i++) { s0 += onset[i] * onset[i - l]; s1 += onset[i] * onset[i - l - 1]; }
            return ((1 - t) * s0 / (n - l) + t * s1 / (n - l - 1));
        }
        double best = 0, bestLag = 0, total = 0; int count = 0;
        for (double lag = minLag; lag <= maxLag; lag += 0.25)
        {
            double one = Ac(lag);
            // A real beat repeats every two beats too; a half-speed reading doesn't get that help from its half.
            double score = one + 0.5 * Ac(lag * 2);
            double bpm = 60 * fps / lag;
            score *= Math.Exp(-0.5 * Math.Pow(Math.Log2(bpm / 120) / 1.0, 2)); // gently prefer the usual 90–140
            total += one; count++;
            if (score > best) { best = score; bestLag = lag; }
        }
        if (bestLag == 0 || total <= 0) return null;
        // Steady enough? The winner has to stand out from the average.
        if (Ac(bestLag) < total / count * 1.12) return null;
        return 60 * fps / bestLag;
    }

    /// <summary>In-place radix-2 FFT (the length is a power of two).</summary>
    private static void Fft(double[] re, double[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2 * Math.PI / len, wr = Math.Cos(ang), wi = Math.Sin(ang);
            for (int i = 0; i < n; i += len)
            {
                double cr = 1, ci = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    int a = i + k, b = a + len / 2;
                    double tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
                    re[b] = re[a] - tr; im[b] = im[a] - ti; re[a] += tr; im[a] += ti;
                    double nr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = nr;
                }
            }
        }
    }

    public IEnumerable<(string Category, string Detail)> DescribeCapabilities()
    {
        yield return ("Find the BPM", "the tempo of any song or video, worked out on this PC");
    }
}
