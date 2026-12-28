using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;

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
public sealed record RingConvertOptions(int Quality, int PdfDpi, string? TargetDirectory,
    Func<PasswordRequest, string?>? AskPassword = null,
    Func<IReadOnlyList<string>>? SavedPasswords = null,
    Action<string, string>? OfferToSave = null,
    Action<string>? Engine = null,
    CancellationToken Cancel = default); // (arşiv adı, elle girilip tutan şifre)

/// <summary>Arşiv şifresi isteği. <c>Create</c>: yeni şifreli arşiv; <c>Wrong</c>: önceki şifre açmadı.</summary>
public sealed record PasswordRequest(string FileName, bool Create, bool Wrong = false)
{
    /// <summary>Şifreli ZIP oluştururken pencerede işaretlenir: dosya adları dışarıdan görünmesin.</summary>
    public bool HideNames { get; set; }
}

public sealed class FileConvertService
{
    // Pencere açan işlemler (halka tarafından ele alınır)
    public const string ActionPdfEdit = "PDF_EDIT";
    public const string ActionPdfPick = "PDF_PICK";
    public const string ActionZipPassword = "ZIP_SIFRE";
    public const string ActionVideoEdit = "VIDEO_DUZENLE";
    public const string ActionVideo720 = "VIDEO_720";
    public const string ActionVideo480 = "VIDEO_480";
    public const string ActionVideoWhatsApp = "VIDEO_WHATSAPP";
    public const int WhatsAppMegabytes = 64;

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

    public VideoEditService CreateVideoEditor() => new(_ffmpegService.ResolveFfmpegPath()
        ?? throw new FileNotFoundException("FFmpeg (ffmpeg.exe) bulunamadı. Genel Ayarlar > Harici Araçlar bölümünden indirebilirsiniz."));

