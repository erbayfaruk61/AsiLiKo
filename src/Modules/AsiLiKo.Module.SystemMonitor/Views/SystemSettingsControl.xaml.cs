using System.Windows;
using AsiLiKo.Module.SystemMonitor.Models;
using AsiLiKo.Module.SystemMonitor.Services;
using WpfUserControl = System.Windows.Controls.UserControl;
using WpfCheckBox = System.Windows.Controls.CheckBox;

namespace AsiLiKo.Module.SystemMonitor.Views;

public sealed class SelectableAdapterItem
{
    public required string Name { get; init; }
    public bool IsSelected { get; set; }
}

public partial class SystemSettingsControl : WpfUserControl
{
    private readonly SystemMonitorSettings _settings;
    private readonly SystemMonitorService? _service;
    private readonly Action? _onSettingsChanged;
    private bool _isLoading;

    public SystemSettingsControl(SystemMonitorSettings settings, SystemMonitorService? service, Action? onSettingsChanged = null)
    {
        _settings = settings;
        _service = service;
        _onSettingsChanged = onSettingsChanged;
        InitializeComponent();

        _isLoading = true;
        LoadScreens();
        ShowCpuTempCheck.IsChecked = _settings.ShowCpuTemp;
        ShowGpuTempCheck.IsChecked = _settings.ShowGpuTemp;
        ShowPingCheck.IsChecked = _settings.ShowPing;
        ShowUploadSpeedCheck.IsChecked = _settings.ShowUploadSpeed;

        FullscreenSuppressCheck.IsChecked = _settings.SuppressNotificationsInFullscreen;
        HighCpuNotifyCheck.IsChecked = _settings.NotifyHighCpu;
        HighCpuTempNotifyCheck.IsChecked = _settings.NotifyHighCpuTemp;
        HighGpuTempNotifyCheck.IsChecked = _settings.NotifyHighGpuTemp;

        SelectComboByTag(HighCpuThresholdCombo, _settings.HighCpuThreshold);
        SelectComboByTag(HighCpuTempThresholdCombo, _settings.HighCpuTempThreshold);
        SelectComboByTag(HighGpuTempThresholdCombo, _settings.HighGpuTempThreshold);
        SelectComboByTag(TempCooldownCombo, _settings.TempNotifyCooldownSeconds);

        double fs = _settings.WidgetFontSize > 0 ? _settings.WidgetFontSize : 12.5;
        FontSizeSlider.Value = fs;
        FontSizeLabel.Text = $"Yazı Boyutu (Punto): {fs:F1} pt";
        FontSizeSlider.ValueChanged += FontSizeSlider_ValueChanged;

        OffsetSlider.Value = _settings.OffsetLeftPx;
        OffsetLabel.Text = $"Sol Kenar Boşluğu: {_settings.OffsetLeftPx} px";

        RefreshAdaptersList();
        _isLoading = false;
        _ = RefreshSensorStatusAsync();

        if (_service is not null)
        {
            _service.MetricsUpdated += OnMetricsUpdated;
            UpdateUi(_service.Current);
        }
    }

    private void RefreshAdaptersList()
    {
        if (_service is null) return;
        var selected = _settings.SelectedNetworkAdapters.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var currentNics = _service.Current.Adapters.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        AdaptersItemsControl.ItemsSource = currentNics.Select(name => new SelectableAdapterItem
        {
            Name = name,
            IsSelected = selected.Contains(name)
        }).ToList();
    }

    private void OnMetricsUpdated(SystemMetrics metrics)
    {
        Dispatcher.Invoke(() =>
        {
            UpdateUi(metrics);
            if (AdaptersItemsControl.ItemsSource is null || ((System.Collections.IEnumerable)AdaptersItemsControl.ItemsSource).Cast<object>().Count() == 0)
            {
                RefreshAdaptersList();
            }
        });
    }

