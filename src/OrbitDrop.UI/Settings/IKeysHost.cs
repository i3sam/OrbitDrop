using System.Windows.Media;
using OrbitDrop.Infrastructure;
using OrbitDrop.Windows.Shell;

namespace OrbitDrop.UI.Settings;

/// <summary>What Settings asks the app for: the settings, the apps on this PC and the state of the keys.</summary>
public interface IKeysHost
{
    AppSettings Settings { get; }
    void Update(Action<AppSettings> change);

    Task<IReadOnlyList<InstalledApp>> InstalledAppsAsync();
    IReadOnlyList<(string Program, string Title)> RunningApps();
    ImageSource? AppIcon(string idOrPath);
    bool ShortcutFree(string combo);

    bool WheelKeyWorks { get; }
    bool InputLockKeyWorks => true;
    bool FocusWorks => true;
    string? InputLockKeyProblem(string combo) => null;
    void LockInput() { }
    /// <summary>Text from the screen's key is registered (no other app took it).</summary>
    bool ScreenTextKeyWorks => true;
    /// <summary>Settings' "Try it now": draw a box now, as the key would.</summary>
    void TryScreenText() { }
}
