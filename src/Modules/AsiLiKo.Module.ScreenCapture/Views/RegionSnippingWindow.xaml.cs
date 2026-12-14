using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using System.Windows.Input;
using WinForms = System.Windows.Forms;
using WpfPoint = System.Windows.Point;

namespace AsiLiKo.Module.ScreenCapture.Views;

public partial class RegionSnippingWindow : Window
{
    private static readonly nint HwndTopmost = new(-1);
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpShowWindow = 0x0040;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    private WpfPoint _startPoint;
    private bool _isSelecting;
    public Rectangle? SelectedRegion { get; private set; }

    public RegionSnippingWindow()
    {
        InitializeComponent();
        PositionAcrossAllMonitors();
        Loaded += (_, _) =>
        {
            nint hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != nint.Zero)
            {
                SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpShowWindow);
            }
            Activate();
            Focus();
        };
    }

    private void PositionAcrossAllMonitors()
    {
        var bounds = WinForms.SystemInformation.VirtualScreen;
        double dpiX = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double dpiY = VisualTreeHelper.GetDpi(this).DpiScaleY;

        Left = bounds.X / dpiX;
        Top = bounds.Y / dpiY;
        Width = bounds.Width / dpiX;
        Height = bounds.Height / dpiY;
    }

    private void OverlayCanvas_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            _isSelecting = true;
            _startPoint = e.GetPosition(OverlayCanvas);
            OverlayCanvas.CaptureMouse();

            Canvas.SetLeft(SelectionBox, _startPoint.X);
            Canvas.SetTop(SelectionBox, _startPoint.Y);
            SelectionBox.Width = 0;
            SelectionBox.Height = 0;
            SelectionBox.Visibility = Visibility.Visible;
            DimensionBadge.Visibility = Visibility.Visible;
        }
    }

    private void OverlayCanvas_MouseMove(object sender, WpfMouseEventArgs e)
    {
        if (!_isSelecting) return;

        var currentPoint = e.GetPosition(OverlayCanvas);

        double x = Math.Min(_startPoint.X, currentPoint.X);
        double y = Math.Min(_startPoint.Y, currentPoint.Y);
        double w = Math.Abs(currentPoint.X - _startPoint.X);
        double h = Math.Abs(currentPoint.Y - _startPoint.Y);

        Canvas.SetLeft(SelectionBox, x);
        Canvas.SetTop(SelectionBox, y);
        SelectionBox.Width = w;
        SelectionBox.Height = h;

        // Rozet konumu
        Canvas.SetLeft(DimensionBadge, x);
        Canvas.SetTop(DimensionBadge, Math.Max(0, y - 28));
        DimensionText.Text = $"{(int)w} × {(int)h}";
    }

    private void OverlayCanvas_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isSelecting) return;
        _isSelecting = false;
        OverlayCanvas.ReleaseMouseCapture();

        var endPoint = e.GetPosition(OverlayCanvas);

        double dpiX = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double dpiY = VisualTreeHelper.GetDpi(this).DpiScaleY;

        double logicalX = Math.Min(_startPoint.X, endPoint.X) + Left;
        double logicalY = Math.Min(_startPoint.Y, endPoint.Y) + Top;
        double logicalW = Math.Abs(endPoint.X - _startPoint.X);
        double logicalH = Math.Abs(endPoint.Y - _startPoint.Y);

        int physicalX = (int)Math.Round(logicalX * dpiX);
        int physicalY = (int)Math.Round(logicalY * dpiY);
        int physicalW = (int)Math.Round(logicalW * dpiX);
        int physicalH = (int)Math.Round(logicalH * dpiY);

        if (physicalW > 5 && physicalH > 5)
        {
            SelectedRegion = new Rectangle(physicalX, physicalY, physicalW, physicalH);
            DialogResult = true;
        }
        else
        {
            DialogResult = false;
        }

        Close();
    }

    private void Window_PreviewKeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
            e.Handled = true;
        }
    }
}