    public static bool IsPdf(string file) => Path.GetExtension(file).Equals(".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>.dat uzantısını pek çok program kullanır; yalnızca içi MPEG video olanlar (VCD) video sayılır.</summary>
    public static bool IsVideoDat(string file)
    {
        if (!VideoEditService.IsDat(file) || !File.Exists(file)) return false;
        try
        {
            Span<byte> head = stackalloc byte[12];
            using var stream = File.OpenRead(file);
            if (stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) < head.Length) return false;
            return head[..4].SequenceEqual("RIFF"u8) && head[8..].SequenceEqual("CDXA"u8)
                   || head[..4].SequenceEqual(new byte[] { 0, 0, 1, 0xBA });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public RingFileCategory DetectCategory(IEnumerable<string> files)
    {
        var categories = files
            .Select(f =>
            {
                string ext = Path.GetExtension(f);
                if (IsPdf(f)) return RingFileCategory.Pdf;
                if (_documentService.IsSupported(f)) return RingFileCategory.Document;
                if (_imageService.IsSupported(f)) return RingFileCategory.Image;
                if (VideoExtensions.Contains(ext) || IsVideoDat(f)) return RingFileCategory.Video;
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
                    new("IMG_UP2",   "2×",   "Büyüt"),
                    new("IMG_UP4",   "4×",   "Büyüt"),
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
                    new(ActionVideoEdit, "Düzenle", "Kes, kırp"),
                    new("ZIP", "ZIP", "Arşivle"),
                ];
                back =
                [
                    new(ActionVideo720,      "720p",     "Küçült"),
                    new(ActionVideo480,      "480p",     "Küçült"),
                    new(ActionVideoWhatsApp, "WhatsApp", $"En çok {WhatsAppMegabytes} MB"),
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

        // ZIP sunan her türde hemen yanına şifreli seçeneği
        front = front.SelectMany(o => o.Action == "ZIP"
            ? new[] { o, new RingSliceOption(ActionZipPassword, "Şifreli", "ZIP") }
            : [o]).ToList();

        return new RingSliceSet(category, front, back);
    }

    /// <summary>Dosyaları seçilen işleme göre dönüştürür. Pencere açan işlemler burada ele alınmaz.</summary>
    public async Task<List<string>> ConvertAsync(IReadOnlyList<string> sourceFiles, string action, RingConvertOptions options,
        IProgress<double>? progress = null)
    {
        var results = new List<string>();
        if (sourceFiles.Count == 0) return results;

        // İptal: her ilerleme bildirimi bir durma noktasıdır (sayfalar ve dosyalar arasında)
        var ct = options.Cancel;
        if (progress is not null) progress = new Checkpoint(progress, ct);

        string fmt = action.Trim().ToUpperInvariant();
        string? dir = options.TargetDirectory;
        var pdfs = sourceFiles.Where(IsPdf).ToList();

        // Video ve seste kodlayıcıyı FFmpeg bildirir; diğerleri baştan bellidir
        if (fmt.StartsWith("PDF_", StringComparison.Ordinal))
            options.Engine?.Invoke("CPU");
        else if (fmt is "IMG_UP2" or "IMG_UP4")
            options.Engine?.Invoke("GPU");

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

        if (fmt is ActionVideo720 or ActionVideo480 or ActionVideoWhatsApp)
        {
            var editor = CreateVideoEditor();
            for (int i = 0; i < sourceFiles.Count; i++)
            {
                var request = new VideoEditRequest(sourceFiles[i], [], TargetDirectory: dir,
                    ShortSide: fmt == ActionVideo480 ? 480 : 720,
                    MaxMegabytes: fmt == ActionVideoWhatsApp ? WhatsAppMegabytes : null,
                    AutoSize: fmt == ActionVideoWhatsApp,
                    Suffix: fmt switch { ActionVideo720 => "720p", ActionVideo480 => "480p", _ => "whatsapp" });
                try
                {
                    results.AddRange(await editor.ExportAsync(request, Scale(progress, i, sourceFiles.Count), ct, options.Engine));
                }
                finally
                {
                    editor.Cleanup();
                }
            }
            return results;
        }

        if (fmt is "IMG_UP2" or "IMG_UP4")
        {
            var upscaler = new UpscaleService();
            var images = sourceFiles.Where(_imageService.IsSupported).ToList();
            for (int i = 0; i < images.Count; i++)
            {
                int index = i;
                results.Add(await Task.Run(() => upscaler.UpscaleAsync(images[index], fmt == "IMG_UP2" ? 2 : 4,
                    options.Quality, dir, Scale(progress, index, images.Count), ct)));
            }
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
            results.Add(CreateZipArchive(sourceFiles, targetDirectory, options.Cancel));
            return results;
        }

        if (fmt == ActionZipPassword)
        {
            results.Add(CreateEncryptedZip(sourceFiles, targetDirectory, options.AskPassword, options.Cancel));
            return results;
        }

        if (fmt == "TAR.GZ")
        {
            results.Add(CreateTarGzArchive(sourceFiles, targetDirectory, options.Cancel));
            return results;
        }

        if (fmt == "ÇIKAR")
        {
            var archives = sourceFiles.Where(f => ArchiveExtensions.Contains(Path.GetExtension(f))).ToList();
            for (int i = 0; i < archives.Count; i++)
            {
                results.Add(ExtractArchive(archives[i], options));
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
        if (category is not (RingFileCategory.Video or RingFileCategory.Audio)) options.Engine?.Invoke("CPU");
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
                results.Add(_ffmpegService.Convert(sourceFiles[i], fmt, targetDirectory, Scale(progress, i, sourceFiles.Count), options.Engine, options.Cancel));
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
        parent is null ? null : new Checkpoint(parent, default, v => v < 0 ? v : (index + Math.Min(v, 1)) / count);

    /// <summary>Bildirimi anında iletir; iptal istenmişse işi o noktada keser.</summary>
    private sealed class Checkpoint(IProgress<double> parent, CancellationToken ct, Func<double, double>? map = null)
        : IProgress<double>
    {
        public void Report(double value)
        {
            ct.ThrowIfCancellationRequested();
            parent.Report(map?.Invoke(value) ?? value);
        }
    }

    /// <summary>Adlar gizlenirken içteki ZIP'in adı; çıkarırken bu adla tanınıp kendiliğinden açılır.</summary>
    private const string HiddenInnerName = "AsiLiKo_icerik.zip";

    private static string NextZipPath(IReadOnlyList<string> files, string? targetDirectory, bool neutralName = false)
    {
        string first = files[0];
        string dir = !string.IsNullOrEmpty(targetDirectory) && Directory.Exists(targetDirectory)
            ? targetDirectory
            : Path.GetDirectoryName(first) ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

        string baseName = files.Count == 1 && !neutralName ? Path.GetFileNameWithoutExtension(first) : "AsiLiKo_Arsiv";
        string zipPath = Path.Combine(dir, $"{baseName}.zip");

        int counter = 1;
        while (File.Exists(zipPath))
        {
            zipPath = Path.Combine(dir, $"{baseName}_{counter++}.zip");
        }

        return zipPath;
    }

    private static string CreateEncryptedZip(IReadOnlyList<string> files, string? targetDirectory,
        Func<PasswordRequest, string?>? askPassword, CancellationToken ct)
    {
        string zipPath = NextZipPath(files, targetDirectory);
        var request = new PasswordRequest(Path.GetFileName(zipPath), Create: true);
        string password = askPassword?.Invoke(request) ?? throw new OperationCanceledException();
        if (password.Length == 0) throw new InvalidOperationException("Şifre boş olamaz.");
        // Adlar gizlenecekse arşivin kendi adı da dosyayı ele vermesin
        if (request.HideNames) zipPath = NextZipPath(files, targetDirectory, neutralName: true);

        try
        {
            using var zip = new ICSharpCode.SharpZipLib.Zip.ZipOutputStream(File.Create(zipPath));
            zip.Password = password;

            void Add(string file, string entryName)
            {
                ct.ThrowIfCancellationRequested();
                using var source = File.OpenRead(file);
                zip.PutNextEntry(new ICSharpCode.SharpZipLib.Zip.ZipEntry(entryName.Replace('\\', '/'))
                {
                    AESKeySize = 256,
                    IsUnicodeText = true,
                    DateTime = File.GetLastWriteTime(file),
                    Size = source.Length
                });
                source.CopyTo(zip);
                zip.CloseEntry();
            }

            if (request.HideNames)
            {
                // ZIP dosya adlarını şifrelemez: her şeyi içteki ZIP'e koyup onu şifreliyoruz.
                // Doğrudan akışa yazılır, diske şifresiz ara dosya çıkmaz.
                zip.PutNextEntry(new ICSharpCode.SharpZipLib.Zip.ZipEntry(HiddenInnerName) { AESKeySize = 256 });
                using (var inner = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
                    AddToZip(inner, files, ct);
                zip.CloseEntry();
            }
            else
            {
                foreach (var file in files)
                {
                    if (File.Exists(file))
                        Add(file, Path.GetFileName(file));
                    else if (Directory.Exists(file))
                        foreach (var sub in Directory.EnumerateFiles(file, "*", SearchOption.AllDirectories))
                            Add(sub, Path.Combine(Path.GetFileName(file), Path.GetRelativePath(file, sub)));
                }
            }
        }
        catch
        {
            File.Delete(zipPath); // yarım arşiv kalmasın
            throw;
        }

        return zipPath;
    }

    private static string CreateZipArchive(IReadOnlyList<string> files, string? targetDirectory, CancellationToken ct)
    {
        string zipPath = NextZipPath(files, targetDirectory);
        try
        {
            using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            AddToZip(archive, files, ct);
        }
        catch (OperationCanceledException)
        {
            File.Delete(zipPath); // yarım arşiv kalmasın
            throw;
        }
        return zipPath;
    }

    private static void AddToZip(ZipArchive archive, IReadOnlyList<string> files, CancellationToken ct)
    {
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            if (File.Exists(file))
                archive.CreateEntryFromFile(file, Path.GetFileName(file), CompressionLevel.Optimal);
            else if (Directory.Exists(file))
                AddDirectoryToZip(archive, file, Path.GetFileName(file), ct);
        }
    }

    private static void AddDirectoryToZip(ZipArchive archive, string sourceDir, string entryPrefix, CancellationToken ct)
    {
        foreach (var file in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            string rel = Path.GetRelativePath(sourceDir, file);
            archive.CreateEntryFromFile(file, Path.Combine(entryPrefix, rel), CompressionLevel.Optimal);
        }
    }

    private static string CreateTarGzArchive(IReadOnlyList<string> files, string? targetDirectory, CancellationToken ct)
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

        try
        {
            using var fs = File.Create(tarGzPath);
            using var gzip = new GZipStream(fs, CompressionLevel.Optimal);
            using var tarWriter = new TarWriter(gzip, TarEntryFormat.Pax);

            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();
                if (File.Exists(file))
                {
                    tarWriter.WriteEntry(file, Path.GetFileName(file));
                }
                else if (Directory.Exists(file))
                {
                    string rootName = Path.GetFileName(file);
                    foreach (var subFile in Directory.EnumerateFiles(file, "*", SearchOption.AllDirectories))
                    {
                        ct.ThrowIfCancellationRequested();
                        string rel = Path.GetRelativePath(file, subFile).Replace('\\', '/');
                        tarWriter.WriteEntry(subFile, $"{rootName}/{rel}");
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            File.Delete(tarGzPath); // yarım arşiv kalmasın
            throw;
        }

        return tarGzPath;
    }

    private static bool IsEncrypted(string archiveFilePath)
    {
        try
        {
            using var archive = ArchiveFactory.OpenArchive(archiveFilePath);
            return archive.Entries.Any(e => e.IsEncrypted);
        }
        catch (SharpCompress.Common.CryptographicException)
        {
            return true; // dosya adları da şifreli (rar -hp, 7z -mhe)
        }
        catch
        {
            return false; // bozuk/tanınmayan arşiv: hatayı normal çıkarma yolu versin
        }
    }

    /// <summary>AES şifreli ZIP mi? SharpCompress bazı araçların (bizimki dahil) AES arşivlerini doğrulayamıyor.</summary>
    private static bool IsAesZip(string archiveFilePath)
    {
        if (!Path.GetExtension(archiveFilePath).Equals(".zip", StringComparison.OrdinalIgnoreCase)) return false;
        using var zip = new ICSharpCode.SharpZipLib.Zip.ZipFile(archiveFilePath);
        return zip.Cast<ICSharpCode.SharpZipLib.Zip.ZipEntry>().Any(e => e.AESKeySize > 0);
    }

    private static void ExtractAesZip(string archiveFilePath, string extractDir, string password)
    {
        using var zip = new ICSharpCode.SharpZipLib.Zip.ZipFile(archiveFilePath) { Password = password };
        string root = Path.GetFullPath(extractDir) + Path.DirectorySeparatorChar;

        foreach (ICSharpCode.SharpZipLib.Zip.ZipEntry entry in zip)
        {
            string target = Path.GetFullPath(Path.Combine(extractDir, entry.Name));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new IOException($"Arşivde klasör dışına yazmaya çalışan giriş var: {entry.Name}");

            if (entry.IsDirectory)
            {
                Directory.CreateDirectory(target);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var source = zip.GetInputStream(entry);
            using var output = File.Create(target);
            source.CopyTo(output);
        }
    }

    private static void ExtractEntries(string archiveFilePath, string extractDir, string? password)
    {
        using var archive = ArchiveFactory.OpenArchive(archiveFilePath, new ReaderOptions { Password = password });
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
    }

    /// <summary>
    /// Önce kayıtlı şifreleri dener; tutmazsa doğru şifre girilene ya da vazgeçilene kadar sorar.
    /// Başarısız denemenin klasörünü siler.
    /// </summary>
    private static void ExtractEncrypted(string archiveFilePath, string extractDir, RingConvertOptions options)
    {
        string name = Path.GetFileName(archiveFilePath);
        bool aesZip = IsAesZip(archiveFilePath);

        bool TryExtract(string password)
        {
            Directory.CreateDirectory(extractDir);
            try
            {
                if (aesZip) ExtractAesZip(archiveFilePath, extractDir, password);
                else ExtractEntries(archiveFilePath, extractDir, password);
                return true;
            }
            catch (Exception ex)
            {
                Directory.Delete(extractDir, recursive: true); // klasörü az önce biz oluşturduk
                // Disk/izin hatası şifreyle düzelmez; diğerleri yanlış şifrede kütüphaneden çeşitli türlerde gelir
                if (ex is IOException or UnauthorizedAccessException) throw;
                return false;
            }
        }

        if (options.SavedPasswords?.Invoke().Any(TryExtract) == true) return;

        if (options.AskPassword is null) throw new InvalidOperationException("Arşiv şifreli.");

        for (bool wrong = false; ; wrong = true)
        {
            string password = options.AskPassword(new PasswordRequest(name, Create: false, wrong))
                              ?? throw new OperationCanceledException();
            if (!TryExtract(password)) continue;

            options.OfferToSave?.Invoke(name, password);
            return;
        }
    }

    /// <summary>Adları gizlenmiş arşivden yalnızca içteki ZIP çıkar; onu da açıp kaldırır.</summary>
    private static void UnwrapHiddenNames(string extractDir)
    {
        var entries = Directory.GetFileSystemEntries(extractDir);
        if (entries.Length != 1 || Path.GetFileName(entries[0]) != HiddenInnerName || !File.Exists(entries[0])) return;

        // İçeride aynı adlı bir dosya olabilir: önce çakışmayacak bir ada al
        string inner = Path.Combine(extractDir, $"{Guid.NewGuid():N}.tmp");
        File.Move(entries[0], inner);
        ZipFile.ExtractToDirectory(inner, extractDir);
        File.Delete(inner);
    }

    private static string ExtractArchive(string archiveFilePath, RingConvertOptions options)
    {
        string? targetDirectory = options.TargetDirectory;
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
        if (IsEncrypted(archiveFilePath))
        {
            ExtractEncrypted(archiveFilePath, extractDir, options);
            UnwrapHiddenNames(extractDir);
            return extractDir;
        }

        Directory.CreateDirectory(extractDir);

        if (Path.GetExtension(archiveFilePath).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            ZipFile.ExtractToDirectory(archiveFilePath, extractDir);
            return extractDir;
        }

        ExtractEntries(archiveFilePath, extractDir, null);
        return extractDir;
    }
}
