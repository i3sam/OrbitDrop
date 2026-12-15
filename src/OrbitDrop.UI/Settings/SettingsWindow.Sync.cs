using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using OrbitDrop.Infrastructure;

namespace OrbitDrop.UI.Settings;

/// <summary>Advanced › Same settings on every PC: a synced folder, a settings code, a file, and backups.</summary>
public partial class SettingsWindow
{
    private void ShowSyncResult(string text)
    {
        SyncResult.Text = text;
        SyncResult.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnSyncChoose(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose a folder your PCs share (OneDrive, Dropbox, a network folder…)" };
        if (_vm.SyncFolderPath is { } current && Directory.Exists(current)) dialog.InitialDirectory = current;
        else if (Environment.GetEnvironmentVariable("OneDrive") is { } od && Directory.Exists(od)) dialog.InitialDirectory = od;
        if (dialog.ShowDialog(this) == true) ShowSyncResult(_vm.StartSync(dialog.FolderName));
    }

    private void OnSyncStop(object sender, RoutedEventArgs e)
    {
        _vm.StopSync();
        ShowSyncResult("Syncing is off. Your settings stay as they are.");
    }

    private void OnCopySettingsCode(object sender, RoutedEventArgs e)
    {
        ShowSyncResult(OrbitDrop.Windows.Shell.ClipboardText.TrySet(_vm.SettingsCode())
            ? "Copied. Paste it on your other PC: Settings › Advanced › Paste code."
            : "Another app is holding the clipboard. Wait a moment, then click Copy code again.");
    }

    private void OnPasteSettingsCode(object sender, RoutedEventArgs e)
    {
        string text = OrbitDrop.Windows.Shell.ClipboardText.TryGet() ?? "";
        ShowSyncResult(text.Length == 0 ? "Copy the settings code first (it starts with ODS1.), then click Paste code." : _vm.ImportSettings(text));
        RefreshWheelShortcut();
    }

    private void OnExportSettings(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Title = "Export OrbitDrop settings", FileName = "OrbitDrop settings.json", Filter = "OrbitDrop settings (*.json)|*.json", AddExtension = true };
        if (dialog.ShowDialog(this) != true) return;
        try { File.WriteAllText(dialog.FileName, _vm.ExportSettings()); ShowSyncResult($"Saved {Path.GetFileName(dialog.FileName)}. On the other PC: Settings › Advanced › Import."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowSyncResult($"Couldn't save there: {ex.Message}"); }
    }

    private void OnImportSettings(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Import OrbitDrop settings", Filter = "OrbitDrop settings (*.json)|*.json|All files|*.*" };
        if (dialog.ShowDialog(this) != true) return;
        try { ShowSyncResult(_vm.ImportSettings(File.ReadAllText(dialog.FileName))); RefreshWheelShortcut(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowSyncResult($"Couldn't open it: {ex.Message}"); }
    }

    private void OnRestoreBackup(object sender, RoutedEventArgs e)
    {
        var backups = _vm.Backups;
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        if (backups.Count == 0) menu.Items.Add(new MenuItem { Header = "No backups yet", IsEnabled = false });
        foreach (var b in backups)
        {
            var item = new MenuItem { Header = b.Label };
            item.Click += (_, _) =>
            {
                var answer = MessageBox.Show(this, $"Put back the settings from {b.Label}?\n\nYour settings now are backed up first, so you can undo this.", "Restore settings",
                    MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
                if (answer != MessageBoxResult.OK) return;
                ShowSyncResult(_vm.RestoreBackup(b));
                RefreshWheelShortcut();
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
}
