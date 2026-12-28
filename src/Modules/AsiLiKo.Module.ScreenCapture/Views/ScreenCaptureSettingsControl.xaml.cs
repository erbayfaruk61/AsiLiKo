using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WpfButton = System.Windows.Controls.Button;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfUserControl = System.Windows.Controls.UserControl;
using WinForms = System.Windows.Forms;
using AsiLiKo.Module.ScreenCapture.Constants;
using AsiLiKo.Module.ScreenCapture.Models;

namespace AsiLiKo.Module.ScreenCapture.Views;

public partial class ScreenCaptureSettingsControl : WpfUserControl
{
    private readonly ScreenCaptureSettings _settings;
    private readonly Action? _onSettingsChanged;
    private readonly Action<bool>? _setHotkeyPaused;
    private string? _editingTarget;
    private FileSystemWatcher? _watcher;
    private readonly DispatcherTimer _refreshTimer;

    public ScreenCaptureSettingsControl(ScreenCaptureSettings settings, Action? onSettingsChanged = null, Action<bool>? setHotkeyPaused = null)
    {
        _settings = settings;
        _onSettingsChanged = onSettingsChanged;
        _setHotkeyPaused = setHotkeyPaused;
        InitializeComponent();
        LoadValues();

        // Dosya yazımı bitsin diye değişiklikten kısa süre sonra yenile
        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _refreshTimer.Tick += (_, _) => { _refreshTimer.Stop(); LoadRecentShots(); };
        Loaded += (_, _) => { LoadRecentShots(); WatchFolder(); };
        Unloaded += (_, _) => { _refreshTimer.Stop(); _watcher?.Dispose(); _watcher = null; };
    }

    private string SaveDir => string.IsNullOrWhiteSpace(_settings.SaveDirectory)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots")
        : _settings.SaveDirectory;

    private void LoadValues()
    {
        ClipboardCheck.IsChecked = _settings.CopyToClipboard;
        SaveToFileCheck.IsChecked = _settings.SaveToFile;
        SoundCheck.IsChecked = _settings.PlaySound;

        RegionHotkeyText.Text = _settings.RegionHotkey;
        FullScreenHotkeyText.Text = _settings.FullScreenHotkey;
        ActiveWindowHotkeyText.Text = _settings.ActiveWindowHotkey;
        OcrHotkeyText.Text = _settings.OcrHotkey;

        SavePathBox.Text = SaveDir;
        FolderPanel.Visibility = _settings.SaveToFile ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ClipboardCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.CopyToClipboard = ClipboardCheck.IsChecked == true;
        _onSettingsChanged?.Invoke();
    }

