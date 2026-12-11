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
    private readonly string? _saveDirectory;
    private DispatcherTimer? _closeTimer;

    public CapturePreviewToastWindow(BitmapSource imageSource, string? savedFilePath = null, string? saveDirectory = null)
    {
        _imageSource = imageSource;
        _savedFilePath = savedFilePath;
        _saveDirectory = saveDirectory;
        InitializeComponent();
        PreviewImage.Source = imageSource;

        if (!string.IsNullOrEmpty(savedFilePath))
        {
            StatusText.Text = "Sol tık: Düzenle · Sağ tık: Dosyayı Seç";
        }
        else
        {
            StatusText.Text = "Panoya kopyalandı";
            DeleteBtn.Visibility = Visibility.Collapsed;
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

        // Sağ tık: Dosya varsa seçili aç, yoksa klasörü aç
        OpenTargetFolder(selectFile: true);
    }

    private void PinBtn_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _closeTimer?.Stop();
        Close();
        var pinWin = new PinnedImageWindow(_imageSource);
        pinWin.Show();
    }

    private async void OcrBtn_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _closeTimer?.Stop();

        try
        {
            string text = await Services.OcrService.ExtractTextAsync(_imageSource);
            Close();

            if (string.IsNullOrWhiteSpace(text))
            {
                AsiLiKo.Contracts.NotificationHub.ShowInfo("AsiLiKo OCR", "Görselde okunabilir bir metin tespit edilemedi.");
            }
            else
            {
                var ocrWin = new OcrResultWindow(text);
                ocrWin.Show();
                ocrWin.Activate();
            }
        }
        catch (Exception ex)
        {
            AsiLiKo.Contracts.NotificationHub.ShowError("AsiLiKo OCR", $"Metin tanıma hatası:\n{ex.Message}");
        }
    }

    private void OpenFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _closeTimer?.Stop();
        Close();
        OpenTargetFolder(selectFile: false);
    }

    private void DeleteBtn_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _closeTimer?.Stop();

        try
        {
            if (!string.IsNullOrEmpty(_savedFilePath) && File.Exists(_savedFilePath))
            {
                File.Delete(_savedFilePath);
            }
        }
        catch (Exception ex)
        {
            AsiLiKo.Contracts.NotificationHub.ShowError("AsiLiKo", $"Dosya silinemedi:\n{ex.Message}");
        }

        Close();
    }

    private void OpenTargetFolder(bool selectFile)
    {
        try
        {
            if (selectFile && !string.IsNullOrEmpty(_savedFilePath) && File.Exists(_savedFilePath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{_savedFilePath}\"",
                    UseShellExecute = true
                });
                return;
            }

            string defaultDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
            string targetDir = !string.IsNullOrWhiteSpace(_saveDirectory) ? _saveDirectory : defaultDir;

            if (!string.IsNullOrEmpty(_savedFilePath))
            {
                string? parent = Path.GetDirectoryName(_savedFilePath);
                if (!string.IsNullOrEmpty(parent)) targetDir = parent;
            }

            if (!Directory.Exists(targetDir))
            {
                Directory.CreateDirectory(targetDir);
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = targetDir,
                UseShellExecute = true
            });
        }
        catch { }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();
}
