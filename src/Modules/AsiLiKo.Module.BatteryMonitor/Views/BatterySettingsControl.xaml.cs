using System.Windows;
using AsiLiKo.Module.BatteryMonitor.Models;
using AsiLiKo.Module.BatteryMonitor.Services;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace AsiLiKo.Module.BatteryMonitor.Views;

public sealed class BatteryDeviceCardItem
{
    public string Name { get; }
    public string KindGlyph { get; }
    public string StatusSummary { get; }
    public string DisplayPercentText { get; }
    public Visibility ChargingVisibility { get; }

    public BatteryDeviceCardItem(BatteryDeviceInfo device)
    {
        Name = device.Name;
        KindGlyph = device.KindGlyph;
        StatusSummary = device.StatusSummary;
        DisplayPercentText = device.DisplayPercentText;
        ChargingVisibility = device.IsCharging ? Visibility.Visible : Visibility.Collapsed;
    }
}

public partial class BatterySettingsControl : WpfUserControl
{
    private readonly BatteryMonitorSettings _settings;
    private readonly BatteryMonitorService? _service;
    private bool _isLoading = true;

    public BatterySettingsControl(BatteryMonitorSettings settings, BatteryMonitorService? service)
    {
        _settings = settings;
        _service = service;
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

        PollIntervalSlider.Value = _settings.PollIntervalSeconds;
        PollIntervalLabel.Text = $"Yenileme Sıklığı: {_settings.PollIntervalSeconds} sn";

        LowThresholdSlider.Value = _settings.LowBatteryThreshold;
        LowThresholdLabel.Text = $"Düşük Pil Eşiği: %{_settings.LowBatteryThreshold}";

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

        _isLoading = false;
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
            : devices.Where(d => d.IsConnected || d.Percent.HasValue).ToList();

        var items = list.Select(d => new BatteryDeviceCardItem(d)).ToList();
        DeviceCardsControl.ItemsSource = items;

        DeviceCountText.Text = $"{items.Count} bağlı cihaz";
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

    private void ToggleViewBtn_Click(object sender, RoutedEventArgs e)
    {
        // Toggle view/options button action
        RefreshDevices();
    }

    private void PollIntervalSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoading) return;
        int val = (int)e.NewValue;
        _settings.PollIntervalSeconds = val;
        PollIntervalLabel.Text = $"Yenileme Sıklığı: {val} sn";
        _service?.RestartTimer();
    }

    private void LowThresholdSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoading) return;
        int val = (int)e.NewValue;
        _settings.LowBatteryThreshold = val;
        LowThresholdLabel.Text = $"Düşük Pil Eşiği: %{val}";
    }

    private void SettingCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        _settings.EnableLowBatteryNotifications = NotificationsCheck.IsChecked == true;
        _settings.NotifyBatteryFull = BatteryFullNotifyCheck.IsChecked == true;
        _settings.ShowDisconnectedDevices = ShowDisconnectedCheck.IsChecked == true;
        _settings.RememberLastCharge = RememberChargeCheck.IsChecked == true;
        RefreshDevices();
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

        if (_service is not null)
        {
            await _service.RefreshNowAsync();
        }
    }
}
