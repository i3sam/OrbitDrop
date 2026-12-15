using System.Globalization;

namespace OrbitDrop.Conversion;

/// <summary>Runs work on a dedicated background STA thread (WPF imaging objects require STA).</summary>
public static class StaWorker
{
    public static Task RunAsync(Action work, string name = "OrbitDrop worker")
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { GregorianDates.Apply(); work(); tcs.SetResult(); }
            catch (OperationCanceledException oce) { tcs.SetCanceled(oce.CancellationToken); }
            catch (Exception ex) { tcs.SetException(ex); }
        })
        { IsBackground = true, Name = name, Priority = ThreadPriority.BelowNormal };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }
}

/// <summary>
/// 1.0.5 (customer Ahmad, 2026-12-10): on a PC whose regional format uses another calendar (the Saudi default Hijri
/// Um Al-Qura, Persian, Japanese …), PDFsharp writes a PDF's dates through the current culture, and a date outside
/// that calendar's range (year 1 in a scanner's PDF, or today in Um Al-Qura's 1900–2077 window) threw "the specified
/// time is not supported in this calendar", so Compress and the other PDF tools failed. File jobs now run with the
/// same culture switched to the Gregorian calendar: numbers and text stay as the PC has them, dates inside files are
/// written the way every PDF reader expects.
/// </summary>
public static class GregorianDates
{
    public static void Apply()
    {
        var culture = Thread.CurrentThread.CurrentCulture;
        if (culture.DateTimeFormat.Calendar is GregorianCalendar) return;
        Thread.CurrentThread.CurrentCulture = For(culture);
    }

    /// <summary>The culture as it is, but with a Gregorian calendar (the invariant culture if it has none).</summary>
    public static CultureInfo For(CultureInfo culture)
    {
        if (culture.DateTimeFormat.Calendar is GregorianCalendar) return culture;
        try
        {
            var gregorian = culture.OptionalCalendars.OfType<GregorianCalendar>()
                .OrderBy(c => c.CalendarType == GregorianCalendarTypes.Localized ? 0 : 1).FirstOrDefault();
            if (gregorian is null) return CultureInfo.InvariantCulture;
            var copy = (CultureInfo)culture.Clone();
            copy.DateTimeFormat.Calendar = gregorian;
            return copy;
        }
        catch (Exception) { return CultureInfo.InvariantCulture; }
    }
}
