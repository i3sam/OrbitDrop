using System.Windows;
using OrbitDrop.Core;
using OrbitDrop.Jobs;
using OrbitDrop.Windows.Interop;
using OrbitDrop.Windows.Shell;

namespace OrbitDrop.UI.Toasts;

/// <summary>
/// Shows one toast per job, stacked upward from just above the clock on the main screen (1.0: always the same place).
/// Toasts never take focus. Errors always show; success toasts respect "Show completion notifications".
/// </summary>
public sealed class ToastManager
{
    private const int MaxVisible = 4;
    private readonly List<(ToastWindow Window, Win32.POINT Anchor)> _toasts = [];

    public Func<bool> NotifyOnCompletion { get; set; } = () => true;

    /// <summary>When set, a job that failed completely offers "Report" on its card (set by the app).</summary>
    public Action<Job>? ReportProblem { get; set; }

    /// <param name="recycle">When set, a finished card offers Undo: what the job made goes to the Recycle Bin (see <see cref="Undo"/>).</param>
    public void ShowJob(Job job, Win32.POINT anchor, Action<IReadOnlyList<string>> reveal, Func<IReadOnlyList<string>, int>? recycle = null)
    {
        var toast = Create(anchor);
        if (recycle is not null) toast.UndoRequested += () => UndoJob(toast, job, recycle);
        toast.CancelRequested += job.Cancel;
        toast.ShowRequested += () =>
        {
            if (ReportProblem is not null && job.IsFinished && Summarize(job).Kind == ToastKind.Error)
            {
                ReportProblem(job);
                toast.FadeOutAndClose();
                return;
            }
            var outputs = job.Outcomes.Where(o => o.Output is not null).Select(o => o.Output!).ToList();
            reveal(outputs.Count > 0 ? outputs : job.Files.ToList());
            toast.FadeOutAndClose();
        };
        Update(toast, job, recycle is not null);
        job.Changed += j => Update(toast, j, recycle is not null);
    }

    private static IReadOnlyList<string> UndoTargets(Job job) => Undo.Targets(job.Operation, job.Files.ToList(), job.Outcomes, job.CreatedUtc);

    private static void UndoJob(ToastWindow toast, Job job, Func<IReadOnlyList<string>, int> recycle)
    {
        toast.SetUndo(false);
        try
        {
            int n = recycle(UndoTargets(job));
            toast.SetResult(ToastKind.Info, "Undone", n == 1 ? "Moved to the Recycle Bin" : $"{n} items moved to the Recycle Bin",
                canShow: false, TimeSpan.FromSeconds(3));
        }
        catch (Exception ex)
        {
            toast.SetResult(ToastKind.Warning, "Couldn't undo", ex.Message, canShow: false, TimeSpan.FromSeconds(8));
        }
    }

    public void ShowMessage(ToastKind kind, string title, string detail, Win32.POINT anchor, TimeSpan? duration = null)
    {
        var toast = Create(anchor);
        toast.SetResult(kind, title, detail, canShow: false, duration ?? TimeSpan.FromSeconds(5));
    }

    /// <summary>A result card with one action button (e.g. "Install"). Only the button triggers the action.</summary>
    public void ShowAction(ToastKind kind, string title, string detail, string actionLabel, Action action, Win32.POINT anchor, TimeSpan? duration = null)
    {
        var toast = Create(anchor);
        toast.SetAction(actionLabel);
        toast.ShowRequested += () => { toast.FadeOutAndClose(); action(); };
        toast.SetResult(kind, title, detail, canShow: true, duration ?? TimeSpan.FromSeconds(12));
    }

    /// <summary>An empty card the caller drives with <see cref="ToastWindow.SetRunning"/> / <see cref="ToastWindow.SetResult"/>.</summary>
    public ToastWindow ShowProgress(Win32.POINT anchor) => Create(anchor);

    private ToastWindow Create(Win32.POINT anchor)
    {
        while (_toasts.Count >= MaxVisible) _toasts[0].Window.FadeOutAndClose();
        var toast = new ToastWindow();
        toast.Closed += (_, _) => { _toasts.RemoveAll(t => t.Window == toast); Reflow(); };
        toast.SizeChanged += (_, _) => Reflow();
        _toasts.Add((toast, anchor));
        toast.Opacity = 0;
        toast.Show();
        Reflow();
        toast.Opacity = 1;
        toast.PlayEnter();
        return toast;
    }

