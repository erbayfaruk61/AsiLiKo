using System.Windows;
using AsiLiKo.Module.BatteryMonitor.Models;
using AsiLiKo.Module.BatteryMonitor.Services;
using WpfBrush = System.Windows.Media.Brush;
using WpfColor = System.Windows.Media.Color;
using WpfSolidColorBrush = System.Windows.Media.SolidColorBrush;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace AsiLiKo.Module.BatteryMonitor.Views;

public sealed class BatteryDeviceCardItem
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string KindGlyph { get; set; } = string.Empty;
    public string MetaText { get; set; } = string.Empty;
    public string DisplayPercentText { get; set; } = string.Empty;
    public double ProgressValue { get; set; }
    public WpfBrush AccentBrush { get; set; } = System.Windows.Media.Brushes.Gray;
    public Visibility ChargingVisibility { get; set; } = Visibility.Collapsed;
    public string VisibilityGlyph { get; set; } = string.Empty;
    public WpfBrush VisibilityBrush { get; set; } = System.Windows.Media.Brushes.Gray;
    public string VisibilityTooltip { get; set; } = string.Empty;
    public string UntrackGlyph { get; set; } = "\uE894"; // Pin / Unpin veya Remove
    public WpfBrush UntrackBrush { get; set; } = System.Windows.Media.Brushes.Gray;
    public string UntrackTooltip { get; set; } = string.Empty;
    public double CardOpacity { get; set; } = 1.0;
    public string LastReadText { get; set; } = string.Empty;
    public string EstimateText { get; set; } = string.Empty;
    public WpfBrush EstimateBrush { get; set; } = System.Windows.Media.Brushes.Gray;
    public string FooterText { get; set; } = string.Empty;

    public BatteryDeviceCardItem(BatteryDeviceInfo device, int lowThreshold, int criticalThreshold, bool isHidden, bool isUntracked, string displayName)
    {
        Key = device.Key;
        Name = displayName;
        KindGlyph = device.KindGlyph;
        MetaText = $"{device.ConnectionVia} · {(device.IsConnected ? "Bağlı" : "Bağlı Değil")}{(isUntracked ? " · (Takip Dışı)" : "")}";
        if (device.SubBatteries.Count > 0) MetaText += $"\n{device.SubBatteriesText}";
        DisplayPercentText = device.DisplayPercentText;
        ProgressValue = device.Percent ?? 0;

        int pct = device.Percent ?? 0;
        if (device.BatteryUnsupported)
        {
            MetaText = $"{device.ConnectionVia} · Bağlı · Pil bilgisi göndermiyor";
            AccentBrush = new WpfSolidColorBrush(WpfColor.FromRgb(0x8A, 0x8A, 0x9E));
            CardOpacity = 0.75;
        }
        else if (!device.IsConnected || isUntracked)
        {
            AccentBrush = new WpfSolidColorBrush(WpfColor.FromRgb(0x8A, 0x8A, 0x9E)); // Pasif / Gri
            CardOpacity = isUntracked ? 0.45 : 0.65;
        }
        else if (pct <= criticalThreshold)
        {
            AccentBrush = new WpfSolidColorBrush(WpfColor.FromRgb(0xEF, 0x44, 0x44)); // Kırmızı (Kritik)
            CardOpacity = 1.0;
        }
        else if (pct <= lowThreshold)
        {
            AccentBrush = new WpfSolidColorBrush(WpfColor.FromRgb(0xF5, 0x9E, 0x0B)); // Turuncu / Sarı (Düşük)
            CardOpacity = 1.0;
        }
        else
        {
            AccentBrush = new WpfSolidColorBrush(WpfColor.FromRgb(0x34, 0xD3, 0x99)); // Yeşil / Zümrüt
            CardOpacity = 1.0;
        }

        ChargingVisibility = device.IsCharging ? Visibility.Visible : Visibility.Collapsed;

        // Göz ikonu ve rengi
        if (isHidden)
        {
            VisibilityGlyph = "\uED1A"; // Üstü çizili göz
            VisibilityBrush = new WpfSolidColorBrush(WpfColor.FromRgb(0xEF, 0x44, 0x44)); // Kırmızı belirgin
            VisibilityTooltip = "Görev çubuğu widgetında gizlendi (Göster)";
        }
        else
        {
            VisibilityGlyph = "\uE7B3"; // Açık göz
            VisibilityBrush = new WpfSolidColorBrush(WpfColor.FromRgb(0x38, 0xBD, 0xF8)); // Canlı mavi/cyan
            VisibilityTooltip = "Görev çubuğu widgetında görünür (Gizle)";
        }

        // Takip ikonu ve rengi
        if (isUntracked)
        {
            UntrackGlyph = "\uE895"; // Pin/Takip et
            UntrackBrush = new WpfSolidColorBrush(WpfColor.FromRgb(0x9E, 0x9E, 0xB0));
            UntrackTooltip = "Bu cihazı tekrar takibe al";
        }
        else
        {
            UntrackGlyph = "\uE74D"; // Çöp kutusu / Takibi Bırak
            UntrackBrush = new WpfSolidColorBrush(WpfColor.FromRgb(0xF8, 0x71, 0x71)); // Tatlı kırmızı
            UntrackTooltip = "Bu cihazın takibini bırak (En alta taşı)";
        }

        LastReadText = $"Son okuma: {device.LastUpdated:HH:mm:ss}";
        EstimateText = device.EstimatedRemainingText;
        FooterText = $"{LastReadText}  ·  {EstimateText}";

        if (device.IsCharging)
            EstimateBrush = new WpfSolidColorBrush(WpfColor.FromRgb(0x60, 0xA5, 0xFA));
        else if (pct == 100)
            EstimateBrush = new WpfSolidColorBrush(WpfColor.FromRgb(0x34, 0xD3, 0x99));
        else if (pct <= criticalThreshold)
            EstimateBrush = new WpfSolidColorBrush(WpfColor.FromRgb(0xEF, 0x44, 0x44));
        else if (pct <= lowThreshold)
            EstimateBrush = new WpfSolidColorBrush(WpfColor.FromRgb(0xF5, 0x9E, 0x0B));
        else
            EstimateBrush = new WpfSolidColorBrush(WpfColor.FromRgb(0xA5, 0xB4, 0xFC));
    }
}

