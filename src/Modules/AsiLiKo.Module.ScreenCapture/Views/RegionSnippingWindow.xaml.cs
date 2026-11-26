using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using System.Windows.Input;
using WinForms = System.Windows.Forms;
using WpfPoint = System.Windows.Point;

namespace AsiLiKo.Module.ScreenCapture.Views;

public partial class RegionSnippingWindow : Window
{
    private WpfPoint _startPoint;
    private bool _isSelecting;
    public Rectangle? SelectedRegion { get; private set; }

    public RegionSnippingWindow()
    {
        InitializeComponent();
        PositionAcrossAllMonitors();
        Loaded += (_, _) =>
        {
            Activate();
            Focus();
        };
    }

    private void PositionAcrossAllMonitors()
    {
        var bounds = WinForms.SystemInformation.VirtualScreen;
        Left = bounds.X;
        Top = bounds.Y;
        Width = bounds.Width;
        Height = bounds.Height;
    }

    private void OverlayCanvas_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            _isSelecting = true;
            _startPoint = e.GetPosition(OverlayCanvas);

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

        var endPoint = e.GetPosition(OverlayCanvas);
        int x = (int)Math.Min(_startPoint.X, endPoint.X) + (int)Left;
        int y = (int)Math.Min(_startPoint.Y, endPoint.Y) + (int)Top;
        int w = (int)Math.Abs(endPoint.X - _startPoint.X);
        int h = (int)Math.Abs(endPoint.Y - _startPoint.Y);

        if (w > 5 && h > 5)
        {
            SelectedRegion = new Rectangle(x, y, w, h);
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

