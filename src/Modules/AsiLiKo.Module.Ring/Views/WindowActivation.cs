using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace AsiLiKo.Module.Ring.Views;

/// <summary>
/// Halkadan açılan pencereleri öne getirir. Halka etkinleşmeyen bir pencere olduğu için Windows yeni
/// pencereyi arkada açabilir; kısa süre en üstte tutup etkinleştirmek bunu önler.
/// </summary>
internal static class WindowActivation
{
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hWnd);
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);

    public static void ShowInFront(Window window)
    {
        AllowSetForegroundWindow(-1);
        window.Topmost = true;
        window.Show();
        window.Activate();
        SetForegroundWindow(new WindowInteropHelper(window).Handle);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            window.Topmost = false;
            window.Activate();
        };
        timer.Start();
    }
}
