using System.Windows;
using AsiLiKo.Contracts;
using AsiLiKo.Core;
using AsiLiKo.Module.SystemMonitor.Models;
using AsiLiKo.Module.SystemMonitor.Services;
using AsiLiKo.Module.SystemMonitor.Views;

namespace AsiLiKo.Module.SystemMonitor;

public sealed class SystemMonitorModule : IAsilikoModule
{
    public const string ModuleId = "system-monitor";

    public string Id          => ModuleId;
    public string DisplayName => "Sistem İzleyici";
    public string Description => "Görev çubuğunda canlı CPU, RAM, Ağ ve Ping göstergesi";
    public string LongDescription =>
        "Bilgisayarınızın anlık durumunu görev çubuğunda küçük bir göstergeyle izler; aşırı yüklenme ve ısınmada sizi uyarır.";
    public IReadOnlyList<string> Highlights =>
    [
        "Canlı CPU, RAM, ağ hızı ve ping göstergesi",
        "İşlemci ve ekran kartı sıcaklığı",
        "Ayarlanabilir yüksek kullanım ve sıcaklık uyarıları",
        "Tam ekran oyun ve videolarda kendini gizler"
    ];
    public string Version     => "1.0.0";
    public string IconGlyph   => "\uEC4A"; // Segoe MDL2: Speed gauge
    public string AccentColor => "#38BDF8";

    private SystemMonitorService? _service;
    private SystemMonitorSettings _settings = new();
    private SettingsManager?      _settingsManager;
    private readonly Dictionary<string, SystemWidgetWindow> _widgets = new(StringComparer.OrdinalIgnoreCase); // ekran → widget
    private INotificationService? _notifier;
    private bool _isRunning;

    public bool IsRunning => _isRunning;

    public event Action? OpenModuleRequested;

    public Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        _settingsManager = (SettingsManager?)services.GetService(typeof(SettingsManager));
        _settings = _settingsManager?.LoadModuleSettings<SystemMonitorSettings>(ModuleId) ?? new SystemMonitorSettings();
        _service  = new SystemMonitorService(_settings);
        _notifier = (INotificationService?)services.GetService(typeof(INotificationService));

        _service.HighCpuDetected += (pct) =>
        {
            if (_settings.SuppressNotificationsInFullscreen && HardwareMonitorHelper.IsForegroundAppFullscreen())
                return;

            _notifier?.ShowWarning("Yüksek CPU Uyarısı", $"İşlemci kullanımı %{pct} seviyesine çıktı!");
        };

        _service.HighCpuTempDetected += (temp) =>
        {
            if (_settings.SuppressNotificationsInFullscreen && HardwareMonitorHelper.IsForegroundAppFullscreen())
                return;

            _notifier?.ShowWarning("Yüksek İşlemci Sıcaklığı", $"İşlemci sıcaklığı {temp}°C seviyesine ulaştı!");
        };

        _service.HighGpuTempDetected += (temp) =>
        {
            if (_settings.SuppressNotificationsInFullscreen && HardwareMonitorHelper.IsForegroundAppFullscreen())
                return;

            _notifier?.ShowWarning("Yüksek Ekran Kartı Sıcaklığı", $"Ekran kartı sıcaklığı {temp}°C seviyesine ulaştı!");
        };

        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        if (_isRunning) return Task.CompletedTask;
        _isRunning = true;
        // Kuruluysa yönetici yetkili CPU sıcaklık yardımcısını başlat (yetki istemez)
        _ = Task.Run(Services.CpuSensorHelper.EnsureRunning);
        if (_service is not null)
        {
            _service.MetricsUpdated -= OnMetricsUpdated; // çift abonelik olmasın
            _service.MetricsUpdated += OnMetricsUpdated;
        }
        _service?.Start();

        System.Windows.Application.Current?.Dispatcher.Invoke(async () =>
        {
            if (_service is null) return;
            await _service.PollAsync();
            SyncWidgets(_service.Current);
        });

        return Task.CompletedTask;
    }

    private void OnMetricsUpdated(SystemMetrics metrics)
        => System.Windows.Application.Current?.Dispatcher.Invoke(() => SyncWidgets(metrics));

    /// <summary>Seçili her ekranın görev çubuğunda bir widget tutar; seçilmeyenleri kapatır.</summary>
    private void SyncWidgets(SystemMetrics metrics)
    {
        var targets = _isRunning && _settings.ShowTaskbarWidget
            ? TaskbarScreens.All().Where(t => TaskbarScreens.IsSelected(t, true, _settings.WidgetScreens, _settings.ShowOnAllMonitors)).ToList()
            : [];

        foreach (var name in _widgets.Keys.Where(k => !targets.Any(t => t.DeviceName.Equals(k, StringComparison.OrdinalIgnoreCase))).ToList())
        {
            _widgets[name].Close();
            _widgets.Remove(name);
        }

        foreach (var t in targets)
        {
            if (!_widgets.TryGetValue(t.DeviceName, out var widget))
            {
                widget = new SystemWidgetWindow();
                widget.LeftClicked += () => OpenModuleRequested?.Invoke();
                _widgets[t.DeviceName] = widget;
            }
            widget.TaskbarHwnd = t.TaskbarHwnd;

            bool hideForFullscreen = FullscreenGuard.IsSessionLocked ||
                FullscreenGuard.IsRemoteExcluded() ||
                FullscreenGuard.IsFullscreenOnSameMonitor(t.TaskbarHwnd);
            if (hideForFullscreen)
            {
                widget.Hide();
                continue;
            }

            if (!widget.IsVisible) widget.Show();
            widget.UpdateMetrics(metrics, _settings);
            widget.EnsureTopmostZOrder();
        }
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        _isRunning = false;
        if (_service is not null)
            _service.MetricsUpdated -= OnMetricsUpdated;
        _service?.Stop();
        System.Windows.Application.Current?.Dispatcher.Invoke(() => { foreach (var w in _widgets.Values) w.Hide(); });
        return Task.CompletedTask;
    }

    public UIElement? GetPanelWidget() => null;

    public FrameworkElement? GetSettingsView()
    {
        return new SystemSettingsControl(_settings, _service, () =>
        {
            _settingsManager?.SaveModuleSettings(ModuleId, _settings);
            if (_service is not null)
                System.Windows.Application.Current?.Dispatcher.Invoke(() => SyncWidgets(_service.Current));
        });
    }

    public IEnumerable<HotkeyDescriptor> GetHotkeys() => [];

    public void Dispose()
    {
        _service?.Dispose();
        foreach (var w in _widgets.Values) w.Close();
    }
}
