using System.IO;
using System.Runtime.InteropServices;
using ImageMagick;
using Windows.Storage;
using Windows.Storage.Streams;
using WinPdf = Windows.Data.Pdf;

namespace AsiLiKo.Module.Ring.Services;

/// <summary>
/// PDF sayfalarını görsele çevirir. Windows'un yerleşik PDF motorunu (Windows.Data.Pdf) kullanır;
/// ek bir kütüphane veya internet gerekmez.
/// </summary>
public sealed class PdfRenderService
{
    /// <summary>Tek bir görselin uzun kenarı için üst sınır (bellek ve görüntüleyici uyumluluğu).</summary>
    private const int MaxPixelSide = 12000;

    /// <summary>Uzun görselin en fazla yüksekliği (piksel).</summary>
    private const int MaxLongImageHeight = 30000;

    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();

    /// <summary>
    /// Windows'un PDF motoru sayfa boyutunu ekran ölçeğiyle (ör. %125) büyütülmüş olarak verir.
    /// Gerçek boyut için bu ölçeğe bölünür; aksi halde "150 DPI" çıktı %25 büyük olur.
    /// </summary>
    private static double DisplayScale
    {
        get
        {
            try { return Math.Max(96u, GetDpiForSystem()) / 96.0; }
            catch { return 1.0; }
        }
    }

    /// <summary>Sayfanın inç cinsinden boyutu.</summary>
    private static (double Width, double Height) SizeInInches(WinPdf.PdfPage page)
    {
        double scale = DisplayScale * 96.0;
        return (page.Size.Width / scale, page.Size.Height / scale);
    }

