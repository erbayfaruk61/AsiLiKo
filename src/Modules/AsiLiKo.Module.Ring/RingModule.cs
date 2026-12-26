using System.Diagnostics;
using System.Windows;
using AsiLiKo.Contracts;
using AsiLiKo.Core;
using AsiLiKo.Module.Ring.Models;
using AsiLiKo.Module.Ring.Services;
using AsiLiKo.Module.Ring.Views;

namespace AsiLiKo.Module.Ring;

public sealed class RingModule : IAsilikoModule
{
    public string Id          => "ring";
    public string DisplayName => "Ring";
    public string Description => "Görsel ve belgeleri sürüklerken tetiklenen radyal halka ile hızlı dönüştürme";
    public string LongDescription =>
        "Bir dosyayı sürüklerken Shift tuşuna bastığınızda imlecin etrafında açılan halka menüyle dosyayı başka bir biçime çevirir. İnternet gerekmez.";
    public IReadOnlyList<string> Highlights =>
    [
        "PDF araçları: sayfa düzenleyici (sırala, döndür, sil), JPG/PNG'ye çevirme, ayırma, birleştirme, sayfa aralığı alma, metin çıkarma",
        "Görseller: PNG, JPG, WEBP, ICO, TIFF ve PDF'e dönüştürme; döndürme, gri tonlama, küçültme",
        "Tab veya fare tekerleği ile halkanın arka yüzündeki ek araçlar",
        "Video ve ses dönüştürme (FFmpeg ile, ayarlardan tek tıkla kurulur)",
        "Markdown, HTML ve TXT dönüşümleri; arşiv açma ve ZIP paketleme"
    ];
    public string Version     => "0.2.0";
    public string IconGlyph   => "\uE895"; // Segoe MDL2: Sync (dönüştürme)
    public string AccentColor => "#F472B6";

    private bool _isRunning;
    public bool IsRunning => _isRunning;

    private RingSettings _settings = new();
    private SettingsManager? _settingsManager;
    private INotificationService? _notifier;
    private RingTriggerService? _triggerService;
    private Process? _helperProcess;

    public Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        _settingsManager = (SettingsManager?)services.GetService(typeof(SettingsManager));
        _settings = _settingsManager?.LoadModuleSettings<RingSettings>(Id) ?? new RingSettings();
        _notifier = (INotificationService?)services.GetService(typeof(INotificationService));

        _triggerService = new RingTriggerService(_settings, _notifier);
        // Sağ tık menüsü AsiLiKo kapalıyken de çalışır; yalnızca Ring açıkken (StartAsync) kaydedilir
        ExplorerContextMenu.Unregister();
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        if (_isRunning) return Task.CompletedTask;

        if (Environment.ProcessPath is { } exe) ExplorerContextMenu.Register(exe);

        // Yönetici modunda çalışıyorsak Windows UIPI engeli (kırmızı blok) olmaması için
        // Explorer token'ı ile normal yetkili (Medium Integrity) --ring-helper sürecini başlat.
        if (UnelevatedProcessLauncher.IsElevated())
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath))
            {
                _helperProcess = UnelevatedProcessLauncher.LaunchUnelevated(
                    exePath,
                    $"--ring-helper --parent-pid {Environment.ProcessId}");
            }

            if (_helperProcess is null)
            {
                _triggerService?.Start();
            }
        }
        else
        {
            _triggerService?.Start();
        }

        _isRunning = true;

        if (!new FfmpegService().IsAvailable())
        {
            _notifier?.ShowInfo(
                "FFmpeg Bulunamadı",
                "Video ve ses dönüştürme (MP4, MP3, GIF vb.) için FFmpeg gereklidir. Genel Ayarlar > Harici Araçlar bölümünden tek tıkla indirebilirsiniz.");
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        if (!_isRunning) return Task.CompletedTask;

        StopHelperProcess();
        _triggerService?.Stop();
        _isRunning = false;
        return Task.CompletedTask;
    }

    private void StopHelperProcess()
    {
        if (_helperProcess is null) return;
        try
        {
            if (!_helperProcess.HasExited)
                _helperProcess.Kill();
        }
        catch { }
        finally
        {
            _helperProcess.Dispose();
            _helperProcess = null;
        }
    }

    public UIElement? GetTrayMenuExtension() => null;
    public UIElement? GetPanelWidget() => null;

    public FrameworkElement? GetSettingsView()
    {
        return new RingSettingsControl(_settings, () =>
        {
            _settingsManager?.SaveModuleSettings(Id, _settings);
        }, () => OpenToolsRequested?.Invoke());
    }

    /// <summary>Ring ayarlarından "Harici araçları aç" istendiğinde kabuk Genel Ayarlar'ı açar.</summary>
    public event Action? OpenToolsRequested;

    public IEnumerable<HotkeyDescriptor> GetHotkeys() => [];

    public IEnumerable<ShortcutInfo> GetShortcutHelp() =>
    [
        new ShortcutInfo($"Dosya sürüklerken {_settings.TriggerKey}", "Dönüştürme halkasını aç"),
        new ShortcutInfo("Halka açıkken Tab / fare tekerleği", "Arka yüzdeki araçlara geç"),
        new ShortcutInfo("Halkanın ortasına bırak", "İptal et")
    ];

    public void Dispose()
    {
        StopHelperProcess();
        _triggerService?.Dispose();
        _triggerService = null;
    }
}
