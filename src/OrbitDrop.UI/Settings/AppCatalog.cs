using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using OrbitDrop.Core;

namespace OrbitDrop.UI.Settings;

/// <summary>A program's name and icon, for Settings › Sleep's list of apps.</summary>
public static class AppCatalog
{
    /// <summary>A name for any program the user browses to: its own description ("Blender"), or its file name.</summary>
    public static string NameOf(string program)
    {
        try
        {
            var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(program);
            string name = (info.FileDescription ?? info.ProductName ?? "").Trim();
            if (name.Length is > 0 and < 40) return name;
        }
        catch (Exception) { }
        return Path.GetFileNameWithoutExtension(program);
    }

    /// <summary>The program's own icon (32 px), or null when it has none to give (Store apps' shortcuts, commands).</summary>
    public static ImageSource? IconOf(string? program)
    {
        if (string.IsNullOrWhiteSpace(program) || !Path.IsPathRooted(program) || !File.Exists(program)) return null;
        if (Icons.TryGetValue(program, out var known)) return known;
        ImageSource? icon = null;
        try
        {
            if (ExtractIconEx(program, 0, out IntPtr large, out IntPtr small, 1) > 0 && large != IntPtr.Zero)
            {
                var source = Imaging.CreateBitmapSourceFromHIcon(large, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
                source.Freeze();
                icon = source;
                DestroyIcon(large);
                if (small != IntPtr.Zero) DestroyIcon(small);
            }
        }
        catch (Exception) { }
        return Icons[program] = icon;
    }

    private static readonly Dictionary<string, ImageSource?> Icons = new(StringComparer.OrdinalIgnoreCase);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(string file, int index, out IntPtr large, out IntPtr small, uint icons);
    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);
}
