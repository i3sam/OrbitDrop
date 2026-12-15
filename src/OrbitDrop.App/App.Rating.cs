using System.Windows.Threading;

namespace OrbitDrop.App;

/// <summary>Counts the jobs that produced a result (kept in the settings; nothing is sent anywhere).</summary>
public partial class App
{
    private void OnSuccessfulJob() => Update(s => s.SuccessfulJobs++);

    /// <summary>Runs <paramref name="action"/> once, after <paramref name="delay"/>, on the app's thread.</summary>
    private void After(TimeSpan delay, Action action)
    {
        var timer = new DispatcherTimer { Interval = delay };
        timer.Tick += (_, _) => { timer.Stop(); action(); };
        timer.Start();
    }
}
