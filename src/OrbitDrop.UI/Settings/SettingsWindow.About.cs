using System.Windows;

namespace OrbitDrop.UI.Settings;

/// <summary>About: help, the community, What's new, quitting, and copying the details for a report.</summary>
public partial class SettingsWindow
{
    private void OnGetHelp(object sender, RoutedEventArgs e) => _vm.OpenSupport("help", "about");

    private void OnJoinCommunity(object sender, RoutedEventArgs e) => _vm.JoinCommunity();
    private void OnOpenWhatsNew(object sender, RoutedEventArgs e) => _vm.OpenWhatsNew();

    private void OnQuitApp(object sender, RoutedEventArgs e) => _vm.QuitApp();

    private void OnCopyDetails(object sender, RoutedEventArgs e)
    {
        try { if (OrbitDrop.Windows.Shell.ClipboardText.TrySet(_vm.SupportDetails())) CopyDetailsButton.Content = "Copied"; }
        catch (System.Runtime.InteropServices.COMException) { CopyDetailsButton.Content = "Try again"; }
    }
}
