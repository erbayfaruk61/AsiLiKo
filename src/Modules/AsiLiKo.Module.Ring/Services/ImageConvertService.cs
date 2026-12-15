using System.IO;
using ImageMagick;

namespace AsiLiKo.Module.Ring.Services;

public sealed class ImageConvertService
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".heic", ".heif", ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".ico", ".tiff", ".tif", ".gif"
    };

    public bool IsSupported(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return false;
        string ext = Path.GetExtension(filePath);
        return SupportedExtensions.Contains(ext);
    }

    /// <summary>
    /// Tek bir dosyayı hedef formata dönüştürür
    /// </summary>
    public string ConvertSingle(string sourceFilePath, string targetFormat, int quality, string? targetDirectory = null)
    {
        if (!File.Exists(sourceFilePath))
            throw new FileNotFoundException("Kaynak dosya bulunamadı", sourceFilePath);

        string ext = targetFormat.TrimStart('.').ToLowerInvariant();
        string dir = !string.IsNullOrEmpty(targetDirectory) && Directory.Exists(targetDirectory)
            ? targetDirectory
            : Path.GetDirectoryName(sourceFilePath) ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

        string baseName = Path.GetFileNameWithoutExtension(sourceFilePath);
        string targetFilePath = Path.Combine(dir, $"{baseName}.{ext}");

        // Dosya adı çakışmasını önle
        int counter = 1;
        while (File.Exists(targetFilePath))
        {
            targetFilePath = Path.Combine(dir, $"{baseName}_{counter++}.{ext}");
        }

        using var image = new MagickImage(sourceFilePath);

        switch (ext)
        {
            case "png":
                image.Format = MagickFormat.Png;
                break;
            case "jpg" or "jpeg":
                image.Format = MagickFormat.Jpeg;
                image.Quality = (uint)Math.Clamp(quality, 1, 100);
                break;
            case "webp":
                image.Format = MagickFormat.WebP;
                image.Quality = (uint)Math.Clamp(quality, 1, 100);
                break;
            case "ico":
                image.Format = MagickFormat.Ico;
                // İkon için standart boyutlara uyarlama (en fazla 256x256)
                if (image.Width > 256 || image.Height > 256)
                {
                    image.Resize(256, 256);
                }
                break;
            case "bmp":
                image.Format = MagickFormat.Bmp;
                break;
            case "tiff" or "tif":
                image.Format = MagickFormat.Tiff;
                break;
            case "pdf":
                image.Format = MagickFormat.Pdf;
                break;
            default:
                throw new NotSupportedException($"Desteklenmeyen hedef format: {targetFormat}");
        }

        image.Write(targetFilePath);
        return targetFilePath;
    }

    /// <summary>
    /// Görseli aynı biçimde düzenler: döndürme, gri tonlama, yarı boyut. Sonuç yeni bir dosyadır.
    /// </summary>
    public string Transform(string sourceFilePath, string action, int quality, string? targetDirectory = null)
    {
        if (!File.Exists(sourceFilePath))
            throw new FileNotFoundException("Kaynak dosya bulunamadı", sourceFilePath);

        string suffix = action switch
        {
            "IMG_ROT_L" => "_sola",
            "IMG_ROT_R" => "_saga",
            "IMG_GRAY" => "_gri",
            "IMG_HALF" => "_yarim",
            _ => throw new NotSupportedException($"Bilinmeyen görsel işlemi: {action}")
        };

        string ext = Path.GetExtension(sourceFilePath).TrimStart('.').ToLowerInvariant();
        if (ext is "heic" or "heif")
            ext = "jpg";
        string dir = FileNaming.ResolveDirectory(sourceFilePath, targetDirectory);
        string target = FileNaming.UniqueFile(dir, Path.GetFileNameWithoutExtension(sourceFilePath) + suffix, ext);

        using var images = new MagickImageCollection(sourceFilePath);
        foreach (var image in images)
        {
            image.AutoOrient();
            switch (action)
            {
                case "IMG_ROT_L": image.Rotate(-90); break;
                case "IMG_ROT_R": image.Rotate(90); break;
                case "IMG_GRAY": image.Grayscale(); break;
                case "IMG_HALF": image.Resize(new Percentage(50)); break;
            }
            if (ext is "jpg" or "jpeg" or "webp") image.Quality = (uint)Math.Clamp(quality, 1, 100);
        }
        images.Write(target);
        return target;
    }

    /// <summary>
    /// Çoklu görselleri tek bir PDF dosyasında birleştirir
    /// </summary>
    public string ConvertImagesToSinglePdf(IEnumerable<string> sourceFiles, string? targetDirectory = null)
    {
        var files = sourceFiles.Where(IsSupported).ToList();
        if (files.Count == 0)
            throw new InvalidOperationException("Dönüştürülecek geçerli görsel bulunamadı");

        string dir = !string.IsNullOrEmpty(targetDirectory) && Directory.Exists(targetDirectory)
            ? targetDirectory
            : Path.GetDirectoryName(files[0]) ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

        string firstBase = Path.GetFileNameWithoutExtension(files[0]);
        string targetPdfPath = Path.Combine(dir, files.Count > 1 ? $"{firstBase}_Birlestirilmis.pdf" : $"{firstBase}.pdf");

        int counter = 1;
        while (File.Exists(targetPdfPath))
        {
            targetPdfPath = Path.Combine(dir, $"{firstBase}_Birlestirilmis_{counter++}.pdf");
        }

        using var collection = new MagickImageCollection();
        foreach (var file in files)
        {
            var img = new MagickImage(file);
            img.Format = MagickFormat.Pdf;
            collection.Add(img);
        }

        collection.Write(targetPdfPath);
        return targetPdfPath;
    }
}