public partial class BatterySettingsControl : WpfUserControl
{
    private readonly BatteryMonitorSettings _settings;
    private readonly BatteryMonitorService? _service;
    private readonly Action? _onSettingsChanged;
    private bool _isLoading = true;

    private string? _editingDeviceKey;

    public BatterySettingsControl(BatteryMonitorSettings settings, BatteryMonitorService? service, Action? onSettingsChanged = null)
    {
        _settings = settings;
        _service = service;
        _onSettingsChanged = onSettingsChanged;
        InitializeComponent();
        LoadSettings();
        RefreshDevices();

        if (_service is not null)
        {
            _service.DevicesUpdated += OnDevicesUpdated;
        }
    }

    private void OnDevicesUpdated(IReadOnlyList<BatteryDeviceInfo> devices)
    {
        Dispatcher.Invoke(() => UpdateDeviceCards(devices));
    }

    private void LoadSettings()
    {
        _isLoading = true;

        AsiLiKo.Contracts.TaskbarScreens.FillChecks(ScreensPanel, _settings.ShowTaskbarWidget, _settings.WidgetScreens, _settings.ShowOnAllMonitors, screens =>
        {
            if (_isLoading) return;
            _settings.WidgetScreens = screens; // hiçbiri seçili değilse widget kapalı
            _settings.ShowTaskbarWidget = screens.Count > 0;
            _settings.ShowOnAllMonitors = false;
            _onSettingsChanged?.Invoke();
        });

        PollIntervalSlider.Value = _settings.PollIntervalSeconds;
        PollIntervalLabel.Text = $"Yenileme Sıklığı: {_settings.PollIntervalSeconds} sn";

        LowThresholdSlider.Value = _settings.LowBatteryThreshold;
        LowThresholdLabel.Text = $"Düşük Pil Eşiği: %{_settings.LowBatteryThreshold} (Turuncu İkaz)";

        CriticalThresholdSlider.Value = _settings.CriticalBatteryThreshold;
        CriticalThresholdLabel.Text = $"Kritik Pil Eşiği: %{_settings.CriticalBatteryThreshold} (Kırmızı Alarm)";

        NotificationsCheck.IsChecked = _settings.EnableLowBatteryNotifications;
        BatteryFullNotifyCheck.IsChecked = _settings.NotifyBatteryFull;
        ShowDisconnectedCheck.IsChecked = _settings.ShowDisconnectedDevices;
        RememberChargeCheck.IsChecked = _settings.RememberLastCharge;

        var r = _settings.EnabledReaders;
        ReaderBluetoothCheck.IsChecked = r.Bluetooth;
        ReaderBleGattCheck.IsChecked = r.BleGatt;
        ReaderLogitechCheck.IsChecked = r.Logitech;
        ReaderCorsairCheck.IsChecked = r.Corsair;
        ReaderRazerCheck.IsChecked = r.Razer;
        ReaderSteelSeriesCheck.IsChecked = r.SteelSeries;
        ReaderHyperXCheck.IsChecked = r.HyperX;
        ReaderXboxCheck.IsChecked = r.Xbox;
        ReaderPlayStationCheck.IsChecked = r.PlayStation;
        ReaderGenericHidCheck.IsChecked = r.GenericHid;

        _isLoading = false;
    }

