using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using System.Windows.Input;
using WinForms = System.Windows.Forms;
using WpfPoint = System.Windows.Point;

namespace AsiLiKo.Module.ScreenCapture.Views;

public partial class RegionSnippingWindow : Window
{
    private static readonly nint HwndTopmost = new(-1);
    private const uint SwpShowWindow = 0x0040;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    private WpfPoint _startPoint;
    private bool _isSelecting;
    public Rectangle? SelectedRegion { get; private set; }

    public RegionSnippingWindow()
    {
        InitializeComponent();
        // Pencere sanal ekranın fiziksel sınırlarına oturtulur (ekran ölçeğinden bağımsız)
        SourceInitialized += (_, _) => FitToScreen();
        Loaded += (_, _) =>
        {
            FitToScreen();
            Activate();
            Focus();
        };
    }

    private void FitToScreen()
    {
        var b = WinForms.SystemInformation.VirtualScreen;
        SetWindowPos(new WindowInteropHelper(this).Handle, HwndTopmost, b.X, b.Y, b.Width, b.Height, SwpShowWindow);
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

        // PointToScreen doğrudan fiziksel ekran pikseli verir; ölçek hesabı gerekmez
        var from = OverlayCanvas.PointToScreen(_startPoint);
        var to = OverlayCanvas.PointToScreen(endPoint);

        int physicalX = (int)Math.Round(Math.Min(from.X, to.X));
        int physicalY = (int)Math.Round(Math.Min(from.Y, to.Y));
        int physicalW = (int)Math.Round(Math.Abs(to.X - from.X));
        int physicalH = (int)Math.Round(Math.Abs(to.Y - from.Y));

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

