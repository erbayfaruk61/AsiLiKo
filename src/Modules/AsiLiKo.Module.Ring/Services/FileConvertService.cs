using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using SharpCompress.Archives;
using SharpCompress.Common;
using WpfColor = System.Windows.Media.Color;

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

public sealed record RingSliceOption(string Format, string Subtitle, WpfColor Color);

public sealed class FileConvertService
{
    private readonly ImageConvertService _imageService = new();
    private readonly PdfConvertService _pdfService = new();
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

    public RingFileCategory DetectCategory(IEnumerable<string> files)
    {
        var categories = files
            .Select(f =>
            {
                string ext = Path.GetExtension(f);
                if (ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase)) return RingFileCategory.Pdf;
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

    public IReadOnlyList<RingSliceOption> GetSliceOptions(IEnumerable<string>? files)
    {
        var fileList = files?.ToList() ?? [];
        var category = fileList.Count > 0 ? DetectCategory(fileList) : RingFileCategory.Image;

        return category switch
        {
            RingFileCategory.Image =>
            [
                new("PNG",  "Kayıpsız",  WpfColor.FromRgb(0x38, 0xBD, 0xF8)),
                new("JPG",  "Standart",  WpfColor.FromRgb(0x10, 0xB9, 0x81)),
                new("WEBP", "Web Hafif", WpfColor.FromRgb(0xF5, 0x9E, 0x0B)),
                new("PDF",  "Belge",     WpfColor.FromRgb(0xEF, 0x44, 0x44)),
                new("ICO",  "Simge",     WpfColor.FromRgb(0x8B, 0x5C, 0xF6)),
                new("ZIP",  "Arşivle",   WpfColor.FromRgb(0x06, 0xB6, 0xD4)),
            ],
            RingFileCategory.Video =>
            [
                new("MP4", "H.264",    WpfColor.FromRgb(0x38, 0xBD, 0xF8)),
                new("MKV", "Kapsayıcı",WpfColor.FromRgb(0x8B, 0x5C, 0xF6)),
                new("GIF", "Animasyon",WpfColor.FromRgb(0xF5, 0x9E, 0x0B)),
                new("MP3", "Ses Çıkar",WpfColor.FromRgb(0x10, 0xB9, 0x81)),
                new("WAV", "Kayıpsız", WpfColor.FromRgb(0xEF, 0x44, 0x44)),
                new("ZIP", "Arşivle",  WpfColor.FromRgb(0x06, 0xB6, 0xD4)),
            ],
            RingFileCategory.Audio =>
            [
                new("MP3",  "Standart", WpfColor.FromRgb(0x10, 0xB9, 0x81)),
                new("WAV",  "Kayıpsız", WpfColor.FromRgb(0x38, 0xBD, 0xF8)),
                new("FLAC", "Hi-Fi",    WpfColor.FromRgb(0x8B, 0x5C, 0xF6)),
                new("OGG",  "Açık",     WpfColor.FromRgb(0xF5, 0x9E, 0x0B)),
                new("AAC",  "Mobil",    WpfColor.FromRgb(0xEF, 0x44, 0x44)),
                new("ZIP",  "Arşivle",  WpfColor.FromRgb(0x06, 0xB6, 0xD4)),
            ],
            RingFileCategory.Pdf =>
            [
                new("BİRLEŞTİR", "Tek PDF Yap",  WpfColor.FromRgb(0xEF, 0x44, 0x44)),
                new("AYIR",      "Sayfalara Böl", WpfColor.FromRgb(0xF5, 0x9E, 0x0B)),
                new("ZIP",       "Arşivle",       WpfColor.FromRgb(0x06, 0xB6, 0xD4)),
            ],
            RingFileCategory.Document =>
            [
                new("HTML", "Web Sayfası", WpfColor.FromRgb(0x38, 0xBD, 0xF8)),
                new("MD",   "Markdown",    WpfColor.FromRgb(0x8B, 0x5C, 0xF6)),
                new("TXT",  "Düz Metin",   WpfColor.FromRgb(0x10, 0xB9, 0x81)),
                new("ZIP",  "Arşivle",     WpfColor.FromRgb(0x06, 0xB6, 0xD4)),
            ],
            RingFileCategory.Archive =>
            [
                new("ÇIKAR",  "Klasöre Aç",  WpfColor.FromRgb(0x10, 0xB9, 0x81)),
                new("ZIP",    "ZIP Paketle", WpfColor.FromRgb(0x38, 0xBD, 0xF8)),
                new("TAR.GZ", "TAR.GZ Yap",  WpfColor.FromRgb(0x8B, 0x5C, 0xF6)),
            ],
            _ =>
            [
                new("PDF",    "Tek PDF Yap", WpfColor.FromRgb(0xEF, 0x44, 0x44)),
                new("ZIP",    "ZIP Paketle", WpfColor.FromRgb(0x06, 0xB6, 0xD4)),
                new("TAR.GZ", "TAR.GZ Yap",  WpfColor.FromRgb(0x8B, 0x5C, 0xF6)),
            ]
        };
    }

    public List<string> ConvertFiles(IReadOnlyList<string> sourceFiles, string targetFormat, int quality, string? targetDirectory = null)
    {
        var results = new List<string>();
        if (sourceFiles.Count == 0) return results;

        string fmt = targetFormat.Trim().ToUpperInvariant();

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
            foreach (var file in sourceFiles)
            {
                if (ArchiveExtensions.Contains(Path.GetExtension(file)))
                {
                    results.Add(ExtractArchive(file, targetDirectory));
                }
            }
            return results;
        }

        if (fmt is "BİRLEŞTİR" or "PDF")
        {
            var pdfFiles = sourceFiles.Where(f => Path.GetExtension(f).Equals(".pdf", StringComparison.OrdinalIgnoreCase)).ToList();
            var imageFiles = sourceFiles.Where(f => _imageService.IsSupported(f)).ToList();

            if (pdfFiles.Count > 0 && imageFiles.Count == 0 && (fmt == "BİRLEŞTİR" || pdfFiles.Count > 1))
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

        if (fmt == "AYIR")
        {
            foreach (var file in sourceFiles)
            {
                if (Path.GetExtension(file).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                    results.AddRange(_pdfService.SplitPdf(file, targetDirectory));
            }
            return results;
        }

        var category = DetectCategory(sourceFiles);
        if (category == RingFileCategory.Image)
        {
            if (fmt == "PDF" && sourceFiles.Count > 1)
            {
                results.Add(_imageService.ConvertImagesToSinglePdf(sourceFiles, targetDirectory));
                return results;
            }

            foreach (var file in sourceFiles)
            {
                if (_imageService.IsSupported(file))
                    results.Add(_imageService.ConvertSingle(file, targetFormat, quality, targetDirectory));
            }
            return results;
        }

        if (category is RingFileCategory.Video or RingFileCategory.Audio)
        {
            foreach (var file in sourceFiles)
            {
                results.Add(_ffmpegService.Convert(file, targetFormat, targetDirectory));
            }
            return results;
        }

        if (category == RingFileCategory.Document)
        {
            foreach (var file in sourceFiles)
            {
                results.Add(_documentService.Convert(file, targetFormat, targetDirectory));
            }
            return results;
        }

        throw new NotSupportedException($"'{targetFormat}' formatı bu dosya türü için desteklenmiyor.");
    }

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
