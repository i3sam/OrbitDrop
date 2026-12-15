namespace OrbitDrop.App;

public partial class App
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
}
