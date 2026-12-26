using System.ComponentModel;
using System.IO;
using AsiLiKo.Contracts;
using AsiLiKo.Module.Ring.Services;
using AsiLiKo.Module.ScreenCapture.Services;

namespace AsiLiKo.UI.Services;

/// <summary>
/// İsteğe bağlı indirilen bir bileşen. Kurulum sihirbazı ve genel ayarlar aynı listeyi gösterir;
/// süren indirme pencere kapansa da devam eder.
/// </summary>
public sealed class ExternalTool : INotifyPropertyChanged
{
    public required string Name { get; init; }
    public required string Purpose { get; init; }
    /// <summary>Bileşene ihtiyaç duyan modül.</summary>
    public required string ModuleId { get; init; }

    private Func<bool> Installed { get; init; } = () => false;
    /// <summary>Boşsa indirilecek bir şey yoktur (Windows'un kendi bileşeni).</summary>
    private Func<IProgress<string>, Task>? Download { get; init; }
    /// <summary>AsiLiKo'nun indirdiği dosya ya da klasör. Kaldırma yalnızca buraya dokunur.</summary>
    private string? OwnPath { get; init; }
    private string ReadyText { get; init; } = "Kurulu ve Hazır";
    private string MissingText { get; init; } = "Kurulu Değil";

    private string? _progress;
    private string? _error;
    private bool _isSelected;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsDownloadable => Download is not null;
    public bool IsInstalled => _progress is null && Installed();
    private bool HasOwnCopy => OwnPath is not null && (File.Exists(OwnPath) || Directory.Exists(OwnPath));
    public bool CanDownload => Download is not null && _progress is null && !Installed();
    public bool CanRemove => _progress is null && HasOwnCopy;

    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; Refresh(); }
    }

    public string Status
    {
        get
        {
            if (_progress is not null) return _progress;
            if (_error is not null) return _error;
            if (!Installed()) return MissingText;
            if (HasOwnCopy) return $"{ReadyText} · {SizeOnDisk() / 1024 / 1024} MB";
            return Download is null ? ReadyText : "Bilgisayarınızdaki kurulum kullanılıyor";
        }
    }

    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

    public async Task StartDownloadAsync()
    {
        if (!CanDownload) return;
        _error = null;
        _progress = "İndiriliyor...";
        Refresh();
        try
        {
            await Download!(new Progress<string>(text =>
            {
                if (_progress is null) return;
                _progress = text;
                Refresh();
            }));
            NotificationHub.ShowDone("AsiLiKo", $"{Name} indirildi.");
        }
        catch (Exception ex)
        {
            App.Log($"{Name} indirilemedi: {ex}");
            _error = $"İndirme hatası: {ex.Message}";
            NotificationHub.ShowError("AsiLiKo", $"{Name} indirilemedi: {ex.Message}");
        }
        finally
        {
            _progress = null;
            Refresh();
        }
    }

    public void Remove()
    {
        if (!CanRemove) return;
        _error = null;
        try
        {
            if (Directory.Exists(OwnPath)) Directory.Delete(OwnPath!, recursive: true);
            else File.Delete(OwnPath!);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _error = $"Kaldırılamadı: {ex.Message}";
        }
        Refresh();
    }

    private long SizeOnDisk() => File.Exists(OwnPath)
        ? new FileInfo(OwnPath!).Length
        : new DirectoryInfo(OwnPath!).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);

    private static IProgress<double> Percent(IProgress<string> text)
        => new Progress<double>(p => text.Report($"İndiriliyor... %{p:0}"));

    public static IReadOnlyList<ExternalTool> All { get; } =
    [
        new()
        {
            Name = "FFmpeg",
            Purpose = "Ring: video ve ses dönüştürme, video düzenleyici. İndirme yaklaşık 120 MB.",
            ModuleId = "ring",
            Installed = () => new FfmpegService().IsAvailable(),
            Download = text => new FfmpegService().DownloadFfmpegAsync(Percent(text)),
            OwnPath = FfmpegService.GetDefaultInstallPath()
        },
        new()
        {
            Name = "Resim büyütme (Upscayl)",
            Purpose = "Ring: resimleri 2× ve 4× büyütme. İndirme yaklaşık 36 MB; Vulkan destekli ekran kartı gerekir.",
            ModuleId = "ring",
            Installed = () => UpscaleService.IsInstalled,
            Download = text => UpscaleService.DownloadAsync(Percent(text)),
            OwnPath = UpscaleService.Folder
        },
        new()
        {
            Name = "Çevrimdışı çeviri",
            Purpose = "Ekran yakalama: OCR metnini İngilizceye ya da Türkçeye çevirme. İndirme yaklaşık 90 MB.",
            ModuleId = "screen-capture",
            Installed = () => TranslateService.IsInstalled,
            Download = text => TranslateService.DownloadAsync(text),
            OwnPath = TranslateService.Folder
        },
        new()
        {
            Name = "Metin tanıma (OCR)",
            Purpose = "Ekran yakalama: görüntüden metin okuma. Windows'un kendi bileşeni, indirme gerekmez.",
            ModuleId = "screen-capture",
            Installed = () => OcrService.IsOcrSupported,
            ReadyText = "Hazır",
            MissingText = "Dil paketi yok (Windows ayarlarından eklenir)"
        }
    ];
}
