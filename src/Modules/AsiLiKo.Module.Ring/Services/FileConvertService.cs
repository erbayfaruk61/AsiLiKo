using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using SharpCompress.Archives;
using SharpCompress.Common;

namespace AsiLiKo.Module.Ring.Services;

public enum RingFileCategory
{
    Image,
    Video,
    Audio,
    Pdf,
    Document,
    Archive,
    Other
}

/// <summary>Halkadaki bir dilim. <see cref="Action"/> işlemin kimliği, <see cref="Label"/> görünen ad.</summary>
public sealed record RingSliceOption(string Action, string Label, string Subtitle);

/// <summary>Halkanın ön ve (varsa) arka yüzü. Arka yüze Tab veya fare tekerleğiyle geçilir.</summary>
public sealed record RingSliceSet(RingFileCategory Category, IReadOnlyList<RingSliceOption> Front, IReadOnlyList<RingSliceOption> Back);

/// <summary>Dönüştürme için halkadan gelen ayarlar.</summary>
public sealed record RingConvertOptions(int Quality, int PdfDpi, string? TargetDirectory);

public sealed class FileConvertService
{
    // Pencere açan işlemler (halka tarafından ele alınır)
    public const string ActionPdfEdit = "PDF_EDIT";
    public const string ActionPdfPick = "PDF_PICK";

