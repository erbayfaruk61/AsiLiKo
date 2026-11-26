using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using WpfClipboard = System.Windows.Clipboard;
using WpfMouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;

namespace AsiLiKo.Module.ScreenCapture.Views;

public partial class PinnedImageWindow : Window
{
    private readonly BitmapSource _bitmap;
    private double _currentOpacity = 1.0;

    public PinnedImageWindow(BitmapSource image)
    {
        InitializeComponent();
        _bitmap = image;
        PinnedImage.Source = image;

        // Görselin ekran dışına taşmasını engelle
        double screenWidth = SystemParameters.PrimaryScreenWidth * 0.85;
        double screenHeight = SystemParameters.PrimaryScreenHeight * 0.85;
        PinnedImage.MaxWidth = screenWidth;
        PinnedImage.MaxHeight = screenHeight;

        MouseDoubleClick += Window_MouseDoubleClick;
    }

    private void Window_MouseLeftButtonDown(object sender, WpfMouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Window_MouseDoubleClick(object sender, WpfMouseButtonEventArgs e)
    {
        Close();
    }

    private void CopyBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            WpfClipboard.SetImage(_bitmap);
        }
        catch { }
    }

    private void OpacityBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_currentOpacity >= 0.99)
        {
            _currentOpacity = 0.75;
            OpacityBtn.Content = "🌓 %75";
        }
        else if (_currentOpacity >= 0.74)
        {
            _currentOpacity = 0.50;
            OpacityBtn.Content = "🌓 %50";
        }
        else
        {
            _currentOpacity = 1.0;
            OpacityBtn.Content = "🌓 %100";
        }

        Opacity = _currentOpacity;
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
