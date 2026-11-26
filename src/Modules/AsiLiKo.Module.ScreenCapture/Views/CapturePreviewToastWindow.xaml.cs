using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AsiLiKo.Module.ScreenCapture.Views;

public partial class CapturePreviewToastWindow : Window
{
    private readonly string? _savedFilePath;
    private DispatcherTimer? _closeTimer;

    public CapturePreviewToastWindow(BitmapSource imageSource, string? savedFilePath = null)
    {
        _savedFilePath = savedFilePath;
        InitializeComponent();
        PreviewImage.Source = imageSource;

        if (!string.IsNullOrEmpty(savedFilePath))
        {
            StatusText.Text = "Panoya kopyalandı ve kaydedildi (Açmak için tıkla)";
        }
        else
        {
            StatusText.Text = "Panoya kopyalandı";
        }

        PositionBottomRight();
        StartAutoHideTimer();
    }

    private void PositionBottomRight()
    {
        var work = SystemParameters.WorkArea;
        Left = work.Right - Width - 16;
        Top = work.Bottom - Height - 16;
    }

    private void StartAutoHideTimer()
    {
        _closeTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(4)
        };
        _closeTimer.Tick += (_, _) =>
        {
            _closeTimer.Stop();
            Close();
        };
        _closeTimer.Start();
    }

    private void Border_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!string.IsNullOrEmpty(_savedFilePath) && File.Exists(_savedFilePath))
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{_savedFilePath}\"",
                    UseShellExecute = true
                });
            }
            catch { }
        }
        Close();
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();
}
