using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using AsiLiKo.Module.BatteryMonitor.Models;
using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfSolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace AsiLiKo.Module.BatteryMonitor.Views;

public sealed class TaskbarDeviceItemVm
{
    public required string Glyph { get; init; }
    public required string PercentText { get; init; }
    public required string TooltipText { get; init; }
    public required WpfBrush AccentBrush { get; init; }
    public required WpfBrush TextBrush { get; init; }
    public required Visibility ChargingVisibility { get; init; }
    public bool IsCritical { get; init; }
}

public partial class TaskbarWidgetWindow : Window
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
    private static extern nint FindWindowEx(nint hwndParent, nint hwndChildAfter, string lpszClass, string? lpszWindow);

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
    private nint _targetTaskbarHwnd;
    private bool _isPrimaryTaskbar = true;

    public event Action? LeftClicked;
    public event Action? RightClicked;

    public TaskbarWidgetWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        SizeChanged += (_, _) => PositionForAssignedTaskbar();
        RootBorder.SizeChanged += (_, _) => PositionForAssignedTaskbar();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        int exStyle = GetWindowLong(_hwnd, GwlExStyle);
        SetWindowLong(_hwnd, GwlExStyle, exStyle | WsExToolWindow | WsExNoActivate);
        PositionForAssignedTaskbar();
        EnsureTopmostZOrder();
    }

    public void EnsureTopmostZOrder()
    {
        if (_hwnd == nint.Zero || !IsVisible || AsiLiKo.Contracts.FullscreenGuard.IsTrayMenuOpen) return;
        SetWindowPos(_hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
    }

    public void AssignTaskbar(nint taskbarHwnd, bool isPrimary)
    {
        _targetTaskbarHwnd = taskbarHwnd;
        _isPrimaryTaskbar = isPrimary;
        PositionForAssignedTaskbar();
    }

    public void UpdateDevices(IReadOnlyList<BatteryDeviceInfo> devices, BatteryMonitorSettings settings)
    {
        var visible = devices
            .Where(d => !settings.HiddenDeviceKeys.Contains(d.Key) &&
                        !settings.UntrackedDeviceKeys.Contains(d.Key) &&
                        (settings.ShowDisconnectedDevices || d.IsConnected))
            .ToList();

        if (visible.Count == 0)
        {
            Hide();
            return;
        }

        DevicesItemsControl.ItemsSource = visible.Select(d =>
        {
            int lowThreshold = settings.GetEffectiveLowThreshold(d.Key);
            int criticalThreshold = settings.CriticalBatteryThreshold;
            string displayName = settings.GetEffectiveName(d.Key, d.Name);
            var color = GetStatusColor(d, lowThreshold, criticalThreshold);
            var accentBrush = new WpfSolidColorBrush(color);
            bool isCritical = (d.Percent ?? 100) <= criticalThreshold;

            return new TaskbarDeviceItemVm
            {
                Glyph = d.KindGlyph,
                PercentText = d.DisplayPercentText,
                TooltipText = $"{displayName}\nPil: {d.DisplayPercentText}\nBağlantı: {d.ConnectionVia}",
                AccentBrush = accentBrush,
                TextBrush = WpfBrushes.White,
                ChargingVisibility = d.IsCharging ? Visibility.Visible : Visibility.Collapsed,
                IsCritical = isCritical
            };
        }).ToList();

        if (!IsVisible)
            Show();

        // Öğe sayısı veya içeriği değiştikçe pencere genişliğini anında doğru hesaplamak için layout ölçümünü zorla
        RootBorder.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        Width = double.NaN;
        Height = double.NaN;
        UpdateLayout();
        PositionForAssignedTaskbar();

        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            UpdateLayout();
            PositionForAssignedTaskbar();
        });
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () =>
        {
            PositionForAssignedTaskbar();
        });
    }

    private static WpfColor GetStatusColor(BatteryDeviceInfo device, int lowThreshold, int criticalThreshold)
    {
        int percent = device.Percent ?? 100;
        if (percent <= criticalThreshold) return WpfColor.FromRgb(0xEF, 0x44, 0x44);
        if (percent <= lowThreshold) return WpfColor.FromRgb(0xF5, 0x9E, 0x0B);
        return WpfColor.FromRgb(0x34, 0xD3, 0x99);
    }

    public void PositionForAssignedTaskbar()
    {
        if (_targetTaskbarHwnd == nint.Zero || !IsVisible) return;

        if (!GetWindowRect(_targetTaskbarHwnd, out var taskbarRect)) return;

        double dpiScale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double taskbarRight = taskbarRect.Right / dpiScale;
        double taskbarBottom = taskbarRect.Bottom / dpiScale;
        double taskbarHeight = (taskbarRect.Bottom - taskbarRect.Top) / dpiScale;

        nint trayHwnd = FindWindowEx(_targetTaskbarHwnd, nint.Zero, "TrayNotifyWnd", null);
        double trayLeft;

        if (trayHwnd != nint.Zero && GetWindowRect(trayHwnd, out var trayRect))
        {
            trayLeft = trayRect.Left / dpiScale;
        }
        else
        {
            trayLeft = taskbarRight - 150;
        }

        double widgetWidth = RootBorder.ActualWidth > 0 ? RootBorder.ActualWidth : (RootBorder.DesiredSize.Width > 0 ? RootBorder.DesiredSize.Width : 60);
        double widgetHeight = RootBorder.ActualHeight > 0 ? RootBorder.ActualHeight : (RootBorder.DesiredSize.Height > 0 ? RootBorder.DesiredSize.Height : 28);
        double windowWidth = (ActualWidth > 0 && !double.IsNaN(ActualWidth)) ? ActualWidth : widgetWidth;
        double windowHeight = (ActualHeight > 0 && !double.IsNaN(ActualHeight)) ? ActualHeight : widgetHeight;

        // Border sağa hizalı olduğu için pencere solunu hesaplarken windowWidth farkını hesaba katıyoruz:
        // Border'ın sağ kenarı = Left + windowWidth
        // Hedeflenen Border sağ kenarı = trayLeft - 8
        Left = trayLeft - windowWidth - 8;
        Top = taskbarBottom - ((taskbarHeight + windowHeight) / 2);
    }

    private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => LeftClicked?.Invoke();
    private void Window_MouseRightButtonUp(object sender, MouseButtonEventArgs e) => RightClicked?.Invoke();
}