    private void DiagnosticsBtn_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        var window = new DeviceDiagnosticsWindow(() => _service?.CurrentDevices ?? []);
        window.Show();
    }

    public void RefreshDevices()
    {
        if (_service is not null)
        {
            UpdateDeviceCards(_service.CurrentDevices);
        }
    }

    private void UpdateDeviceCards(IReadOnlyList<BatteryDeviceInfo> devices)
    {
        var list = _settings.ShowDisconnectedDevices
            ? devices.ToList()
            : devices.Where(d => d.IsConnected).ToList();

        // Takibi bırakılmış cihazları en alta sırala, ardından bağlılık durumuna göre sırala
        var sortedList = list
            .OrderBy(d => _settings.UntrackedDeviceKeys.Contains(d.Key) ? 1 : 0)
            .ThenByDescending(d => d.IsConnected)
            .ThenBy(d => _settings.GetEffectiveName(d.Key, d.Name))
            .ToList();

        var items = sortedList.Select(d =>
        {
            int thresh = _settings.GetEffectiveLowThreshold(d.Key);
            int critThresh = _settings.CriticalBatteryThreshold;
            bool isHidden = _settings.HiddenDeviceKeys.Contains(d.Key);
            bool isUntracked = _settings.UntrackedDeviceKeys.Contains(d.Key);
            string name = _settings.GetEffectiveName(d.Key, d.Name);
            return new BatteryDeviceCardItem(d, thresh, critThresh, isHidden, isUntracked, name);
        }).ToList();

        DeviceCardsControl.ItemsSource = items;

        int activeCount = devices.Count(d => d.IsConnected && !_settings.UntrackedDeviceKeys.Contains(d.Key));
        DeviceCountText.Text = $"{activeCount} aktif kablosuz cihaz";
        NoDevicesText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void RefreshBtn_Click(object sender, RoutedEventArgs e)
    {
        RefreshBtn.IsEnabled = false;
        try
        {
            if (_service is not null)
            {
                await _service.RefreshNowAsync();
            }
        }
        finally
        {
            RefreshBtn.IsEnabled = true;
        }
    }



    private void EditDevice_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string key)
        {
            _editingDeviceKey = key;
            var device = _service?.CurrentDevices.FirstOrDefault(d => d.Key == key);
            string rawName = device?.Name ?? key;
            EditTargetDeviceHint.Text = $"Düzenlenen: {rawName}";
            string currentName = _settings.CustomDeviceNames.TryGetValue(key, out var custom) ? custom : (device?.Name ?? string.Empty);
            EditCustomNameBox.Text = currentName;

            bool hasCustomThresh = _settings.CustomLowThresholds.TryGetValue(key, out int customThresh);
            EditUseCustomThresholdCheck.IsChecked = hasCustomThresh;
            EditThresholdSlider.IsEnabled = hasCustomThresh;
            EditThresholdSlider.Value = hasCustomThresh ? customThresh : _settings.LowBatteryThreshold;
            EditThresholdLabel.Text = $"Özel Eşik: %{(int)EditThresholdSlider.Value}";

            DeviceEditBorder.Visibility = Visibility.Visible;
            DeviceEditBorder.BringIntoView();
        }
    }

    private void EditUseCustomThresholdCheck_Click(object sender, RoutedEventArgs e)
    {
        EditThresholdSlider.IsEnabled = EditUseCustomThresholdCheck.IsChecked == true;
    }

    private void EditThresholdSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (EditThresholdLabel is not null)
            EditThresholdLabel.Text = $"Özel Eşik: %{(int)e.NewValue}";
    }

    private void CancelEditDevice_Click(object sender, RoutedEventArgs e)
    {
        _editingDeviceKey = null;
        DeviceEditBorder.Visibility = Visibility.Collapsed;
    }

    private void SaveEditDevice_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_editingDeviceKey)) return;

        string customName = EditCustomNameBox.Text.Trim();
        if (!string.IsNullOrEmpty(customName))
            _settings.CustomDeviceNames[_editingDeviceKey] = customName;
        else
            _settings.CustomDeviceNames.Remove(_editingDeviceKey);

        if (EditUseCustomThresholdCheck.IsChecked == true)
            _settings.CustomLowThresholds[_editingDeviceKey] = (int)EditThresholdSlider.Value;
        else
            _settings.CustomLowThresholds.Remove(_editingDeviceKey);

        _editingDeviceKey = null;
        DeviceEditBorder.Visibility = Visibility.Collapsed;
        _onSettingsChanged?.Invoke();
        RefreshDevices();
    }

    private void ToggleDeviceVisibility_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string key)
        {
            if (_settings.HiddenDeviceKeys.Contains(key))
                _settings.HiddenDeviceKeys.Remove(key);
            else
                _settings.HiddenDeviceKeys.Add(key);

            _onSettingsChanged?.Invoke();
            UpdateDeviceCards(_service?.CurrentDevices ?? []);
        }
    }

    private void ToggleDeviceTracking_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string key)
        {
            if (_settings.UntrackedDeviceKeys.Contains(key))
                _settings.UntrackedDeviceKeys.Remove(key);
            else
                _settings.UntrackedDeviceKeys.Add(key);

            _onSettingsChanged?.Invoke();
            UpdateDeviceCards(_service?.CurrentDevices ?? []);
        }
    }

    private void PollIntervalSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoading) return;
        int val = (int)e.NewValue;
        _settings.PollIntervalSeconds = val;
        PollIntervalLabel.Text = $"Yenileme Sıklığı: {val} sn";
        _service?.RestartTimer();
        _onSettingsChanged?.Invoke();
    }

    private void LowThresholdSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoading) return;
        int val = (int)e.NewValue;
        _settings.LowBatteryThreshold = val;
        LowThresholdLabel.Text = $"Düşük Pil Eşiği: %{val} (Turuncu İkaz)";
        UpdateDeviceCards(_service?.CurrentDevices ?? []);
        _onSettingsChanged?.Invoke();
    }

    private void CriticalThresholdSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoading) return;
        int val = (int)e.NewValue;
        _settings.CriticalBatteryThreshold = val;
        CriticalThresholdLabel.Text = $"Kritik Pil Eşiği: %{val} (Kırmızı Alarm)";
        UpdateDeviceCards(_service?.CurrentDevices ?? []);
        _onSettingsChanged?.Invoke();
    }

    private void SettingCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        _settings.EnableLowBatteryNotifications = NotificationsCheck.IsChecked == true;
        _settings.NotifyBatteryFull = BatteryFullNotifyCheck.IsChecked == true;
        _settings.ShowDisconnectedDevices = ShowDisconnectedCheck.IsChecked == true;
        _settings.RememberLastCharge = RememberChargeCheck.IsChecked == true;
        _onSettingsChanged?.Invoke();
        UpdateDeviceCards(_service?.CurrentDevices ?? []);
    }

    private async void ReaderCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        var r = _settings.EnabledReaders;
        r.Bluetooth = ReaderBluetoothCheck.IsChecked == true;
        r.BleGatt = ReaderBleGattCheck.IsChecked == true;
        r.Logitech = ReaderLogitechCheck.IsChecked == true;
        r.Corsair = ReaderCorsairCheck.IsChecked == true;
        r.Razer = ReaderRazerCheck.IsChecked == true;
        r.SteelSeries = ReaderSteelSeriesCheck.IsChecked == true;
        r.HyperX = ReaderHyperXCheck.IsChecked == true;
        r.Xbox = ReaderXboxCheck.IsChecked == true;
        r.PlayStation = ReaderPlayStationCheck.IsChecked == true;
        r.GenericHid = ReaderGenericHidCheck.IsChecked == true;
        _onSettingsChanged?.Invoke();

        if (_service is not null)
        {
            await _service.RefreshNowAsync();
        }
    }
}
