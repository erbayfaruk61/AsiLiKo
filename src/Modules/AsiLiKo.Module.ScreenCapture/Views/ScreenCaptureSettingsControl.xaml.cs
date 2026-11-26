using System.Windows;
using WpfUserControl = System.Windows.Controls.UserControl;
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
        SoundCheck.IsChecked = _settings.PlaySound;
    }

    private void ClipboardCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.CopyToClipboard = ClipboardCheck.IsChecked == true;
        _onSettingsChanged?.Invoke();
    }

    private void SoundCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.PlaySound = SoundCheck.IsChecked == true;
        _onSettingsChanged?.Invoke();
    }
}
