using System.IO;
using System.Windows;
using WpfUserControl = System.Windows.Controls.UserControl;
using WinForms = System.Windows.Forms;
using AsiLiKo.Module.ScreenCapture.Models;

namespace AsiLiKo.Module.ScreenCapture.Views;

public partial class ScreenCaptureSettingsControl : WpfUserControl
{
    private readonly ScreenCaptureSettings _settings;
    private readonly Action? _onSettingsChanged;

    public ScreenCaptureSettingsControl(ScreenCaptureSettings settings, Action? onSettingsChanged = null)
    {
        _settings = settings;
        _onSettingsChanged = onSettingsChanged;
        InitializeComponent();
        LoadValues();
    }

    private void LoadValues()
    {
        ClipboardCheck.IsChecked = _settings.CopyToClipboard;
        SaveToFileCheck.IsChecked = _settings.SaveToFile;
        SoundCheck.IsChecked = _settings.PlaySound;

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
}

