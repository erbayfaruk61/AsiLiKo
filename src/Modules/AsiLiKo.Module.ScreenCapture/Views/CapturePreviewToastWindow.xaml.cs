using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AsiLiKo.Module.ScreenCapture.Views;

public partial class CapturePreviewToastWindow : Window
{
    private readonly BitmapSource _imageSource;
    private readonly string? _savedFilePath;
    private DispatcherTimer? _closeTimer;

    public CapturePreviewToastWindow(BitmapSource imageSource, string? savedFilePath = null)
    {
        _imageSource = imageSource;
        _savedFilePath = savedFilePath;
        InitializeComponent();
        PreviewImage.Source = imageSource;

        if (!string.IsNullOrEmpty(savedFilePath))
        {
            StatusText.Text = "Sol tık: Düzenle  ·  Sağ tık: Klasörde Göster";
        }
        else
        {
            StatusText.Text = "Panoya kopyalandı (Düzenlemek için tıkla)";
        }

        PositionBottomRight();
        StartAutoHideTimer();
    }

    private void PositionBottomRight()
    {
        // Görev çubuğunun üstünde kalması için SystemParameters.WorkArea kullan
        // ve ilave güvenli ofset (16px sağ, 16px alt) uygula
        var work = SystemParameters.WorkArea;
        Left = work.Right - Width - 16;
        Top = work.Bottom - Height - 16;
    }

    private void StartAutoHideTimer()
    {
        _closeTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5)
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
        _closeTimer?.Stop();
        Close();

        // Sol tık: Basit fotoğraf düzenleyiciyi aç
        var editor = new ImageEditorWindow(_imageSource, _savedFilePath);
        editor.Show();
        editor.Activate();
    }

    private void Border_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        _closeTimer?.Stop();
        Close();

        // Sağ tık: Dosyanın diskteki konumunu aç ve seçili göster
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
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();
}
