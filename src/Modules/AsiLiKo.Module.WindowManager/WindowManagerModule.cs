using System.Windows;
using AsiLiKo.Contracts;
using AsiLiKo.Module.WindowManager.Constants;
using AsiLiKo.Module.WindowManager.Models;
using AsiLiKo.Module.WindowManager.Services;
using AsiLiKo.Module.WindowManager.Views;

namespace AsiLiKo.Module.WindowManager;

/// <summary>
/// Gelişmiş Pencere Yönetimi Modülü (AltSnap tarzı).
/// IAsilikoModule kontratını implement eder.
/// </summary>
public sealed class WindowManagerModule : IAsilikoModule
{
    public string Id          => WindowManagerConstants.ModuleId;
    public string DisplayName => "Pencere Yöneticisi";
    public string Description => "Alt+Sürükle ile pencereleri taşıma, boyutlandırma, saydamlık ve en üste sabitleme";
    public string Version     => "1.0.0";
    public string IconGlyph   => "\uE737"; // Segoe MDL2 Assets: Windows / Layout

    private WindowHookService? _hookService;
    private WindowManagerSettings _settings = new();
    private INotificationService? _notifier;

    public bool IsRunning => _hookService is not null;

    public Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        _settings = new WindowManagerSettings();
        _notifier = (INotificationService?)services.GetService(typeof(INotificationService));
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        _hookService = new WindowHookService(_settings);
        _hookService.AlwaysOnTopToggled += OnAlwaysOnTopToggled;
        _hookService.Start();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        if (_hookService is not null)
        {
            _hookService.AlwaysOnTopToggled -= OnAlwaysOnTopToggled;
            _hookService.Dispose();
            _hookService = null;
        }
        return Task.CompletedTask;
    }

    private void OnAlwaysOnTopToggled(nint hwnd, bool isTopmost)
    {
        _notifier?.ShowInfo(
            "Pencere Sabitleme",
            isTopmost ? "Pencere en üste sabitlendi." : "Pencere sabitlemesi kaldırıldı.");
    }

    public UIElement? GetPanelWidget() => null;

    public FrameworkElement? GetSettingsView()
    {
        return new WindowManagerSettingsControl(_settings, () =>
        {
            // İleride kalıcı ayar kaydı tetiklenebilir
        });
    }

    public IEnumerable<HotkeyDescriptor> GetHotkeys() => [];

    public void Dispose()
    {
        StopAsync().GetAwaiter().GetResult();
    }
}
