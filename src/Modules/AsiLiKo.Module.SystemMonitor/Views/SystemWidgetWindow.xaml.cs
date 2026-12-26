using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using AsiLiKo.Module.SystemMonitor.Models;
using WpfBrush = System.Windows.Media.Brush;
using WpfColor = System.Windows.Media.Color;
using WpfSolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace AsiLiKo.Module.SystemMonitor.Views;

public sealed class ModernNetworkAdapterItemVm
{
    public required string Name { get; init; }
    public required string StatusIndicator { get; init; }
    public required WpfBrush StatusBrush { get; init; }
    public required string DownloadSpeedText { get; init; }
    public required string UploadSpeedText { get; init; }
    public required Visibility UploadVisibility { get; init; }
    public double AdapterFontSize { get; init; } = 12.0;
    public double SpeedFontSize { get; init; } = 12.5;
    public double SpeedColumnWidth { get; init; } = 70.0;
    public string SpeedText => $"{DownloadSpeedText} {UploadSpeedText}";
}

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
    private int _offsetLeftPx = 12;
    private readonly WpfBrush _colorUp = new WpfSolidColorBrush(WpfColor.FromRgb(0x34, 0xD3, 0x99));
    private readonly WpfBrush _colorDown = new WpfSolidColorBrush(WpfColor.FromRgb(0xEF, 0x44, 0x44));
    private readonly System.Windows.Threading.DispatcherTimer _keepAliveTimer;

    public event Action? LeftClicked;

    /// <summary>Widget'ın oturduğu görev çubuğu; boşsa ana görev çubuğu.</summary>
    public nint TaskbarHwnd { get; set; }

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
        Loaded += (_, _) =>
        {
            PositionNearStartButton();
            EnsureTopmostZOrder();
        };
        Deactivated += (_, _) => EnsureTopmostZOrder();

        _keepAliveTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5.0)
        };
        _keepAliveTimer.Tick += (_, _) =>
        {
            if (IsVisible)
            {
                PositionNearStartButton();
                EnsureTopmostZOrder();
            }
        };
        _keepAliveTimer.Start();
    }

    public void EnsureTopmostZOrder()
    {
        if (_hwnd == nint.Zero || !IsVisible || AsiLiKo.Contracts.FullscreenGuard.IsTrayMenuOpen) return;
        SetWindowPos(_hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
    }

    public void UpdateMetrics(SystemMetrics metrics, SystemMonitorSettings settings)
    {
        _offsetLeftPx = settings.OffsetLeftPx;

        double baseFs = settings.WidgetFontSize > 0 ? settings.WidgetFontSize : 12.5;
        double labelFs = baseFs;
        double iconFs = baseFs;
        double pingIconFs = Math.Max(9.0, baseFs - 1.0);
        double adapterFs = Math.Max(9.5, baseFs - 0.5);
        double sepHeight = Math.Max(10.0, baseFs + 1.5);
        double numberColWidth = Math.Max(32.0, Math.Round(baseFs * 3.2));
        double pingColWidth = Math.Max(38.0, Math.Round(baseFs * 3.8));
        double speedColWidth = Math.Max(56.0, Math.Round(baseFs * 5.6));

        double tempColWidth = Math.Max(30.0, Math.Round(baseFs * 3.0));

        CpuIcon.FontSize = iconFs;
        CpuLabel.FontSize = labelFs;
        CpuText.FontSize = baseFs;
        CpuText.Width = numberColWidth;

        CpuTempIcon.FontSize = iconFs;
        CpuTempText.FontSize = baseFs;
        CpuTempText.Width = tempColWidth;

        GpuTempIcon.FontSize = iconFs;
        GpuTempText.FontSize = baseFs;
        GpuTempText.Width = tempColWidth;

        RamIcon.FontSize = iconFs;
        RamLabel.FontSize = labelFs;
        RamText.FontSize = baseFs;
        RamText.Width = numberColWidth;

        PingIcon.FontSize = pingIconFs;
        PingText.FontSize = baseFs;
        PingText.Width = pingColWidth;

        GenericNetIcon.FontSize = iconFs;
        GenericDownloadText.FontSize = baseFs;
        GenericUploadText.FontSize = baseFs;
        GenericDownloadBorder.Width = speedColWidth;
        GenericUploadBorder.Width = speedColWidth;

        Sep1.Height = sepHeight;
        Sep2.Height = sepHeight;
        Sep3.Height = sepHeight;
        SepCpuTemp.Height = sepHeight;
        SepGpuTemp.Height = sepHeight;

        CpuText.Text = $"%{metrics.CpuUsagePercent}";
        RamText.Text = $"%{metrics.RamUsagePercent}";

        // CPU Sıcaklığı
        if (settings.ShowCpuTemp && metrics.CpuTemperatureC.HasValue)
        {
            CpuTempPanel.Visibility = Visibility.Visible;
            int cTemp = metrics.CpuTemperatureC.Value;
            CpuTempText.Text = $"{cTemp}°";
            if (cTemp >= 85)
                CpuTempText.Foreground = new WpfSolidColorBrush(WpfColor.FromRgb(0xEF, 0x44, 0x44));
            else if (cTemp >= 70)
                CpuTempText.Foreground = new WpfSolidColorBrush(WpfColor.FromRgb(0xF5, 0x9E, 0x0B));
            else
                CpuTempText.Foreground = new WpfSolidColorBrush(WpfColor.FromRgb(0x34, 0xD3, 0x99));
        }
        else
        {
            CpuTempPanel.Visibility = Visibility.Collapsed;
        }

        // GPU Sıcaklığı
        if (settings.ShowGpuTemp && metrics.GpuTemperatureC.HasValue)
        {
            GpuTempPanel.Visibility = Visibility.Visible;
            int gTemp = metrics.GpuTemperatureC.Value;
            GpuTempText.Text = $"{gTemp}°";
            if (gTemp >= 85)
                GpuTempText.Foreground = new WpfSolidColorBrush(WpfColor.FromRgb(0xEF, 0x44, 0x44));
            else if (gTemp >= 75)
                GpuTempText.Foreground = new WpfSolidColorBrush(WpfColor.FromRgb(0xF5, 0x9E, 0x0B));
            else
                GpuTempText.Foreground = new WpfSolidColorBrush(WpfColor.FromRgb(0x38, 0xBD, 0xF8));
        }
        else
        {
            GpuTempPanel.Visibility = Visibility.Collapsed;
        }

        // CPU dinamik renklendirme
        if (metrics.CpuUsagePercent > 85)
            CpuText.Foreground = new WpfSolidColorBrush(WpfColor.FromRgb(0xEF, 0x44, 0x44));
        else if (metrics.CpuUsagePercent > 50)
            CpuText.Foreground = new WpfSolidColorBrush(WpfColor.FromRgb(0xF5, 0x9E, 0x0B));
        else
            CpuText.Foreground = new WpfSolidColorBrush(WpfColor.FromRgb(0x34, 0xD3, 0x99));

        // RAM dinamik renklendirme
        if (metrics.RamUsagePercent > 85)
            RamText.Foreground = new WpfSolidColorBrush(WpfColor.FromRgb(0xEF, 0x44, 0x44));
        else if (metrics.RamUsagePercent > 70)
            RamText.Foreground = new WpfSolidColorBrush(WpfColor.FromRgb(0xF5, 0x9E, 0x0B));
        else
            RamText.Foreground = new WpfSolidColorBrush(WpfColor.FromRgb(0x60, 0xA5, 0xFA));

        // Ping paneli
        if (settings.ShowPing && metrics.PingMs >= 0)
        {
            PingPanel.Visibility = Visibility.Visible;
            PingText.Text = $"{metrics.PingMs} ms";
        }
        else
        {
            PingPanel.Visibility = Visibility.Collapsed;
        }

        // Ağ adaptörleri listesi
        var selectedNames = settings.SelectedNetworkAdapters;
        if (selectedNames.Count > 0)
        {
            GenericNetPanel.Visibility = Visibility.Collapsed;
            NetworkItemsControl.Visibility = Visibility.Visible;

            var adapterVms = new List<ModernNetworkAdapterItemVm>();
            foreach (var selName in selectedNames)
            {
                var match = metrics.Adapters.FirstOrDefault(a => string.Equals(a.Name, selName, StringComparison.OrdinalIgnoreCase));
                string downText = match != null ? $"↓{match.DownloadSpeedText}" : "↓0 B/s";
                string upText = match != null ? $"↑{match.UploadSpeedText}" : "↑0 B/s";

                adapterVms.Add(new ModernNetworkAdapterItemVm
                {
                    Name = selName,
                    StatusIndicator = match?.IsUp == true ? "●" : "○",
                    StatusBrush = match?.IsUp == true ? _colorUp : _colorDown,
                    DownloadSpeedText = downText,
                    UploadSpeedText = upText,
                    UploadVisibility = settings.ShowUploadSpeed ? Visibility.Visible : Visibility.Collapsed,
                    AdapterFontSize = adapterFs,
                    SpeedFontSize = baseFs,
                    SpeedColumnWidth = speedColWidth
                });
            }
            NetworkItemsControl.ItemsSource = adapterVms;
        }
        else
        {
            NetworkItemsControl.Visibility = Visibility.Collapsed;
            GenericNetPanel.Visibility = Visibility.Visible;

            double totalRx = metrics.Adapters.Sum(a => a.DownloadBytesPerSec);
            double totalTx = metrics.Adapters.Sum(a => a.UploadBytesPerSec);
            GenericDownloadText.Text = $"↓{FormatSpeed(totalRx)}";
            GenericUploadText.Text = $"↑{FormatSpeed(totalTx)}";
            GenericUploadBorder.Visibility = settings.ShowUploadSpeed ? Visibility.Visible : Visibility.Collapsed;
        }

        RootBorder.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        Width = double.NaN;
        Height = double.NaN;
        UpdateLayout();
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
        try
        {
            nint taskbarHwnd = TaskbarHwnd != nint.Zero ? TaskbarHwnd : FindWindow("Shell_TrayWnd", null);
            if (taskbarHwnd == nint.Zero || !GetWindowRect(taskbarHwnd, out var rect)) return;

            var source = PresentationSource.FromVisual(this);
            double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

            double taskbarLeft = rect.Left / dpiX;
            double taskbarTop = rect.Top / dpiY;
            double taskbarHeight = (rect.Bottom - rect.Top) / dpiY;

            double widgetHeight = (ActualHeight > 0 && !double.IsNaN(ActualHeight)) ? ActualHeight : (RootBorder.DesiredSize.Height > 0 ? RootBorder.DesiredSize.Height : 28);

            Left = taskbarLeft + _offsetLeftPx;
            Top = taskbarTop + (taskbarHeight - widgetHeight) / 2.0;
        }
        catch { }
    }

    private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        LeftClicked?.Invoke();
    }

    private void Window_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        try
        {
            Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true });
        }
        catch { }
    }
}