    public static async Task<WinPdf.PdfDocument> OpenAsync(string path)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(path));
            return await WinPdf.PdfDocument.LoadFromFileAsync(file);
        }
        catch (Exception ex) when (ex.HResult == unchecked((int)0x8007052B) || ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"'{Path.GetFileName(path)}' parola korumalı; önce parolasını kaldırın.", ex);
        }
    }

    public static async Task<int> GetPageCountAsync(string path)
    {
        var doc = await OpenAsync(path);
        return (int)doc.PageCount;
    }

    /// <summary>Bir sayfayı verilen genişlikte PNG olarak çizer.</summary>
    public static async Task<byte[]> RenderPagePngAsync(WinPdf.PdfDocument doc, int pageIndex, int width)
    {
        using var page = doc.GetPage((uint)pageIndex);
        var stream = new InMemoryRandomAccessStream();
        try
        {
            var options = new WinPdf.PdfPageRenderOptions { DestinationWidth = (uint)Math.Max(16, width) };
            await page.RenderToStreamAsync(stream, options);
            stream.Seek(0);
            using var managed = stream.AsStreamForRead();
            using var ms = new MemoryStream();
            await managed.CopyToAsync(ms);
            return ms.ToArray();
        }
        finally
        {
            stream.Dispose();
        }
    }

    /// <summary>Bir sayfanın verilen DPI'daki piksel genişliği (uzun kenar sınırıyla).</summary>
    public static int WidthForDpi(WinPdf.PdfDocument doc, int pageIndex, int dpi)
    {
        using var page = doc.GetPage((uint)pageIndex);
        var (inW, inH) = SizeInInches(page);
        double w = inW * dpi;
        double h = inH * dpi;
        double scale = Math.Min(1.0, MaxPixelSide / Math.Max(w, h));
        return (int)Math.Round(w * scale);
    }

    /// <summary>
    /// PDF sayfalarını JPG veya PNG olarak kaydeder. Tek sayfa varsa dosyanın yanına, birden fazlaysa
    /// "&lt;ad&gt;_jpg" klasörüne kaydeder. <paramref name="pages"/> boşsa tüm sayfalar.
    /// </summary>
    public async Task<List<string>> ExportImagesAsync(string pdfPath, string format, int dpi, int quality,
        string? targetDirectory, IReadOnlyList<int>? pages = null, IProgress<double>? progress = null,
        string? nameSuffix = null)
    {
        string ext = format.Equals("PNG", StringComparison.OrdinalIgnoreCase) ? "png" : "jpg";
        var doc = await OpenAsync(pdfPath);
        var indices = pages is { Count: > 0 } ? pages : Enumerable.Range(0, (int)doc.PageCount).ToList();
        if (indices.Count == 0) throw new InvalidOperationException("PDF'te sayfa bulunamadı.");

        string dir = FileNaming.ResolveDirectory(pdfPath, targetDirectory);
        string baseName = Path.GetFileNameWithoutExtension(pdfPath);
        bool single = indices.Count == 1;
        string outDir = single ? dir : FileNaming.UniqueDirectory(dir, $"{baseName}_{ext}");
        if (!single) Directory.CreateDirectory(outDir);

        int digits = Math.Max(2, doc.PageCount.ToString().Length);
        var results = new List<string>(indices.Count);
        for (int n = 0; n < indices.Count; n++)
        {
            int i = indices[n];
            byte[] png = await RenderPagePngAsync(doc, i, WidthForDpi(doc, i, dpi));
            string name = single
                ? $"{baseName}{nameSuffix ?? $"_sayfa{i + 1}"}"
                : $"{baseName}_sayfa{(i + 1).ToString().PadLeft(digits, '0')}";
            string target = FileNaming.UniqueFile(outDir, name, ext);
            await Task.Run(() => SaveImage(png, target, ext, quality));
            results.Add(target);
            progress?.Report((n + 1) / (double)indices.Count);
        }

        // Çok sayfalıysa bildirimde klasör açılsın
        return single ? results : [outDir];
    }

    /// <summary>Tüm sayfaları alt alta tek bir uzun PNG görsel olarak birleştirir.</summary>
    public async Task<string> ExportLongImageAsync(string pdfPath, int dpi, string? targetDirectory, IProgress<double>? progress = null)
    {
        var doc = await OpenAsync(pdfPath);
        int count = (int)doc.PageCount;
        if (count == 0) throw new InvalidOperationException("PDF'te sayfa bulunamadı.");

        // Toplam yükseklik sınırı aşılmasın diye genişliği gerekirse küçült
        double totalHeightAtDpi = 0;
        double maxWidthAtDpi = 0;
        for (int i = 0; i < count; i++)
        {
            using var page = doc.GetPage((uint)i);
            var (inW, inH) = SizeInInches(page);
            totalHeightAtDpi += inH * dpi;
            maxWidthAtDpi = Math.Max(maxWidthAtDpi, inW * dpi);
        }
        double scale = Math.Min(1.0, MaxLongImageHeight / totalHeightAtDpi);
        int width = (int)Math.Max(200, Math.Round(Math.Min(maxWidthAtDpi * scale, 2400)));

        using var collection = new MagickImageCollection();
        for (int i = 0; i < count; i++)
        {
            byte[] png = await RenderPagePngAsync(doc, i, width);
            collection.Add(new MagickImage(png));
            progress?.Report((i + 1) / (double)(count + 1));
        }

        string dir = FileNaming.ResolveDirectory(pdfPath, targetDirectory);
        string target = FileNaming.UniqueFile(dir, $"{Path.GetFileNameWithoutExtension(pdfPath)}_uzun", "png");
        await Task.Run(() =>
        {
            using var result = collection.AppendVertically();
            result.ColorAlpha(MagickColors.White);
            result.Write(target, MagickFormat.Png);
        });
        progress?.Report(1);
        return target;
    }

    private static void SaveImage(byte[] png, string target, string ext, int quality)
    {
        if (ext == "png")
        {
            File.WriteAllBytes(target, png);
            return;
        }

        using var image = new MagickImage(png);
        image.ColorAlpha(MagickColors.White);
        image.Quality = (uint)Math.Clamp(quality, 1, 100);
        image.Write(target, MagickFormat.Jpeg);
    }
}

/// <summary>Çıktı dosyaları için ortak ad ve klasör yardımcıları.</summary>
public static class FileNaming
{
    public static string ResolveDirectory(string referenceFile, string? targetDirectory) =>
        !string.IsNullOrEmpty(targetDirectory) && Directory.Exists(targetDirectory)
            ? targetDirectory
            : Path.GetDirectoryName(referenceFile) ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

    public static string UniqueFile(string dir, string baseName, string ext)
    {
        string path = Path.Combine(dir, $"{baseName}.{ext}");
        int counter = 2;
        while (File.Exists(path))
            path = Path.Combine(dir, $"{baseName} ({counter++}).{ext}");
        return path;
    }

    public static string UniqueDirectory(string dir, string name)
    {
        string path = Path.Combine(dir, name);
        int counter = 2;
        while (Directory.Exists(path) || File.Exists(path))
            path = Path.Combine(dir, $"{name} ({counter++})");
        return path;
    }
}
