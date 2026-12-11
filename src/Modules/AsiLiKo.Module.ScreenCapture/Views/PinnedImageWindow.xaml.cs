using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace AsiLiKo.Module.ScreenCapture.Views;

public partial class PinnedImageWindow : Window
{
    private double _scale = 1.0;
    private readonly double _baseWidth;
    private readonly double _baseHeight;

    public PinnedImageWindow(BitmapSource image)
    {
        InitializeComponent();

        double maxW = SystemParameters.WorkArea.Width * 0.65;
        double maxH = SystemParameters.WorkArea.Height * 0.65;

        double w = image.PixelWidth;
        double h = image.PixelHeight;
        double ratio = Math.Min(1.0, Math.Min(maxW / Math.Max(1, w), maxH / Math.Max(1, h)));

        _baseWidth = Math.Max(120, w * ratio);
        _baseHeight = Math.Max(80, h * ratio);

        PinnedImage.Source = image;
        PinnedImage.Width = _baseWidth;
        PinnedImage.Height = _baseHeight;

        Left = (SystemParameters.WorkArea.Width - _baseWidth) / 2;
        Top = (SystemParameters.WorkArea.Height - _baseHeight) / 2;
    }

    private void FrameBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private void FrameBorder_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        _scale = Math.Clamp(_scale + (e.Delta > 0 ? 0.1 : -0.1), 0.3, 3.0);
        PinnedImage.Width = _baseWidth * _scale;
        PinnedImage.Height = _baseHeight * _scale;
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();
}