    private void Update(ToastWindow toast, Job job, bool offerUndo)
    {
        if (!job.IsFinished)
        {
            double fraction = job.Total == 0 ? 0 : (job.Processed + job.CurrentFraction) / job.Total;
            string progressDetail = job.Total == 1
                ? Path.GetFileName(job.Files[0])
                : $"{job.Processed} of {job.Total} · {Path.GetFileName(job.CurrentFile ?? job.Files[0])}";
            toast.SetRunning(job.Operation.ProgressTitle, progressDetail, fraction, indeterminate: job.Processed == 0 && job.CurrentFraction == 0);
            return;
        }

        var (kind, title, detail) = Summarize(job);
        bool hasOutputs = job.Outcomes.Any(o => o.Output is not null);
        bool canShow = hasOutputs || (job.Operation.Mode == OperationMode.Convert && job.Succeeded > 0);
        // 1.0.1: a card whose result is an answer (Find the BPM) stays up long enough to read, even with completion cards off.
        bool answer = !hasOutputs && job.Outcomes.Any(o => o.Status == OutcomeStatus.Succeeded && o.Message is { Length: > 0 });
        TimeSpan close = kind switch
        {
            ToastKind.Success when answer => TimeSpan.FromSeconds(10),
            ToastKind.Success when !NotifyOnCompletion() => TimeSpan.FromMilliseconds(600),
            ToastKind.Success or ToastKind.Info => TimeSpan.FromSeconds(4),
            _ => TimeSpan.FromSeconds(12),
        };
        // Undo when the job made something new; the card then stays a little longer, so there's time to reach it.
        // (Not when completion cards are turned off: those close at once, and stay out of the way.)
        bool undo = offerUndo && (kind == ToastKind.Warning || (kind == ToastKind.Success && NotifyOnCompletion())) && UndoTargets(job).Count > 0;
        if (undo && close < TimeSpan.FromSeconds(8)) close = TimeSpan.FromSeconds(8);
        if (kind == ToastKind.Error && ReportProblem is not null)
        {
            toast.SetAction("Report");
            canShow = true;
        }
        toast.SetResult(kind, title, detail, canShow, close);
        toast.SetUndo(undo);
        if (kind is ToastKind.Success or ToastKind.Warning && hasOutputs) ShowThumbnail(toast, job);
    }