    private void UpdateUi(SystemMetrics m)
    {
        CpuText.Text = $"%{m.CpuUsagePercent}";
        CpuBar.Value = m.CpuUsagePercent;

        RamText.Text = $"%{m.RamUsagePercent}";
        RamBar.Value = m.RamUsagePercent;

        SwapText.Text = $"%{m.SwapUsagePercent}";
        SwapBar.Value = m.SwapUsagePercent;

        CpuTempText.Text = m.CpuTemperatureC.HasValue ? $"{m.CpuTemperatureC.Value} °C" : "-- °C";
        GpuTempText.Text = m.GpuTemperatureC.HasValue ? $"{m.GpuTemperatureC.Value} °C" : "-- °C";
    }

    /// <summary>Görev çubuğu olan her ekran için bir onay kutusu; hiçbiri seçili değilse widget kapalı.</summary>
    private void LoadScreens() =>
        AsiLiKo.Contracts.TaskbarScreens.FillChecks(ScreensPanel, _settings.ShowTaskbarWidget, _settings.WidgetScreens, _settings.ShowOnAllMonitors, screens =>
        {
            if (_isLoading) return;
            _settings.WidgetScreens = screens;
            _settings.ShowTaskbarWidget = screens.Count > 0;
            _settings.ShowOnAllMonitors = false; // yeni seçim eski ayarın yerini aldı
            _onSettingsChanged?.Invoke();
        });

    private void SettingCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        _settings.ShowCpuTemp = ShowCpuTempCheck.IsChecked == true;
        _settings.ShowGpuTemp = ShowGpuTempCheck.IsChecked == true;
        _settings.ShowPing = ShowPingCheck.IsChecked == true;
        _settings.ShowUploadSpeed = ShowUploadSpeedCheck.IsChecked == true;

