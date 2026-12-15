using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AsiLiKo.Module.ColorPicker.Services;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;
using WpfColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;
using Key = System.Windows.Input.Key;

namespace AsiLiKo.Module.ColorPicker.Views;

/// <summary>
/// Ekranın o anki görüntüsünü dondurup imlecin altındaki pikselin rengini büyüteçle gösterir.
/// Renk dondurulan görüntüden okunur; böylece açılan pencere veya imleç rengi bozmaz.
/// </summary>
public partial class ColorPickerOverlay : Window
{
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X; public int Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hWnd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hWnd, nint after, int x, int y, int cx, int cy, uint flags);

    private static readonly int[] ZoomSteps = [7, 11, 15, 21, 31];
    private const double LoupeSize = 154;

    private readonly Drawing.Rectangle _screen;
    private readonly byte[] _pixels;   // BGRA, sanal ekranın tamamı
    private readonly int _stride;
    private int _zoomIndex = 1;
    private int _px, _py;              // imlecin altındaki pikselin görüntüdeki konumu
    private WriteableBitmap? _loupeBitmap;

    public WpfColor? PickedColor { get; private set; }

    public ColorPickerOverlay()
    {
        _screen = WinForms.SystemInformation.VirtualScreen;
        using (var bmp = new Drawing.Bitmap(_screen.Width, _screen.Height, Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (var g = Drawing.Graphics.FromImage(bmp))
                g.CopyFromScreen(_screen.X, _screen.Y, 0, 0, _screen.Size, Drawing.CopyPixelOperation.SourceCopy);

            var data = bmp.LockBits(new Drawing.Rectangle(0, 0, bmp.Width, bmp.Height),
                Drawing.Imaging.ImageLockMode.ReadOnly, Drawing.Imaging.PixelFormat.Format32bppArgb);
            _stride = data.Stride;
            _pixels = new byte[_stride * bmp.Height];
            Marshal.Copy(data.Scan0, _pixels, 0, _pixels.Length);
            bmp.UnlockBits(data);
        }

        InitializeComponent();

        double dpiX = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double dpiY = VisualTreeHelper.GetDpi(this).DpiScaleY;
        Left = _screen.X / dpiX;
        Top = _screen.Y / dpiY;
        Width = _screen.Width / dpiX;
        Height = _screen.Height / dpiY;

        // Pencereyi sanal ekranın fiziksel sınırlarına tam oturt (ekran ölçeğinden bağımsız)
        SourceInitialized += (_, _) => FitToScreen();

        Loaded += (_, _) =>
        {
            FitToScreen();
            UpdateLayout();
            SetForegroundWindow(new WindowInteropHelper(this).Handle);
            Activate();
            Focus();
            Keyboard.Focus(this);
            PlaceHint();
            Refresh();
        };
        MouseMove += (_, _) => Refresh();
        MouseLeftButtonDown += (_, _) => Pick();
        MouseRightButtonDown += (_, _) => Cancel();
        MouseWheel += OnWheel;
        PreviewKeyDown += OnKey;
        Deactivated += (_, _) => { if (IsVisible && DialogResult is null) Cancel(); };
    }

    private void FitToScreen() =>
        SetWindowPos(new WindowInteropHelper(this).Handle, new nint(-1), _screen.X, _screen.Y, _screen.Width, _screen.Height, 0x0010);

    private void PlaceHint()
    {
        HintBar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        // Birincil ekranın üst ortası; fiziksel koordinatlar pencere oranıyla DIP'e çevrilir
        var primary = WinForms.Screen.PrimaryScreen?.Bounds ?? _screen;
        double scale = (Root.ActualWidth > 0 ? Root.ActualWidth : ActualWidth) / _screen.Width;
        double centerX = (primary.X - _screen.X + primary.Width / 2.0) * scale;
        Canvas.SetLeft(HintBar, centerX - HintBar.DesiredSize.Width / 2);
        Canvas.SetTop(HintBar, (primary.Y - _screen.Y) * scale + 18);
    }

    /// <summary>Görüntüdeki (sanal ekranın sol üstüne göre) pikselin rengi.</summary>
    private WpfColor ColorAt(int px, int py)
    {
        if (px < 0 || py < 0 || px >= _screen.Width || py >= _screen.Height) return Colors.Black;
        int i = py * _stride + px * 4;
        return WpfColor.FromRgb(_pixels[i + 2], _pixels[i + 1], _pixels[i]);
    }

    private void Refresh()
    {
        // İmlecin pencere içindeki yeri, görüntüye oranlanarak piksele çevrilir. Pencere ve görüntü
        // aynı alanı kapladığı için bu, ekran ölçeği ve DPI sanallaştırmasından etkilenmez.
        var pos = Mouse.GetPosition(Root);
        double w = Root.ActualWidth > 0 ? Root.ActualWidth : ActualWidth;
        double h = Root.ActualHeight > 0 ? Root.ActualHeight : ActualHeight;
        _px = (int)Math.Floor(pos.X * _screen.Width / w);
        _py = (int)Math.Floor(pos.Y * _screen.Height / h);

        int n = ZoomSteps[_zoomIndex];
        if (_loupeBitmap is null || _loupeBitmap.PixelWidth != n)
        {
            _loupeBitmap = new WriteableBitmap(n, n, 96, 96, PixelFormats.Bgra32, null);
            LoupeImage.Source = _loupeBitmap;
            CenterBox.Width = CenterBox.Height = LoupeSize / n + 2;
        }

        var buffer = new byte[n * n * 4];
        int half = n / 2;
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            var c = ColorAt(_px - half + x, _py - half + y);
            int i = (y * n + x) * 4;
            buffer[i] = c.B; buffer[i + 1] = c.G; buffer[i + 2] = c.R; buffer[i + 3] = 255;
        }
        _loupeBitmap.WritePixels(new Int32Rect(0, 0, n, n), buffer, n * 4, 0);

        var color = ColorAt(_px, _py);
        Swatch.Background = new SolidColorBrush(color);
        HexText.Text = ColorFormats.Hex(color);
        RgbText.Text = $"{color.R}, {color.G}, {color.B}";

        // Büyüteci imlecin sağ altına koy; ekran kenarındaysa diğer tarafa geç
        Loupe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double lw = Loupe.DesiredSize.Width, lh = Loupe.DesiredSize.Height;
        double left = pos.X + 22, top = pos.Y + 22;
        if (left + lw > w) left = pos.X - 22 - lw;
        if (top + lh > h) top = pos.Y - 22 - lh;
        Canvas.SetLeft(Loupe, Math.Max(0, left));
        Canvas.SetTop(Loupe, Math.Max(0, top));
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        // Yukarı = yakınlaş (daha az piksel, daha büyük kareler)
        _zoomIndex = Math.Clamp(_zoomIndex + (e.Delta > 0 ? -1 : 1), 0, ZoomSteps.Length - 1);
        Refresh();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        int step = Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift) ? 10 : 1;
        switch (e.Key)
        {
            case Key.Escape: Cancel(); break;
            case Key.Enter or Key.Space: Pick(); break;
            case Key.Left: Nudge(-step, 0); break;
            case Key.Right: Nudge(step, 0); break;
            case Key.Up: Nudge(0, -step); break;
            case Key.Down: Nudge(0, step); break;
            default: return;
        }
        e.Handled = true;
    }

    private void Nudge(int dx, int dy)
    {
        GetCursorPos(out var p);
        SetCursorPos(p.X + dx, p.Y + dy);
        Refresh();
    }

    private void Pick()
    {
        Refresh();
        PickedColor = ColorAt(_px, _py);
        DialogResult = true;
    }

    private void Cancel()
    {
        if (DialogResult is null) DialogResult = false;
    }
}
