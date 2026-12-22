using System.Windows;
using System.Windows.Controls;
using AsiLiKo.Module.Ring.Models;
using AsiLiKo.Module.Ring.Services;

namespace AsiLiKo.Module.Ring.Views;

public partial class RingSettingsControl : UserControl
{
    private readonly RingSettings _settings;
    private readonly Action? _onSettingsChanged;
    private bool _isLoading;
    private System.Windows.Threading.DispatcherTimer? _pickerTimer;
    private int _pickerSecondsLeft;

    public RingSettingsControl(RingSettings settings, Action? onSettingsChanged = null)
    {
        _settings = settings;
        _onSettingsChanged = onSettingsChanged;
        InitializeComponent();
        LoadValues();
        RefreshFfmpegStatus();
        RefreshUpscaleStatus();
        // Ring çıkarma sırasında da şifre kaydedebilir: ekran her göründüğünde yeniden oku
        IsVisibleChanged += (_, _) => { if (IsVisible) RefreshPasswords(); };
        RefreshPasswords();
    }

    private void RefreshPasswords()
    {
        PasswordList.Children.Clear();
        var passwords = ArchivePasswords.Load();
        if (passwords.Count == 0)
        {
            PasswordList.Children.Add(Muted("Kayıtlı şifre yok."));
            return;
        }

        for (int i = 0; i < passwords.Count; i++)
        {
            string password = passwords[i];
            var text = Muted("••••••••");
            text.VerticalAlignment = VerticalAlignment.Center;

            var show = RowButton("Göster", $"{i + 1}. şifreyi göster");
            show.Click += (_, _) =>
            {
                bool hidden = (string)show.Content == "Göster";
                text.Text = hidden ? password : "••••••••";
                show.Content = hidden ? "Gizle" : "Göster";
            };
            var delete = RowButton("Sil", $"{i + 1}. şifreyi sil");
            delete.Click += (_, _) => { ArchivePasswords.Remove(password); RefreshPasswords(); };

            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            DockPanel.SetDock(delete, Dock.Right);
            DockPanel.SetDock(show, Dock.Right);
            row.Children.Add(delete);
            row.Children.Add(show);
            row.Children.Add(text);
            PasswordList.Children.Add(row);
        }
    }