    private void SaveToFileCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.SaveToFile = SaveToFileCheck.IsChecked == true;
        FolderPanel.Visibility = _settings.SaveToFile ? Visibility.Visible : Visibility.Collapsed;
        _onSettingsChanged?.Invoke();
    }

    private void BrowseFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new WinForms.FolderBrowserDialog();
        dialog.Description = "Ekran görüntülerinin kaydedileceği klasörü seçin";
        dialog.UseDescriptionForTitle = true;

        if (dialog.ShowDialog() == WinForms.DialogResult.OK)
        {
            _settings.SaveDirectory = dialog.SelectedPath;
            SavePathBox.Text = dialog.SelectedPath;
            _onSettingsChanged?.Invoke();
            LoadRecentShots();
            WatchFolder();
        }
    }

    private void OpenFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        string targetDir = SaveDir;

        try
        {
            if (!Directory.Exists(targetDir))
                Directory.CreateDirectory(targetDir);

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{targetDir}\"",
                UseShellExecute = false
            });
        }
        catch
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = targetDir,
                    UseShellExecute = true
                });
            }
            catch { }
        }
    }

    private void SoundCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.PlaySound = SoundCheck.IsChecked == true;
        _onSettingsChanged?.Invoke();
    }

    private void EditHotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton btn || btn.Tag is not string target) return;

        // Önceki düzenleme varsa iptal et
        RefreshHotkeyTexts();

        _editingTarget = target;
        _setHotkeyPaused?.Invoke(true);
        GetHotkeyTextBlock(target).Text = "Tuşa basın...";
        Focus();
    }

    private void ResetHotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton btn || btn.Tag is not string target) return;

        _editingTarget = null;
        _setHotkeyPaused?.Invoke(false);

        string defaultValue = target switch
        {
            "Region" => ScreenCaptureConstants.DefaultRegionHotkey,
            "FullScreen" => ScreenCaptureConstants.DefaultFullScreenHotkey,
            "ActiveWindow" => ScreenCaptureConstants.DefaultActiveWindowHotkey,
            "Ocr" => ScreenCaptureConstants.DefaultOcrHotkey,
            _ => ScreenCaptureConstants.DefaultRegionHotkey
        };

        SetHotkeySetting(target, defaultValue);
        RefreshHotkeyTexts();
        _onSettingsChanged?.Invoke();
    }

    private void UserControl_PreviewKeyDown(object sender, WpfKeyEventArgs e)
    {
        if (string.IsNullOrEmpty(_editingTarget)) return;

        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape)
        {
            _editingTarget = null;
            _setHotkeyPaused?.Invoke(false);
            RefreshHotkeyTexts();
            return;
        }

        // Sadece modifier tuşuna basıldıysa ana tuşu bekle
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            return;
        }

        CommitCapturedHotkey(key);
    }

    private void UserControl_PreviewKeyUp(object sender, WpfKeyEventArgs e)
    {
        if (string.IsNullOrEmpty(_editingTarget)) return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Snapshot)
        {
            e.Handled = true;
            CommitCapturedHotkey(key);
        }
    }

    private void CommitCapturedHotkey(Key key)
    {
        if (string.IsNullOrEmpty(_editingTarget)) return;

        var parts = new List<string>();
        var mods = Keyboard.Modifiers;
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");

        string keyName = key switch
        {
            Key.Snapshot => "Print Screen",
            _ => key.ToString()
        };
        parts.Add(keyName);

        string formatted = string.Join(" + ", parts);
        SetHotkeySetting(_editingTarget, formatted);
        _editingTarget = null;
        _setHotkeyPaused?.Invoke(false);
        RefreshHotkeyTexts();
        _onSettingsChanged?.Invoke();
    }

    private void RefreshHotkeyTexts()
    {
        RegionHotkeyText.Text = _settings.RegionHotkey;
        FullScreenHotkeyText.Text = _settings.FullScreenHotkey;
        ActiveWindowHotkeyText.Text = _settings.ActiveWindowHotkey;
        OcrHotkeyText.Text = _settings.OcrHotkey;
    }

    private System.Windows.Controls.TextBlock GetHotkeyTextBlock(string target) => target switch
    {
        "Region" => RegionHotkeyText,
        "FullScreen" => FullScreenHotkeyText,
        "ActiveWindow" => ActiveWindowHotkeyText,
        "Ocr" => OcrHotkeyText,
        _ => RegionHotkeyText
    };

    private void SetHotkeySetting(string target, string value)
    {
        switch (target)
        {
            case "Region": _settings.RegionHotkey = value; break;
            case "FullScreen": _settings.FullScreenHotkey = value; break;
            case "ActiveWindow": _settings.ActiveWindowHotkey = value; break;
            case "Ocr": _settings.OcrHotkey = value; break;
        }
    }

    /// <summary>Önizleme kartındaki tek bir görüntü.</summary>
    public sealed record Shot(string FilePath, string Name, string Tip, BitmapSource Thumb);

    private void LoadRecentShots()
    {
        var shots = new List<Shot>();
        try
        {
            if (Directory.Exists(SaveDir))
            {
                foreach (var file in new DirectoryInfo(SaveDir).GetFiles("*.png").OrderByDescending(f => f.LastWriteTime))
                {
                    try
                    {
                        shots.Add(new Shot(file.FullName, file.Name,
                            $"{file.Name}\n{file.LastWriteTime:g}\nTıkla: aç · Sağ tık: diğer işlemler",
                            LoadImage(file.FullName, 240)));
                    }
                    catch { } // bozuk ya da henüz yazılan dosya atlanır
                    if (shots.Count == 6) break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        RecentList.ItemsSource = shots;
        NoShotsText.Visibility = shots.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void WatchFolder()
    {
        _watcher?.Dispose();
        _watcher = null;
        if (!Directory.Exists(SaveDir)) return;

        try
        {
            _watcher = new FileSystemWatcher(SaveDir, "*.png");
            FileSystemEventHandler changed = (_, _) => Dispatcher.BeginInvoke(() => { _refreshTimer.Stop(); _refreshTimer.Start(); });
            _watcher.Created += changed;
            _watcher.Changed += changed;
            _watcher.Deleted += changed;
            _watcher.Renamed += (s, e) => changed(s, e);
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException) { } // izlenemeyen klasör: sekme açılınca yenilenir
    }

    // Dosyayı kilitlemeden okur
    private static BitmapSource LoadImage(string path, int decodeWidth = 0)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.DecodePixelWidth = decodeWidth;
        img.StreamSource = fs;
        img.EndInit();
        img.Freeze();
        return img;
    }

    private void RunOnShot(object sender, Action<Shot> action)
    {
        if (sender is not FrameworkElement { DataContext: Shot shot }) return;

        try
        {
            action(shot);
        }
        catch (Exception ex)
        {
            AsiLiKo.Contracts.NotificationHub.ShowError("AsiLiKo", $"İşlem yapılamadı:\n{ex.Message}");
            LoadRecentShots();
        }
    }

    private static void OpenFile(Shot shot) =>
        Process.Start(new ProcessStartInfo { FileName = shot.FilePath, UseShellExecute = true });

    private void Shot_Click(object sender, RoutedEventArgs e) => RunOnShot(sender, OpenFile);

    private void ShotOpen_Click(object sender, RoutedEventArgs e) => RunOnShot(sender, OpenFile);

    private void ShotEdit_Click(object sender, RoutedEventArgs e) => RunOnShot(sender, shot =>
    {
        var editor = new ImageEditorWindow(LoadImage(shot.FilePath), shot.FilePath);
        editor.Show();
        editor.Activate();
    });

    private void ShotCopy_Click(object sender, RoutedEventArgs e) =>
        RunOnShot(sender, shot => System.Windows.Clipboard.SetImage(LoadImage(shot.FilePath)));

    private void ShotPin_Click(object sender, RoutedEventArgs e) =>
        RunOnShot(sender, shot => new PinnedImageWindow(LoadImage(shot.FilePath)).Show());

    private void ShotReveal_Click(object sender, RoutedEventArgs e) => RunOnShot(sender, shot =>
        Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"/select,\"{shot.FilePath}\"" }));

    private void ShotDelete_Click(object sender, RoutedEventArgs e) => RunOnShot(sender, shot =>
    {
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(shot.FilePath,
            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        LoadRecentShots();
    });
}
