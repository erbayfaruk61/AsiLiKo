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
    public string IconGlyph   => "\uE9D9"; // Segoe MDL2: Diagnostic / Speed

    private SystemMonitorService? _service;
    private SystemMonitorSettings _settings = new();
    private SettingsManager?      _settingsManager;
    private SystemWidgetWindow?   _widget;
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
            if (_settings.ShowTaskbarWidget)
            {
                EnsureWidgetCreated();
                _widget?.Show();
                if (_service is not null)
                {
                    await _service.PollAsync();
                    _widget?.UpdateMetrics(_service.Current, _settings);
                }
                _widget?.PositionNearStartButton();
                _widget?.EnsureTopmostZOrder();
            }
        });

        return Task.CompletedTask;
    }

    private void EnsureWidgetCreated()
    {
        if (_widget is not null) return;
        _widget = new SystemWidgetWindow();
        _widget.LeftClicked += () => OpenModuleRequested?.Invoke();
    }

    private void OnMetricsUpdated(SystemMetrics metrics)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            if (_settings.ShowTaskbarWidget)
            {
                EnsureWidgetCreated();
                nint hwnd = _widget is not null ? new System.Windows.Interop.WindowInteropHelper(_widget).Handle : nint.Zero;
                bool hideForFullscreen = FullscreenGuard.IsSessionLocked ||
                    FullscreenGuard.IsRemoteExcluded() ||
                    (hwnd != nint.Zero
                        ? FullscreenGuard.IsFullscreenOnSameMonitor(hwnd)
                        : FullscreenGuard.IsForegroundAppFullscreen());

                if (hideForFullscreen)
                {
                    _widget?.Hide();
                    return;
                }

                if (_widget?.IsVisible != true) _widget?.Show();
                _widget?.UpdateMetrics(metrics, _settings);
            }
            else
            {
                _widget?.Hide();
            }
        });
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        _isRunning = false;
        if (_service is not null)
            _service.MetricsUpdated -= OnMetricsUpdated;
        _service?.Stop();
        System.Windows.Application.Current?.Dispatcher.Invoke(() => _widget?.Hide());
        return Task.CompletedTask;
    }

    public UIElement? GetPanelWidget() => null;

    public FrameworkElement? GetSettingsView()
    {
        return new SystemSettingsControl(_settings, _service, () =>
        {
            _settingsManager?.SaveModuleSettings(ModuleId, _settings);
            System.Windows.Application.Current?.Dispatcher.Invoke(() =>
            {
                if (_settings.ShowTaskbarWidget)
                {
                    EnsureWidgetCreated();
                    if (_widget?.IsVisible != true) _widget?.Show();
                    if (_service is not null)
                    {
                        _widget?.UpdateMetrics(_service.Current, _settings);
                    }
                    _widget?.PositionNearStartButton();
                }
                else
                {
                    _widget?.Hide();
                }
            });
        });
    }

    public IEnumerable<HotkeyDescriptor> GetHotkeys() => [];

    public void Dispose()
    {
        _service?.Dispose();
        _widget?.Close();
    }
}
