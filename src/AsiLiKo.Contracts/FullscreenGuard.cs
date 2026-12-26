using System.Runtime.InteropServices;
using System.Text;

namespace AsiLiKo.Contracts;

/// <summary>
/// Tam ekran oyun/video/uygulama ve oturum kilidi algılama yardımcısı.
/// </summary>
public static class FullscreenGuard
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern int GetClassName(nint hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint hWnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(nint hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    private const uint MonitorDefaultToNearest = 2;
    private const int SmRemoteSession = 0x1000;

    public static bool IsSessionLocked { get; set; }
    /// <summary>Tepsi menüsü açıkken widget'lar üste alınmaz; yoksa menünün üstünü kapatırlar.</summary>
    public static bool IsTrayMenuOpen { get; set; }
    public static bool ExcludeInRemoteDesktop { get; set; } = true;

    public static bool IsRemoteSession()
    {
        try { return GetSystemMetrics(SmRemoteSession) != 0; }
        catch { return false; }
    }

    public static bool IsRemoteExcluded() => ExcludeInRemoteDesktop && IsRemoteSession();

    public static bool IsForegroundAppFullscreen() => TryGetFullscreenMonitor(out _);

    public static bool IsFullscreenOnSameMonitor(nint windowHandle)
    {
        if (windowHandle == nint.Zero) return IsForegroundAppFullscreen();
        if (!TryGetFullscreenMonitor(out nint fgMonitor)) return false;

        nint targetMonitor = MonitorFromWindow(windowHandle, MonitorDefaultToNearest);
        return targetMonitor != nint.Zero && targetMonitor == fgMonitor;
    }

    private static bool TryGetFullscreenMonitor(out nint fullscreenMonitor)
    {
        fullscreenMonitor = nint.Zero;
        try
        {
            nint fg = GetForegroundWindow();
            if (fg == nint.Zero) return false;

            GetWindowThreadProcessId(fg, out uint pid);
            if (pid == (uint)Environment.ProcessId) return false;

            var sb = new StringBuilder(128);
            GetClassName(fg, sb, sb.Capacity);
            string cls = sb.ToString();

            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
                return false;

            if (!GetWindowRect(fg, out var rect)) return false;

            nint monitor = MonitorFromWindow(fg, MonitorDefaultToNearest);
            if (monitor == nint.Zero) return false;

            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(monitor, ref mi)) return false;

            bool coversMonitor =
                rect.Left <= mi.rcMonitor.Left &&
                rect.Top <= mi.rcMonitor.Top &&
                rect.Right >= mi.rcMonitor.Right &&
                rect.Bottom >= mi.rcMonitor.Bottom;

            if (!coversMonitor) return false;

            fullscreenMonitor = monitor;
            return true;
        }
        catch
        {
            return false;
        }
    }
}
