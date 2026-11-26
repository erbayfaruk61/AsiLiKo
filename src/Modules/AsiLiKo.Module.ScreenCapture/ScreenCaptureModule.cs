using System.Windows;
using AsiLiKo.Contracts;
using AsiLiKo.Module.ScreenCapture.Constants;
using AsiLiKo.Module.ScreenCapture.Models;
using AsiLiKo.Module.ScreenCapture.Services;
using AsiLiKo.Module.ScreenCapture.Views;

namespace AsiLiKo.Module.ScreenCapture;

public sealed class ScreenCaptureModule : IAsilikoModule
{
    public string Id          => ScreenCaptureConstants.ModuleId;
    public string DisplayName => "Ekran Yakalama";
    public string Description => "Bölgesel, tam ekran ve aktif pencere ekran görüntüsü yakalama";
    public string Version     => "1.0.0";
    public string IconGlyph   => "\uE7C5"; // Segoe MDL2: Screen / Snipping Tool

    private ScreenCaptureService? _service;
    private ScreenCaptureSettings _settings = new();
    private INotificationService? _notifier;
    private bool _isRunning;

    public bool IsRunning => _isRunning;

    public Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        _settings = new ScreenCaptureSettings();
        _service  = new ScreenCaptureService(_settings);
        _notifier = (INotificationService?)services.GetService(typeof(INotificationService));

        _service.Captured += bmp =>
        {
            _notifier?.ShowInfo(
                ScreenCaptureConstants.NotificationTitle,
                ScreenCaptureConstants.CopiedToClipboardMsg);
        };

        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        _isRunning = true;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        _isRunning = false;
        return Task.CompletedTask;
    }

    public UIElement? GetPanelWidget() => null;

    public FrameworkElement? GetSettingsView()
    {
        return new ScreenCaptureSettingsControl(_settings);
    }

    public IEnumerable<HotkeyDescriptor> GetHotkeys()
    {
        return
        [
            new HotkeyDescriptor(
                ScreenCaptureConstants.HotkeyRegion,
                "Bölge yakala",
                ModifierKeys.Control,
                Key.PrintScreen,
                TriggerRegionCapture),

            new HotkeyDescriptor(
                ScreenCaptureConstants.HotkeyFullScreen,
                "Tüm ekranı yakala",
                ModifierKeys.None,
                Key.PrintScreen,
                TriggerFullScreenCapture),

            new HotkeyDescriptor(
                ScreenCaptureConstants.HotkeyActiveWindow,
                "Aktif pencereyi yakala",
                ModifierKeys.Alt,
                Key.PrintScreen,
                TriggerActiveWindowCapture)
        ];
    }

    public void TriggerFullScreenCapture()
    {
        _service?.CaptureFullScreen();
    }

    public void TriggerActiveWindowCapture()
    {
        _service?.CaptureActiveWindow();
    }

    public void TriggerRegionCapture()
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            var snipWin = new RegionSnippingWindow();
            if (snipWin.ShowDialog() == true && snipWin.SelectedRegion.HasValue)
            {
                _service?.CaptureRegion(snipWin.SelectedRegion.Value);
            }
        });
    }

    public void Dispose()
    {
        _isRunning = false;
    }
}
