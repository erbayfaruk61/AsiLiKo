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
    public string LongDescription =>
        "PrintScreen tuşuyla ekran görüntüsü alır, hızlıca düzenlemenizi sağlar ve görüntüdeki metni okuyup kopyalar.";
    public IReadOnlyList<string> Highlights =>
    [
        "PrintScreen: tam ekran · Ctrl + PrintScreen: bölge · Alt + PrintScreen: aktif pencere",
        "Shift + PrintScreen: seçtiğiniz bölgedeki metni okuyup panoya kopyalar (OCR)",
        "Kalem, şekil, mozaik ve kırpma araçlı düzenleyici; görüntüyü ekrana sabitleme",
        "Not: Açıkken PrintScreen tuşunu Windows Ekran Alıntısı Aracı yerine AsiLiKo kullanır"
    ];
    public string Version     => "1.0.0";
    public string IconGlyph   => "\uE722"; // Segoe MDL2: Camera
    public string AccentColor => "#FBBF24";

    private ScreenCaptureService? _service;
    private ScreenCaptureSettings _settings = new();
    private SettingsManager? _settingsManager;
    private HotkeyManager? _hotkeyManager;
    private INotificationService? _notifier;
    private bool _isRunning;

    public bool IsRunning => _isRunning;

    public Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        _settingsManager = (SettingsManager?)services.GetService(typeof(SettingsManager));
        _hotkeyManager = (HotkeyManager?)services.GetService(typeof(HotkeyManager));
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
        return new ScreenCaptureSettingsControl(
            _settings,
            () =>
            {
                _settingsManager?.SaveModuleSettings(Id, _settings);
                // Değişen kısayolların yeniden başlatmaya gerek kalmadan geçerli olması için
                if (_isRunning) _hotkeyManager?.RegisterFor(Id, GetHotkeys());
            },
            paused =>
            {
                if (_hotkeyManager != null)
                    _hotkeyManager.IsPaused = paused;
            });
    }

    public IEnumerable<HotkeyDescriptor> GetHotkeys()
    {
        var (regMod, regKey) = ParseHotkey(_settings.RegionHotkey, ModifierKeys.Control, Key.PrintScreen);
        var (fullMod, fullKey) = ParseHotkey(_settings.FullScreenHotkey, ModifierKeys.None, Key.PrintScreen);
        var (actMod, actKey) = ParseHotkey(_settings.ActiveWindowHotkey, ModifierKeys.Alt, Key.PrintScreen);
        var (ocrMod, ocrKey) = ParseHotkey(_settings.OcrHotkey, ModifierKeys.Shift, Key.PrintScreen);

        return
        [
            new HotkeyDescriptor(
                ScreenCaptureConstants.HotkeyRegion,
                "Bölge yakala",
                regMod,
                regKey,
                TriggerRegionCapture),

            new HotkeyDescriptor(
                ScreenCaptureConstants.HotkeyFullScreen,
                "Tüm ekranı yakala",
                fullMod,
                fullKey,
                TriggerFullScreenCapture),

            new HotkeyDescriptor(
                ScreenCaptureConstants.HotkeyActiveWindow,
                "Aktif pencereyi yakala",
                actMod,
                actKey,
                TriggerActiveWindowCapture),

            new HotkeyDescriptor(
                ScreenCaptureConstants.HotkeyOcr,
                "Bölge seçerek metin tanı (OCR)",
                ocrMod,
                ocrKey,
                TriggerOcrCapture)
        ];
    }

    private static (ModifierKeys Modifiers, Key Key) ParseHotkey(string? hotkeyStr, ModifierKeys fallbackMod, Key fallbackKey)
    {
        if (string.IsNullOrWhiteSpace(hotkeyStr))
            return (fallbackMod, fallbackKey);

        var mods = ModifierKeys.None;
        Key key = Key.None;

        foreach (var raw in hotkeyStr.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    mods |= ModifierKeys.Control;
                    break;
                case "ALT":
                    mods |= ModifierKeys.Alt;
                    break;
                case "SHIFT":
                    mods |= ModifierKeys.Shift;
                    break;
                case "WIN":
                case "WINDOWS":
                    mods |= ModifierKeys.Win;
                    break;
                case "PRTSCN":
                case "PRINT SCREEN":
                case "PRINTSCREEN":
                case "SNAPSHOT":
                    key = Key.PrintScreen;
                    break;
                default:
                    if (Enum.TryParse<Key>(raw, ignoreCase: true, out var parsedKey))
                        key = parsedKey;
                    break;
            }
        }

        return key != Key.None ? (mods, key) : (fallbackMod, fallbackKey);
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
