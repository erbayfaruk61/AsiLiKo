using System.Windows;
using AsiLiKo.Contracts;
using AsiLiKo.Core;
using AsiLiKo.Module.BatteryMonitor.Models;
using AsiLiKo.Module.BatteryMonitor.Services;
using AsiLiKo.Module.BatteryMonitor.Views;

namespace AsiLiKo.Module.BatteryMonitor;

/// <summary>
/// Kablosuz cihaz pil izleme modülü.
/// IAsilikoModule kontratını implement eder.
/// </summary>
public sealed class BatteryMonitorModule : IAsilikoModule
{
    public const string ModuleId = "battery-monitor";

    public string Id          => ModuleId;
    public string DisplayName => "Kablosuz Pil İzleyici";
    public string Description => "BT/2.4GHz fare, klavye, kulaklık ve gamepad pil takibi";
    public string LongDescription =>
        "Kablosuz fare, klavye, kulaklık ve oyun kumandalarınızın pil seviyesini görev çubuğunda gösterir; pil azaldığında sizi önceden uyarır.";
    public IReadOnlyList<string> Highlights =>
    [
        "Bluetooth, BLE ve 2.4 GHz alıcılı cihazlar (Logitech, Razer, Corsair, SteelSeries, HyperX, Xbox, PlayStation)",
        "Görev çubuğunda cihaz başına pil göstergesi",
        "Düşük pil ve şarj tamamlandı bildirimleri"
    ];
    public string Version     => "1.0.0";
    public string IconGlyph   => "\uEBA7"; // Segoe MDL2: Battery
    public string AccentColor => "#34D399";

    private BatteryMonitorService? _service;
    private BatteryMonitorSettings _settings = new();
    private BatteryFlyoutWindow?   _flyout;
    private BatteryWidgetControl?  _widget;
    private TaskbarWidgetManager?  _taskbarWidget;
    private INotificationService?  _notifier;

    private SettingsManager?       _settingsManager;

    public bool IsRunning => _service?.IsRunning ?? false;

    public event Action? OpenModuleRequested;

    public Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        _settingsManager = (SettingsManager?)services.GetService(typeof(SettingsManager));
        _settings = _settingsManager?.LoadModuleSettings<BatteryMonitorSettings>(ModuleId) ?? new BatteryMonitorSettings();
        _notifier = (INotificationService?)services.GetService(typeof(INotificationService));
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        // Duraklat/devam et sonrası servis ve widget yeniden oluşturulmaz, tekrar kullanılır.
        // (Aksi halde eski görev çubuğu pencereleri ve açık flyout eski servise bağlı kalıyordu.)
        if (_service is null)
        {
            _service = new BatteryMonitorService(_settings);
            _service.DevicesUpdated       += OnDevicesUpdated;
            _service.LowBatteryDetected   += OnLowBattery;
            _service.BatteryFullDetected  += OnBatteryFull;
            _service.CriticalBatteryDetected += OnCriticalBattery;
        }

        if (_taskbarWidget is null)
        {
            _taskbarWidget = new TaskbarWidgetManager();
            _taskbarWidget.LeftClicked += () =>
            {
                // Sağ alttaki popup yerine doğrudan ana AsiLiKo panelinde pil izleyici sekmesini aç
                OpenModuleRequested?.Invoke();
            };
        }

        _service.Start();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        _service?.Stop();
        _taskbarWidget?.HideAll();
        return Task.CompletedTask;
    }

    private void OnDevicesUpdated(IReadOnlyList<BatteryDeviceInfo> devices)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            _widget?.UpdateDevices(devices);
            _taskbarWidget?.Sync(devices, _settings);
            if (_flyout?.IsVisible == true)
                _flyout?.UpdateDevices(devices);
        });
    }

    private void OnLowBattery(BatteryDeviceInfo device)
    {
        _notifier?.ShowWarning(
            "Düşük Pil Uyarısı",
            $"{device.Name} cihazının pili %{device.Percent ?? 0} seviyesine indi!");
    }

    private void OnCriticalBattery(BatteryDeviceInfo device)
    {
        _notifier?.ShowWarning(
            "Kritik Pil Uyarısı",
            $"{device.Name} cihazının pili %{device.Percent ?? 0}! Hemen şarja takın.");
    }

    private void OnBatteryFull(BatteryDeviceInfo device)
    {
        _notifier?.ShowInfo(
            "Şarj Tamamlandı",
            $"{device.Name} cihazının pili %100 seviyesine ulaştı.");
    }

    public UIElement? GetPanelWidget()
    {
        if (_widget is null)
        {
            _widget = new BatteryWidgetControl();
            _widget.OpenFlyoutRequested += () =>
            {
                _flyout ??= new BatteryFlyoutWindow(_settings, _service!);
                _flyout.ToggleOpen();
            };
        }

        if (_service is not null)
            _widget.UpdateDevices(_service.CurrentDevices);

        return _widget;
    }

    public FrameworkElement? GetSettingsView()
    {
        return new BatterySettingsControl(_settings, _service, () =>
        {
            _settingsManager?.SaveModuleSettings(ModuleId, _settings);
            _taskbarWidget?.Sync(_service?.CurrentDevices ?? [], _settings);
        });
    }

    public IEnumerable<HotkeyDescriptor> GetHotkeys() => [];

    public void Dispose()
    {
        _service?.Dispose();
        _taskbarWidget?.Dispose();
        _flyout?.Close();
    }
}
