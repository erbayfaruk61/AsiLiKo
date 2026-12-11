using System.IO;
using System.Windows;
using System.Windows.Input;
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

    public ScreenCaptureSettingsControl(ScreenCaptureSettings settings, Action? onSettingsChanged = null, Action<bool>? setHotkeyPaused = null)
    {
        _settings = settings;
        _onSettingsChanged = onSettingsChanged;
        _setHotkeyPaused = setHotkeyPaused;
        InitializeComponent();
        LoadValues();
    }

    private void LoadValues()
    {
        ClipboardCheck.IsChecked = _settings.CopyToClipboard;
        SaveToFileCheck.IsChecked = _settings.SaveToFile;
        SoundCheck.IsChecked = _settings.PlaySound;

        RegionHotkeyText.Text = _settings.RegionHotkey;
        FullScreenHotkeyText.Text = _settings.FullScreenHotkey;
        ActiveWindowHotkeyText.Text = _settings.ActiveWindowHotkey;
        OcrHotkeyText.Text = _settings.OcrHotkey;

        string defaultDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
        SavePathBox.Text = string.IsNullOrWhiteSpace(_settings.SaveDirectory) ? defaultDir : _settings.SaveDirectory;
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
        }
    }

    private void OpenFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        string defaultDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
        string targetDir = string.IsNullOrWhiteSpace(_settings.SaveDirectory) ? defaultDir : _settings.SaveDirectory;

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
}