    /// <summary>
    /// A picture of the first new file, as File Explorer would show it (a photo, a video's frame, a PDF's first page),
    /// made on a background STA thread so the card never waits for it. Files without a picture keep the status circle.
    /// </summary>
    private static void ShowThumbnail(ToastWindow toast, Job job)
    {
        var outputs = job.Outcomes.Where(o => o.Output is not null && (File.Exists(o.Output) || Directory.Exists(o.Output))).Select(o => o.Output!).ToList();
        if (outputs.Count == 0) return;
        string first = outputs[0];
        if (!LooksLikeAPicture(first)) return;
        var thread = new Thread(() =>
        {
            System.Windows.Media.Imaging.BitmapSource? image = null;
            try { image = InstalledApps.Thumbnail(first, 120); }
            catch (Exception ex) { OrbitDrop.Windows.Diagnostics.Write($"Toast thumbnail failed: {ex.Message}"); }
            if (image is null) return;
            toast.Dispatcher.BeginInvoke(() => { if (toast.IsVisible) toast.SetThumbnail(image, outputs.Count); });
        }) { IsBackground = true, Name = "Toast thumbnail" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// <summary>Kinds whose thumbnail shows the contents. Others (an MP3, a ZIP) would only show a generic icon.</summary>
    private static bool LooksLikeAPicture(string path) => Directory.Exists(path) /* a folder: Windows shows what's inside */ || Path.GetExtension(path).ToLowerInvariant() is
        ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".bmp" or ".tif" or ".tiff" or ".heic" or ".avif" or ".ico" or ".svg"
        or ".mp4" or ".mov" or ".mkv" or ".webm" or ".avi" or ".wmv" or ".m4v"
        or ".pdf" or ".docx" or ".pptx" or ".xlsx";

    /// <summary>Plain-language summary of a finished job. Public for unit tests.</summary>
    public static (ToastKind Kind, string Title, string Detail) Summarize(Job job)
    {
        var outcomes = job.Outcomes;
        var outputs = outcomes.Where(o => o.Output is not null).Select(o => o.Output!).ToList();
        int ok = job.Succeeded, failed = job.Failed, skipped = job.Skipped, total = job.Total;
        var firstFailure = outcomes.FirstOrDefault(o => o.Status == OutcomeStatus.Failed);
        // 1.0: said plainly, with what to do (the original wording stays in the log).
        string FailureLine() => firstFailure is null ? "" : $"{Path.GetFileName(firstFailure.Source)}: {PlainError.For(firstFailure.Message)}";

        if (job.State == JobState.Canceled)
            return (ToastKind.Info, "Canceled", ok == 0 ? "No files were changed." : $"{ok} of {total} finished before you canceled; nothing partial was left behind.");

        if (failed == 0 && ok > 0)
        {
            if (job.Operation.Mode == OperationMode.Actions || outputs.Count == 0) // nothing new was written: say what happened
            {
                // 1.0.1: a result that is an answer ("128 BPM (copied)") is the line to show; it used to say only the file's name.
                var answers = outcomes.Where(o => o.Status == OutcomeStatus.Succeeded && o.Message is { Length: > 0 }).Select(o => o.Message!).ToList();
                if (outputs.Count == 0 && answers.Count > 0)
                    return (ToastKind.Success, answers.Count == 1 ? answers[0] : job.Operation.DoneTitle ?? job.Operation.Label,
                        answers.Count == 1 ? Path.GetFileName(outcomes.First(o => o.Message == answers[0]).Source) : string.Join(" · ", answers.Take(3)));
                return (ToastKind.Success, job.Operation.DoneTitle ?? job.Operation.Label, ok == 1 ? Path.GetFileName(job.Files[0]) : $"{ok} files");
            }
            string? folder = outputs.Count > 0 ? Path.GetFileName(Path.GetDirectoryName(outputs[0])?.TrimEnd('\\')) : null;
            string where = folder is { Length: > 0 } ? $"In {folder}" : "";
            string title = outputs.Count == 1 ? $"Saved {Path.GetFileName(outputs[0])}" : $"{outputs.Count} files saved";
            string extra = skipped > 0 ? $" · {skipped} skipped" : "";
            // One result that says something about itself ("1.2 GB → 380 MB · 68% smaller"): that's the line to show.
            if (outcomes.Count == 1 && outcomes[0].Message is { Length: > 0 } said) return (ToastKind.Success, title, said);
            return (ToastKind.Success, title, $"{where}{extra}".Trim(' ', '·'));
        }

        if (ok == 0 && failed == 0)
        {
            var skip = outcomes.FirstOrDefault(o => o.Status == OutcomeStatus.Skipped);
            return (ToastKind.Info, "Nothing to do", skip?.Message ?? "The files are already in that format.");
        }

        if (ok == 0)
            return (ToastKind.Error, total == 1 ? "That didn't work" : $"None of the {total} files could be processed", FailureLine());

        return (ToastKind.Warning, $"{ok} saved · {failed} failed", FailureLine());
    }

    // Where each card is now and where it's going (physical pixels); cards glide to their spot instead of jumping.
    private readonly Dictionary<ToastWindow, (double Y, int TargetY)> _places = [];
    private bool _gliding;

    /// <summary>
    /// Cards always stack in one place: just above the clock, on the main screen (the newest at the bottom), so the
    /// eye knows where to look. When a card closes, the ones above slide down into its place.
    /// </summary>
    private void Reflow()
    {
        var monitor = ScreenInfo.MonitorAt(default); // the main screen's top-left corner is (0, 0)
        double offset = 0;
        bool reduce = ThemeManager.Current.ReduceMotion;
        foreach (var gone in _places.Keys.Where(w => !_toasts.Any(t => t.Window == w)).ToList()) _places.Remove(gone);
        for (int i = _toasts.Count - 1; i >= 0; i--)
        {
            var window = _toasts[i].Window;
            if (!window.IsLoaded) continue;
            double scale = PresentationSource.FromVisual(window)?.CompositionTarget?.TransformToDevice.M11 ?? monitor.Scale;
            int w = (int)Math.Round(window.ActualWidth * scale), h = (int)Math.Round(window.ActualHeight * scale);
            int x = monitor.WorkArea.Right - w - (int)(8 * scale);
            int y = monitor.WorkArea.Bottom - h - (int)(8 * scale) - (int)offset;
            offset += h - 24 * scale; // toast margins overlap so cards sit ~8 px apart
            if (reduce || !_places.TryGetValue(window, out var place))
            {
                _places[window] = (y, y); // a new card appears in its spot (it fades and lifts in by itself)
                Win32.SetWindowPos(window.Handle, Win32.HWND_TOPMOST, x, y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
                continue;
            }
            _places[window] = (place.Y, y);
            Win32.SetWindowPos(window.Handle, Win32.HWND_TOPMOST, x, (int)Math.Round(place.Y), 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        }
        if (!_gliding && _places.Any(p => Math.Abs(p.Value.Y - p.Value.TargetY) > 0.5))
        {
            _gliding = true;
            System.Windows.Media.CompositionTarget.Rendering += Glide;
        }
    }

    private void Glide(object? sender, EventArgs e)
    {
        bool moving = false;
        var monitor = ScreenInfo.MonitorAt(default);
        foreach (var (window, place) in _places.ToList())
        {
            if (Math.Abs(place.Y - place.TargetY) <= 0.5) continue;
            double y = place.Y + (place.TargetY - place.Y) * 0.22; // eases out: quick at first, then settles
            if (Math.Abs(y - place.TargetY) <= 0.5) y = place.TargetY; else moving = true;
            _places[window] = (y, place.TargetY);
            if (!window.IsLoaded) continue;
            double scale = PresentationSource.FromVisual(window)?.CompositionTarget?.TransformToDevice.M11 ?? monitor.Scale;
            int x = monitor.WorkArea.Right - (int)Math.Round(window.ActualWidth * scale) - (int)(8 * scale);
            Win32.SetWindowPos(window.Handle, Win32.HWND_TOPMOST, x, (int)Math.Round(y), 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        }
        if (moving) return;
        System.Windows.Media.CompositionTarget.Rendering -= Glide;
        _gliding = false;
    }
}
