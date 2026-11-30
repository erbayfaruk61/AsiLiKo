using System.IO;
using System.Drawing.Imaging;
using System.Windows;
using System.Windows.Media.Imaging;
using AsiLiKo.Contracts;
using AsiLiKo.Core;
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
    private SettingsManager? _settingsManager;
    private INotificationService? _notifier;
    private bool _isRunning;

    public bool IsRunning => _isRunning;

    public Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        _settingsManager = (SettingsManager?)services.GetService(typeof(SettingsManager));
        _settings = _settingsManager?.LoadModuleSettings<ScreenCaptureSettings>(Id) ?? new ScreenCaptureSettings();
        _service  = new ScreenCaptureService(_settings);
        _notifier = (INotificationService?)services.GetService(typeof(INotificationService));

        _service.Captured += (bmp, savedFilePath) =>
        {
            System.Windows.Application.Current?.Dispatcher.Invoke(() =>
            {
                try
                {
                    using var ms = new MemoryStream();
                    bmp.Save(ms, ImageFormat.Png);
                    ms.Seek(0, SeekOrigin.Begin);

                    var decoder = new PngBitmapDecoder(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    var frame = decoder.Frames[0];

                    var toast = new CapturePreviewToastWindow(frame, savedFilePath, _settings.SaveDirectory);
                    toast.Show();
                }
                catch { }
            });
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
        return new ScreenCaptureSettingsControl(_settings, () =>
        {
            _settingsManager?.SaveModuleSettings(Id, _settings);
        });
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
                TriggerActiveWindowCapture),

            new HotkeyDescriptor(
                ScreenCaptureConstants.HotkeyOcr,
                "Bölge seçerek metin tanı (OCR)",
                ModifierKeys.Shift,
                Key.PrintScreen,
                TriggerOcrCapture)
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

    public void TriggerOcrCapture()
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(async () =>
        {
            var snipWin = new RegionSnippingWindow();
            if (snipWin.ShowDialog() == true && snipWin.SelectedRegion.HasValue && _service != null)
            {
                var bmp = _service.CaptureRegionOnly(snipWin.SelectedRegion.Value);
                if (bmp != null)
                {
                    string text = await OcrService.ExtractTextAsync(bmp);
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        System.Windows.MessageBox.Show("Seçilen bölgede okunabilir bir metin tespit edilemedi.", "AsiLiKo OCR", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    else
                    {
                        var ocrWin = new OcrResultWindow(text);
                        ocrWin.Show();
                        ocrWin.Activate();
                    }
                }
            }
        });
    }

    public void Dispose()
    {
        _isRunning = false;
    }
}