    private readonly ImageConvertService _imageService = new();
    private readonly PdfConvertService _pdfService = new();
    private readonly PdfRenderService _pdfRender = new();
    private readonly DocumentConvertService _documentService = new();
    private readonly FfmpegService _ffmpegService;

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".avi", ".mov", ".webm", ".wmv", ".flv", ".m4v"
    };

    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".flac", ".ogg", ".aac", ".m4a", ".wma", ".opus"
    };

    private static readonly HashSet<string> ArchiveExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".bz2", ".xz"
    };

    public FileConvertService(string? customFfmpegPath = null)
    {
        _ffmpegService = new FfmpegService(customFfmpegPath);
    }

    public bool IsFfmpegAvailable() => _ffmpegService.IsAvailable();

    public static bool IsPdf(string file) => Path.GetExtension(file).Equals(".pdf", StringComparison.OrdinalIgnoreCase);

    public RingFileCategory DetectCategory(IEnumerable<string> files)
    {
        var categories = files
            .Select(f =>
            {
                string ext = Path.GetExtension(f);
                if (IsPdf(f)) return RingFileCategory.Pdf;
                if (_documentService.IsSupported(f)) return RingFileCategory.Document;
                if (_imageService.IsSupported(f)) return RingFileCategory.Image;
                if (VideoExtensions.Contains(ext)) return RingFileCategory.Video;
                if (AudioExtensions.Contains(ext)) return RingFileCategory.Audio;
                if (ArchiveExtensions.Contains(ext)) return RingFileCategory.Archive;
                return RingFileCategory.Other;
            })
            .Distinct()
            .ToList();

        return categories.Count == 1 ? categories[0] : RingFileCategory.Other;
    }

    public static string CategoryLabel(RingFileCategory category) => category switch
    {
        RingFileCategory.Image => "Görsel",
        RingFileCategory.Video => "Video",
        RingFileCategory.Audio => "Ses",
        RingFileCategory.Pdf => "PDF",
        RingFileCategory.Document => "Belge",
        RingFileCategory.Archive => "Arşiv",
        _ => "Dosya"
    };

    public RingSliceSet GetSliceOptions(IEnumerable<string>? files)
    {
        var fileList = files?.ToList() ?? [];
        var category = fileList.Count > 0 ? DetectCategory(fileList) : RingFileCategory.Image;

        IReadOnlyList<RingSliceOption> front, back = [];
        switch (category)
        {
            case RingFileCategory.Image:
                front =
                [
                    new("PNG",  "PNG",  "Kayıpsız"),
                    new("JPG",  "JPG",  "Standart"),
                    new("WEBP", "WEBP", "Web için hafif"),
                    new("PDF",  "PDF",  fileList.Count > 1 ? "Tek belge" : "Belge"),
                    new("ICO",  "ICO",  "Simge"),
                    new("ZIP",  "ZIP",  "Arşivle"),
                ];
                back =
                [
                    new("IMG_ROT_L", "Sola", "90° döndür"),
                    new("IMG_ROT_R", "Sağa", "90° döndür"),
                    new("IMG_GRAY",  "Gri",  "Siyah-beyaz"),
                    new("IMG_HALF",  "%50",  "Küçült"),
                    new("BMP",       "BMP",  "Bitmap"),
                    new("TIFF",      "TIFF", "Baskı"),
                ];
                break;
            case RingFileCategory.Pdf:
                front =
                [
                    new("PDF_JPG",   "JPG",    "Her sayfa"),
                    new("PDF_PNG",   "PNG",    "Her sayfa"),
                    new(ActionPdfEdit, "Düzenle", "Sayfalar"),
                    new("PDF_SPLIT", "Ayır",   "Sayfalara böl"),
                    new("PDF_MERGE", "Birleştir", fileList.Count > 1 ? $"{fileList.Count} PDF" : "Tek PDF"),
                    new(ActionPdfPick, "Sayfa al", "Aralık seç"),
                    new("PDF_TXT",   "TXT",    "Metni çıkar"),
                    new("ZIP",       "ZIP",    "Arşivle"),
                ];
                back =
                [
                    new("PDF_ROT_L",   "Sola",   "90° döndür"),
                    new("PDF_ROT_R",   "Sağa",   "90° döndür"),
                    new("PDF_ROT_180", "180°",   "Ters çevir"),
                    new("PDF_LONG",    "Uzun",   "Tek PNG"),
                    new("PDF_COVER",   "Kapak",  "1. sayfa JPG"),
                ];
                break;
            case RingFileCategory.Video:
                front =
                [
                    new("MP4", "MP4", "H.264"),
                    new("MKV", "MKV", "Kapsayıcı"),
                    new("GIF", "GIF", "Animasyon"),
                    new("MP3", "MP3", "Sesi çıkar"),
                    new("WAV", "WAV", "Kayıpsız ses"),
                    new("ZIP", "ZIP", "Arşivle"),
                ];
                break;
            case RingFileCategory.Audio:
                front =
                [
                    new("MP3",  "MP3",  "Standart"),
                    new("WAV",  "WAV",  "Kayıpsız"),
                    new("FLAC", "FLAC", "Hi-Fi"),
                    new("OGG",  "OGG",  "Açık"),
                    new("AAC",  "AAC",  "Mobil"),
                    new("ZIP",  "ZIP",  "Arşivle"),
                ];
                break;
            case RingFileCategory.Document:
                front =
                [
                    new("HTML", "HTML", "Web sayfası"),
                    new("MD",   "MD",   "Markdown"),
                    new("TXT",  "TXT",  "Düz metin"),
                    new("ZIP",  "ZIP",  "Arşivle"),
                ];
                break;
            case RingFileCategory.Archive:
                front =
                [
                    new("ÇIKAR",  "Çıkar",  "Klasöre aç"),
                    new("ZIP",    "ZIP",    "Paketle"),
                    new("TAR.GZ", "TAR.GZ", "Paketle"),
                ];
                break;
            default:
                front =
                [
                    new("PDF",    "PDF",    "Tek belge"),
                    new("ZIP",    "ZIP",    "Paketle"),
                    new("TAR.GZ", "TAR.GZ", "Paketle"),
                ];
                break;
        }

        return new RingSliceSet(category, front, back);
    }

    /// <summary>Dosyaları seçilen işleme göre dönüştürür. Pencere açan işlemler burada ele alınmaz.</summary>
    public async Task<List<string>> ConvertAsync(IReadOnlyList<string> sourceFiles, string action, RingConvertOptions options,
        IProgress<double>? progress = null)
    {
        var results = new List<string>();
        if (sourceFiles.Count == 0) return results;

        string fmt = action.Trim().ToUpperInvariant();
        string? dir = options.TargetDirectory;
        var pdfs = sourceFiles.Where(IsPdf).ToList();

        // ── PDF işlemleri ─────────────────────────────────────────────
        if (fmt.StartsWith("PDF_", StringComparison.Ordinal))
        {
            if (pdfs.Count == 0) throw new InvalidOperationException("PDF dosyası bulunamadı.");

            switch (fmt)
            {
                case "PDF_MERGE":
                    results.Add(await Task.Run(() => _pdfService.MergePdfs(pdfs, dir)));
                    return results;
                case "PDF_JPG" or "PDF_PNG" or "PDF_COVER":
                    for (int i = 0; i < pdfs.Count; i++)
                    {
                        var sub = Scale(progress, i, pdfs.Count);
                        results.AddRange(fmt == "PDF_COVER"
                            ? await _pdfRender.ExportImagesAsync(pdfs[i], "JPG", options.PdfDpi, options.Quality, dir, [0], sub, "_kapak")
                            : await _pdfRender.ExportImagesAsync(pdfs[i], fmt[4..], options.PdfDpi, options.Quality, dir, null, sub));
                    }
                    return results;
                case "PDF_LONG":
                    for (int i = 0; i < pdfs.Count; i++)
                        results.Add(await _pdfRender.ExportLongImageAsync(pdfs[i], options.PdfDpi, dir, Scale(progress, i, pdfs.Count)));
                    return results;
            }

            await Task.Run(() =>
            {
                for (int i = 0; i < pdfs.Count; i++)
                {
                    string file = pdfs[i];
                    var sub = Scale(progress, i, pdfs.Count);
                    switch (fmt)
                    {
                        case "PDF_SPLIT": results.AddRange(_pdfService.SplitPdf(file, dir, sub)); break;
                        case "PDF_TXT": results.Add(_pdfService.ExtractText(file, dir, sub)); break;
                        case "PDF_ROT_L": results.Add(_pdfService.Rotate(file, -90, dir)); break;
                        case "PDF_ROT_R": results.Add(_pdfService.Rotate(file, 90, dir)); break;
                        case "PDF_ROT_180": results.Add(_pdfService.Rotate(file, 180, dir)); break;
                        default: throw new NotSupportedException($"Bilinmeyen PDF işlemi: {fmt}");
                    }
                    sub?.Report(1);
                }
            });
            return results;
        }

        return await Task.Run(() => ConvertSync(sourceFiles, fmt, options, progress));
    }

    private List<string> ConvertSync(IReadOnlyList<string> sourceFiles, string fmt, RingConvertOptions options, IProgress<double>? progress)
    {
        var results = new List<string>();
        string? targetDirectory = options.TargetDirectory;

        if (fmt == "ZIP")
        {
            results.Add(CreateZipArchive(sourceFiles, targetDirectory));
            return results;
        }

        if (fmt == "TAR.GZ")
        {
            results.Add(CreateTarGzArchive(sourceFiles, targetDirectory));
            return results;
        }

        if (fmt == "ÇIKAR")
        {
            var archives = sourceFiles.Where(f => ArchiveExtensions.Contains(Path.GetExtension(f))).ToList();
            for (int i = 0; i < archives.Count; i++)
            {
                results.Add(ExtractArchive(archives[i], targetDirectory));
                progress?.Report((i + 1) / (double)archives.Count);
            }
            return results;
        }

        if (fmt == "PDF")
        {
            var pdfFiles = sourceFiles.Where(IsPdf).ToList();
            var imageFiles = sourceFiles.Where(f => _imageService.IsSupported(f)).ToList();

            if (pdfFiles.Count > 0 && imageFiles.Count == 0)
            {
                results.Add(_pdfService.MergePdfs(pdfFiles, targetDirectory));
                return results;
            }

            if (pdfFiles.Count > 0 && imageFiles.Count > 0)
            {
                string tempImgPdf = _imageService.ConvertImagesToSinglePdf(imageFiles, Path.GetTempPath());
                try
                {
                    var allPdfs = new List<string>(pdfFiles) { tempImgPdf };
                    results.Add(_pdfService.MergePdfs(allPdfs, targetDirectory));
                }
                finally
                {
                    if (File.Exists(tempImgPdf)) File.Delete(tempImgPdf);
                }
                return results;
            }
        }

        var category = DetectCategory(sourceFiles);
        if (category == RingFileCategory.Image)
        {
            if (fmt == "PDF" && sourceFiles.Count > 1)
            {
                results.Add(_imageService.ConvertImagesToSinglePdf(sourceFiles, targetDirectory));
                return results;
            }

            var images = sourceFiles.Where(_imageService.IsSupported).ToList();
            for (int i = 0; i < images.Count; i++)
            {
                results.Add(fmt.StartsWith("IMG_", StringComparison.Ordinal)
                    ? _imageService.Transform(images[i], fmt, options.Quality, targetDirectory)
                    : _imageService.ConvertSingle(images[i], fmt, options.Quality, targetDirectory));
                progress?.Report((i + 1) / (double)images.Count);
            }
            return results;
        }

        if (category is RingFileCategory.Video or RingFileCategory.Audio)
        {
            for (int i = 0; i < sourceFiles.Count; i++)
            {
                results.Add(_ffmpegService.Convert(sourceFiles[i], fmt, targetDirectory));
                progress?.Report((i + 1) / (double)sourceFiles.Count);
            }
            return results;
        }

        if (category == RingFileCategory.Document)
        {
            for (int i = 0; i < sourceFiles.Count; i++)
            {
                results.Add(_documentService.Convert(sourceFiles[i], fmt, targetDirectory));
                progress?.Report((i + 1) / (double)sourceFiles.Count);
            }
            return results;
        }

        throw new NotSupportedException($"'{fmt}' bu dosya türü için desteklenmiyor.");
    }

    /// <summary>Toplam ilerlemenin i. parçasını raporlayan alt ilerleme.</summary>
    private static IProgress<double>? Scale(IProgress<double>? parent, int index, int count) =>
        parent is null ? null : new Progress<double>(v => parent.Report((index + Math.Clamp(v, 0, 1)) / count));

    private static string CreateZipArchive(IReadOnlyList<string> files, string? targetDirectory)
    {
        string first = files[0];
        string dir = !string.IsNullOrEmpty(targetDirectory) && Directory.Exists(targetDirectory)
            ? targetDirectory
            : Path.GetDirectoryName(first) ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

        string baseName = files.Count == 1 ? Path.GetFileNameWithoutExtension(first) : "AsiLiKo_Arsiv";
        string zipPath = Path.Combine(dir, $"{baseName}.zip");

        int counter = 1;
        while (File.Exists(zipPath))
        {
            zipPath = Path.Combine(dir, $"{baseName}_{counter++}.zip");
        }

        using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (var file in files)
        {
            if (File.Exists(file))
                archive.CreateEntryFromFile(file, Path.GetFileName(file), CompressionLevel.Optimal);
            else if (Directory.Exists(file))
                AddDirectoryToZip(archive, file, Path.GetFileName(file));
        }

        return zipPath;
    }

    private static void AddDirectoryToZip(ZipArchive archive, string sourceDir, string entryPrefix)
    {
        foreach (var file in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(sourceDir, file);
            archive.CreateEntryFromFile(file, Path.Combine(entryPrefix, rel), CompressionLevel.Optimal);
        }
    }

    private static string CreateTarGzArchive(IReadOnlyList<string> files, string? targetDirectory)
    {
        string first = files[0];
        string dir = !string.IsNullOrEmpty(targetDirectory) && Directory.Exists(targetDirectory)
            ? targetDirectory
            : Path.GetDirectoryName(first) ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

        string baseName = files.Count == 1 ? Path.GetFileNameWithoutExtension(first) : "AsiLiKo_Arsiv";
        string tarGzPath = Path.Combine(dir, $"{baseName}.tar.gz");

        int counter = 1;
        while (File.Exists(tarGzPath))
        {
            tarGzPath = Path.Combine(dir, $"{baseName}_{counter++}.tar.gz");
        }

        using var fs = File.Create(tarGzPath);
        using var gzip = new GZipStream(fs, CompressionLevel.Optimal);
        using var tarWriter = new TarWriter(gzip, TarEntryFormat.Pax);

        foreach (var file in files)
        {
            if (File.Exists(file))
            {
                tarWriter.WriteEntry(file, Path.GetFileName(file));
            }
            else if (Directory.Exists(file))
            {
                string rootName = Path.GetFileName(file);
                foreach (var subFile in Directory.EnumerateFiles(file, "*", SearchOption.AllDirectories))
                {
                    string rel = Path.GetRelativePath(file, subFile).Replace('\\', '/');
                    tarWriter.WriteEntry(subFile, $"{rootName}/{rel}");
                }
            }
        }

        return tarGzPath;
    }

    private static string ExtractArchive(string archiveFilePath, string? targetDirectory)
    {
        string dir = !string.IsNullOrEmpty(targetDirectory) && Directory.Exists(targetDirectory)
            ? targetDirectory
            : Path.GetDirectoryName(archiveFilePath) ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

        string baseName = Path.GetFileNameWithoutExtension(archiveFilePath);
        if (baseName.EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
            baseName = Path.GetFileNameWithoutExtension(baseName);

        string extractDir = Path.Combine(dir, baseName);

        int counter = 1;
        while (Directory.Exists(extractDir))
        {
            extractDir = Path.Combine(dir, $"{baseName}_{counter++}");
        }
        Directory.CreateDirectory(extractDir);

        if (Path.GetExtension(archiveFilePath).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            ZipFile.ExtractToDirectory(archiveFilePath, extractDir);
            return extractDir;
        }

        using var archive = ArchiveFactory.OpenArchive(archiveFilePath);
        foreach (var entry in archive.Entries)
        {
            if (!entry.IsDirectory)
            {
                entry.WriteToDirectory(extractDir, new ExtractionOptions
                {
                    ExtractFullPath = true,
                    Overwrite = true
                });
            }
        }

        return extractDir;
    }
}