    private static TextBlock Muted(string text)
    {
        var block = new TextBlock { Text = text, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        block.SetResourceReference(TextBlock.ForegroundProperty, "BrushText1");
        return block;
    }

    private Button RowButton(string content, string accessibleName)
    {
        var button = new Button { Content = content, Margin = new Thickness(8, 0, 0, 0), Style = (Style)FindResource("BtnGhost") };
        System.Windows.Automation.AutomationProperties.SetName(button, accessibleName);
        return button;
    }

    private void AddPassword_Click(object sender, RoutedEventArgs e)
    {
        ArchivePasswords.Add(NewPasswordBox.Password);
        NewPasswordBox.Clear();
        RefreshPasswords();
    }

    private void NewPasswordBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) AddPassword_Click(sender, e);
    }

    private void LoadValues()
    {
        _isLoading = true;
        EnableCheck.IsChecked = _settings.IsEnabled;
        SaveNextToOriginalCheck.IsChecked = _settings.SaveNextToOriginal;
        ExcludedProcessesBox.Text = _settings.ExcludedProcesses;

        foreach (ComboBoxItem item in TriggerKeyCombo.Items)
        {
            if (string.Equals(item.Tag?.ToString(), _settings.TriggerKey, StringComparison.OrdinalIgnoreCase))
            {
                TriggerKeyCombo.SelectedItem = item;
                break;
            }
        }

        foreach (ComboBoxItem item in QualityCombo.Items)
        {
            if (int.TryParse(item.Tag?.ToString(), out int q) && q == _settings.Quality)
            {
                QualityCombo.SelectedItem = item;
                break;
            }
        }
        foreach (ComboBoxItem item in PdfDpiCombo.Items)
        {
            if (int.TryParse(item.Tag?.ToString(), out int dpi) && dpi == _settings.PdfDpi)
            {
                PdfDpiCombo.SelectedItem = item;
                break;
            }
        }
        _isLoading = false;
    }

    private void PdfDpiCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        if (PdfDpiCombo?.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int dpi))
        {
            _settings.PdfDpi = dpi;
            _onSettingsChanged?.Invoke();
        }
    }

    private void EnableCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.IsEnabled = EnableCheck.IsChecked == true;
        _onSettingsChanged?.Invoke();
    }

    private void SaveNextToOriginalCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.SaveNextToOriginal = SaveNextToOriginalCheck.IsChecked == true;
        _onSettingsChanged?.Invoke();
    }

    private void TriggerKeyCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TriggerKeyCombo?.SelectedItem is ComboBoxItem item && item.Tag is string tag)
        {
            _settings.TriggerKey = tag;
            _onSettingsChanged?.Invoke();
        }
    }

    private void QualityCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (QualityCombo?.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int q))
        {
            _settings.Quality = q;
            _onSettingsChanged?.Invoke();
        }
    }

    private void RefreshFfmpegStatus()
    {
        var ffmpeg = new FfmpegService();
        string? path = ffmpeg.ResolveFfmpegPath();
        if (path != null)
        {
            FfmpegStatusText.Text = "FFmpeg: Kurulu ve Hazır";
            FfmpegStatusText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x10, 0xB9, 0x81));
            DownloadFfmpegBtn.Visibility = Visibility.Collapsed;
        }
        else
        {
            FfmpegStatusText.Text = "FFmpeg: Kurulu Değil";
            FfmpegStatusText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF5, 0x9E, 0x0B));
            DownloadFfmpegBtn.Content = "FFmpeg İndir";
            DownloadFfmpegBtn.IsEnabled = true;
            DownloadFfmpegBtn.Visibility = Visibility.Visible;
        }
    }

    private void RefreshUpscaleStatus()
    {
        bool installed = UpscaleService.IsInstalled;
        UpscaleStatusText.Text = installed ? "Resim büyütme: Kurulu ve Hazır" : "Resim büyütme: Kurulu Değil";
        DownloadUpscaleBtn.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void DownloadUpscaleBtn_Click(object sender, RoutedEventArgs e)
    {
        DownloadUpscaleBtn.IsEnabled = false;
        DownloadUpscaleBtn.Content = "İndiriliyor...";
        UpscaleProgressBar.Visibility = Visibility.Visible;
        UpscaleProgressBar.Value = 0;

        try
        {
            await UpscaleService.DownloadAsync(new Progress<double>(p => UpscaleProgressBar.Value = p));
            RefreshUpscaleStatus();
        }
        catch (Exception ex)
        {
            UpscaleStatusText.Text = $"İndirme hatası: {ex.Message}";
            DownloadUpscaleBtn.Content = "Tekrar Dene";
            DownloadUpscaleBtn.IsEnabled = true;
        }
        finally
        {
            UpscaleProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private async void DownloadFfmpegBtn_Click(object sender, RoutedEventArgs e)
    {
        DownloadFfmpegBtn.IsEnabled = false;
        DownloadFfmpegBtn.Content = "İndiriliyor...";
        FfmpegProgressBar.Visibility = Visibility.Visible;
        FfmpegProgressBar.Value = 0;

        try
        {
            var ffmpeg = new FfmpegService();
            var progress = new Progress<double>(p => FfmpegProgressBar.Value = p);
            await ffmpeg.DownloadFfmpegAsync(progress);
            RefreshFfmpegStatus();
        }
        catch (Exception ex)
        {
            FfmpegStatusText.Text = $"FFmpeg indirme hatası: {ex.Message}";
            FfmpegStatusText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xEF, 0x44, 0x44));
            DownloadFfmpegBtn.Content = "Tekrar Dene";
            DownloadFfmpegBtn.IsEnabled = true;
        }
        finally
        {
            FfmpegProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private void ExcludedProcessesBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isLoading) return;
        _settings.ExcludedProcesses = ExcludedProcessesBox.Text.Trim();
        _onSettingsChanged?.Invoke();
    }

    private void PickAppBtn_Click(object sender, RoutedEventArgs e)
    {
        _pickerTimer?.Stop();
        _pickerSecondsLeft = 3;
        PickAppBtn.IsEnabled = false;
        PickAppBtn.Content = $"Bekleniyor ({_pickerSecondsLeft}s)";
        RingPickerHintText.Text = "Hedef uygulamanın üzerine fareyi getirin...";

        _pickerTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _pickerTimer.Tick += (_, _) =>
        {
            _pickerSecondsLeft--;
            if (_pickerSecondsLeft > 0)
            {
                PickAppBtn.Content = $"Bekleniyor ({_pickerSecondsLeft}s)";
                return;
            }

            _pickerTimer.Stop();
            CaptureProcessUnderCursor();
            PickAppBtn.Content = "Uygulama Bul";
            PickAppBtn.IsEnabled = true;
            RingPickerHintText.Text = "Butona basıp 3 sn içinde hariç tutulacak uygulamanın üzerine gelin";
        };
        _pickerTimer.Start();
    }

    private void CaptureProcessUnderCursor()
    {
        try
        {
            if (!GetCursorPos(out var pt)) return;
            nint raw = WindowFromPoint(pt);
            if (raw == nint.Zero) return;
            nint root = GetAncestor(raw, 2);
            nint hwnd = root != nint.Zero ? root : raw;

            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return;

            using var proc = System.Diagnostics.Process.GetProcessById((int)pid);
            string procExe = $"{proc.ProcessName}.exe";

            // Bildirimle sor; tıklanırsa (onay) istisnalara ekle
            AsiLiKo.Contracts.NotificationHub.ShowClickableInfo("Uygulama bulundu",
                $"{procExe} — Ring istisnalarına eklemek için tıklayın.",
                () => Dispatcher.Invoke(() => AddExcluded(procExe)), 8000);
        }
        catch { }
    }

    private void AddExcluded(string procExe)
    {
        try
        {
            var items = ExcludedProcessesBox.Text
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();

            if (!items.Any(i => i.Equals(procExe, StringComparison.OrdinalIgnoreCase)))
                items.Add(procExe);

            ExcludedProcessesBox.Text = string.Join(",", items);
        }
        catch { }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint WindowFromPoint(POINT Point);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint GetAncestor(nint hwnd, uint gaFlags);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);
}