        _settings.SuppressNotificationsInFullscreen = FullscreenSuppressCheck.IsChecked == true;
        _settings.NotifyHighCpu = HighCpuNotifyCheck.IsChecked == true;
        _settings.NotifyHighCpuTemp = HighCpuTempNotifyCheck.IsChecked == true;
        _settings.NotifyHighGpuTemp = HighGpuTempNotifyCheck.IsChecked == true;
        _onSettingsChanged?.Invoke();
    }

    private static void SelectComboByTag(System.Windows.Controls.ComboBox combo, int value)
    {
        foreach (System.Windows.Controls.ComboBoxItem item in combo.Items)
        {
            if (int.TryParse(item.Tag?.ToString(), out int tagVal) && tagVal == value)
            {
                combo.SelectedItem = item;
                break;
            }
        }
    }

    private void ThresholdCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        if (HighCpuThresholdCombo?.SelectedItem is System.Windows.Controls.ComboBoxItem cpuItem &&
            int.TryParse(cpuItem.Tag?.ToString(), out int cpuVal))
            _settings.HighCpuThreshold = cpuVal;

        if (HighCpuTempThresholdCombo?.SelectedItem is System.Windows.Controls.ComboBoxItem cpuTempItem &&
            int.TryParse(cpuTempItem.Tag?.ToString(), out int cpuTempVal))
            _settings.HighCpuTempThreshold = cpuTempVal;

        if (HighGpuTempThresholdCombo?.SelectedItem is System.Windows.Controls.ComboBoxItem gpuTempItem &&
            int.TryParse(gpuTempItem.Tag?.ToString(), out int gpuTempVal))
            _settings.HighGpuTempThreshold = gpuTempVal;

        _onSettingsChanged?.Invoke();
    }

    private void TempCooldownCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        if (TempCooldownCombo?.SelectedItem is System.Windows.Controls.ComboBoxItem item &&
            int.TryParse(item.Tag?.ToString(), out int seconds))
        {
            _settings.TempNotifyCooldownSeconds = seconds;
            _onSettingsChanged?.Invoke();
        }
    }

    private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoading) return;
        double val = Math.Round(e.NewValue * 2) / 2.0;
        FontSizeLabel.Text = $"Yazı Boyutu (Punto): {val:F1} pt";
        _settings.WidgetFontSize = val;
        _onSettingsChanged?.Invoke();
    }

    private void OffsetSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoading) return;
        int val = (int)e.NewValue;
        OffsetLabel.Text = $"Sol Kenar Boşluğu: {val} px";
        _settings.OffsetLeftPx = val;
        _onSettingsChanged?.Invoke();
    }

    private void AdapterCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        if (sender is WpfCheckBox { Tag: string name } cb)
        {
            if (cb.IsChecked == true)
            {
                if (!_settings.SelectedNetworkAdapters.Contains(name, StringComparer.OrdinalIgnoreCase))
                    _settings.SelectedNetworkAdapters.Add(name);
            }
            else
            {
                _settings.SelectedNetworkAdapters.RemoveAll(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
            }
            _onSettingsChanged?.Invoke();
        }
    }

    // ── Gerçek CPU sıcaklığı kurulumu ─────────────────────────────────────

    private bool _sensorInstalled;

    private async Task RefreshSensorStatusAsync()
    {
        var (available, pawnIo, task) = await Task.Run(() =>
            (HardwareMonitorHelper.IsCpuTemperatureAvailable(), CpuSensorHelper.IsPawnIoInstalled(), CpuSensorHelper.IsTaskInstalled()));
        _sensorInstalled = task;

        if (available)
        {
            SensorStatusTitle.Text = "CPU sıcaklığı okunuyor";
            SensorStatusText.Text = "Sensör yardımcısı çalışıyor. Kaldırırsanız CPU sıcaklığı gösterilmez.";
            SensorSetupButton.Content = "Kaldır";
            SensorSetupButton.Style = (Style)FindResource("BtnGhost");
            SensorSetupButton.Visibility = task ? Visibility.Visible : Visibility.Collapsed;
        }
        else if (task)
        {
            SensorStatusTitle.Text = "Sensör yardımcısı kurulu ama veri gelmiyor";
            SensorStatusText.Text = pawnIo
                ? "Yardımcı başlatılıyor olabilir. Birkaç saniye sonra tekrar bakın; düzelmezse yeniden kurun."
                : "PawnIO sürücüsü bulunamadı. Yeniden kurmak sürücüyü de kurar.";
            SensorSetupButton.Content = "Yeniden kur";
            SensorSetupButton.Style = (Style)FindResource("BtnAccent");
            SensorSetupButton.Visibility = Visibility.Visible;
        }
        else
        {
            SensorStatusTitle.Text = "CPU sıcaklığı için kurulum gerekiyor";
            SensorStatusText.Text = "Windows, CPU sıcaklığını yalnızca yönetici yetkili bir sürücüyle okutur. Tek seferlik kurulum "
                + (pawnIo ? "" : "imzalı PawnIO sürücüsünü kurar ve ")
                + "oturum açılınca çalışan küçük bir sensör yardımcısı ekler. Yönetici onayı istenir.";
            SensorSetupButton.Content = "Etkinleştir";
            SensorSetupButton.Style = (Style)FindResource("BtnAccent");
            SensorSetupButton.Visibility = Visibility.Visible;
        }
    }

    private async void SensorSetupButton_Click(object sender, RoutedEventArgs e)
    {
        SensorSetupButton.IsEnabled = false;
        SensorStatusText.Text = _sensorInstalled && SensorSetupButton.Content as string == "Kaldır"
            ? "Kaldırılıyor…"
            : "Kuruluyor… Yönetici onayı ve gerekirse PawnIO kurulum penceresi açılacak.";
        bool remove = SensorSetupButton.Content as string == "Kaldır";
        await CpuSensorHelper.RequestSetupAsync(remove);
        await Task.Delay(remove ? 500 : 4000); // yardımcının ilk veriyi yazması için
        SensorSetupButton.IsEnabled = true;
        await RefreshSensorStatusAsync();
    }
}
