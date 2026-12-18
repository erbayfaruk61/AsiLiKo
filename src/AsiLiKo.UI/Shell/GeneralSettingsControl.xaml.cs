using System.Windows;
using WpfCheckBox = System.Windows.Controls.CheckBox;
using WpfUserControl = System.Windows.Controls.UserControl;
using AsiLiKo.Contracts;
using AsiLiKo.Core;

namespace AsiLiKo.UI.Shell;

public sealed class ModuleToggleVm
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string Description { get; init; }
    public required string IconGlyph { get; init; }
    public required System.Windows.Media.Brush IconBrush { get; init; }
    public required System.Windows.Media.Brush IconBgBrush { get; init; }
    public required bool IsEnabled { get; set; }
}

public partial class GeneralSettingsControl : WpfUserControl
{
    private readonly SettingsManager _settings;
    private readonly ModuleLoader _loader;
    private readonly Action? _onSettingsChanged;

    public GeneralSettingsControl(SettingsManager settings, ModuleLoader loader, Action? onSettingsChanged = null)
    {
        _settings = settings;
        _loader = loader;
        _onSettingsChanged = onSettingsChanged;
        InitializeComponent();
        LoadSettings();
    }

    private void LoadSettings()
    {
        StartWithWindowsCheck.IsChecked = _settings.Global.StartWithWindows;
        StartMinimizedCheck.IsChecked = _settings.Global.StartMinimized;
        AlwaysOnTopCheck.IsChecked = _settings.Global.AlwaysOnTop;
        NotificationSoundCheck.IsChecked = _settings.Global.NotificationSoundEnabled;
        ExcludeInRemoteDesktopCheck.IsChecked = _settings.Global.ExcludeInRemoteDesktop;

        var modules = _loader.Modules.Values.Select(m => new ModuleToggleVm
        {
            Id = m.Id,
            DisplayName = m.DisplayName,
            Description = m.Description,
            IconGlyph = m.IconGlyph,
            IconBrush = ModuleVisuals.IconBrush(m),
            IconBgBrush = ModuleVisuals.BackgroundBrush(m),
            IsEnabled = _settings.Global.EnabledModuleIds.Contains(m.Id)
        }).ToList();

        ModuleToggleList.ItemsSource = modules;

        _loadingTheme = true;
        (_settings.Global.Theme switch
        {
            ThemeManager.Light => ThemeLightRadio,
            ThemeManager.SystemTheme => ThemeSystemRadio,
            _ => ThemeDarkRadio
        }).IsChecked = true;
        _loadingTheme = false;
    }

    private bool _loadingTheme;

    private void ThemeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_loadingTheme || sender is not FrameworkElement { Tag: string theme }) return;
        _settings.Global.Theme = theme;
        _settings.Save();
        // Görünen tema gerçekten değişecekse yeniden başlatma öner
        bool changes = ThemeManager.Resolve(theme) != ThemeManager.Applied;
        ThemeRestartPanel.Visibility = changes ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RestartBtn_Click(object sender, RoutedEventArgs e) => App.RequestRestart();

    private void StartWithWindowsCheck_Click(object sender, RoutedEventArgs e)
    {
        bool enabled = StartWithWindowsCheck.IsChecked == true;
        try
        {
            // Yalnızca bayrağı kaydetmek yetmez; Windows açılış kaydı da güncellenmeli
            _settings.SetStartupEnabled(enabled);
        }
        catch (Exception ex)
        {
            StartWithWindowsCheck.IsChecked = !enabled;
            NotificationHub.ShowError("Başlangıç ayarı değiştirilemedi", ex.Message);
        }
    }

    private void StartMinimizedCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.Global.StartMinimized = StartMinimizedCheck.IsChecked == true;
        _settings.Save();
    }

    private void AlwaysOnTopCheck_Click(object sender, RoutedEventArgs e)
    {
        bool isTop = AlwaysOnTopCheck.IsChecked == true;
        _settings.Global.AlwaysOnTop = isTop;
        _settings.Save();

        if (System.Windows.Application.Current.MainWindow is MainShellWindow shell)
        {
            shell.SetAlwaysOnTop(isTop);
        }
    }

    private void NotificationSoundCheck_Click(object sender, RoutedEventArgs e)
    {
        bool enabled = NotificationSoundCheck.IsChecked == true;
        _settings.Global.NotificationSoundEnabled = enabled;
        _settings.Save();
        Services.TrayNotificationService.SoundEnabled = enabled;
    }

    private void ExcludeInRemoteDesktopCheck_Click(object sender, RoutedEventArgs e)
    {
        bool exclude = ExcludeInRemoteDesktopCheck.IsChecked == true;
        _settings.Global.ExcludeInRemoteDesktop = exclude;
        _settings.Save();
        FullscreenGuard.ExcludeInRemoteDesktop = exclude;
    }

    private async void ModuleToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfCheckBox cb && cb.DataContext is ModuleToggleVm vm)
        {
            if (cb.IsChecked == true)
            {
                if (!_settings.Global.EnabledModuleIds.Contains(vm.Id))
                    _settings.Global.EnabledModuleIds.Add(vm.Id);

                if (_loader.Modules.TryGetValue(vm.Id, out var mod))
                    await _loader.StartModuleAsync(mod);
            }
            else
            {
                _settings.Global.EnabledModuleIds.Remove(vm.Id);
                if (_loader.Modules.TryGetValue(vm.Id, out var mod))
                    await _loader.StopModuleAsync(mod);
            }
            _settings.Save();
            _onSettingsChanged?.Invoke();
        }
    }

    private void DesktopShortcutBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            AsiLiKo.UI.Services.ShortcutHelper.CreateDesktopShortcut();
            DesktopShortcutBtn.Content = "Masaüstü kısayolu oluşturuldu";
        }
        catch (Exception ex)
        {
            NotificationHub.ShowError("Kısayol oluşturulamadı", ex.Message);
        }
    }
}
