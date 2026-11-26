using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using AsiLiKo.Module.SystemMonitor.Models;
using WpfColor = System.Windows.Media.Color;
using WpfSolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace AsiLiKo.Module.SystemMonitor.Views;

public partial class SystemWidgetWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;

    [StructLayout(LayoutKind.Sequential)]
    public struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint FindWindow(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(nint hWnd, out NativeRect lpRect);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(nint hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    private static readonly nint HwndTopmost = new(-1);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;

    private nint _hwnd;

    public SystemWidgetWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            int exStyle = GetWindowLong(_hwnd, GwlExStyle);
            SetWindowLong(_hwnd, GwlExStyle, exStyle | WsExToolWindow | WsExNoActivate);
            PositionNearStartButton();
            EnsureTopmostZOrder();
        };
        SizeChanged += (_, _) => PositionNearStartButton();
    }

    public void EnsureTopmostZOrder()
    {
        if (_hwnd == nint.Zero || !IsVisible) return;
        SetWindowPos(_hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
    }

    public void UpdateMetrics(SystemMetrics metrics)
    {
        CpuText.Text = $"%{metrics.CpuUsagePercent}";
        RamText.Text = $"%{metrics.RamUsagePercent}";

        if (metrics.CpuUsagePercent > 80)
            CpuText.Foreground = new WpfSolidColorBrush(WpfColor.FromRgb(0xEF, 0x44, 0x44));
        else if (metrics.CpuUsagePercent > 50)
            CpuText.Foreground = new WpfSolidColorBrush(WpfColor.FromRgb(0xF5, 0x9E, 0x0B));
        else
            CpuText.Foreground = new WpfSolidColorBrush(WpfColor.FromRgb(0x34, 0xD3, 0x99));

        if (metrics.PingMs >= 0)
        {
            PingText.Visibility = Visibility.Visible;
            PingText.Text = $"📶 {metrics.PingMs} ms";
        }
        else
        {
            PingText.Visibility = Visibility.Collapsed;
        }

        double totalRx = metrics.Adapters.Sum(a => a.DownloadBytesPerSec);
        NetSpeedText.Text = $"↓{FormatSpeed(totalRx)}";

        PositionNearStartButton();
    }

    private static string FormatSpeed(double bytesPerSec)
    {
        if (bytesPerSec < 1024) return $"{bytesPerSec:F0} B/s";
        if (bytesPerSec < 1024 * 1024) return $"{bytesPerSec / 1024.0:F1} kB/s";
        return $"{bytesPerSec / (1024.0 * 1024.0):F1} MB/s";
    }

    public void PositionNearStartButton()
    {
        nint taskbarHwnd = FindWindow("Shell_TrayWnd", null);
        if (taskbarHwnd == nint.Zero || !GetWindowRect(taskbarHwnd, out var rect)) return;

        double dpiScale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double taskbarHeight = (rect.Bottom - rect.Top) / dpiScale;
        double taskbarBottom = rect.Bottom / dpiScale;

        double widgetHeight = ActualHeight > 0 ? ActualHeight : 28;

        Left = (rect.Left / dpiScale) + 60; // Başlat butonu yanına konumlandır
        Top = taskbarBottom - ((taskbarHeight + widgetHeight) / 2);
    }
}
