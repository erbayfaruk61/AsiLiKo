using System.IO;
using System.Text;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using PigDocument = UglyToad.PdfPig.PdfDocument;

namespace AsiLiKo.Module.Ring.Services;

/// <summary>Düzenleyicide bir sayfa: hangi dosyanın kaçıncı sayfası ve ne kadar döndürüleceği.</summary>
public sealed record PdfPageRef(string SourcePath, int PageIndex, int RotationDelta = 0);

/// <summary>Sayfa düzeyinde kayıpsız PDF işlemleri (PDFsharp). Sayfa içerikleri yeniden kodlanmaz.</summary>
public sealed class PdfConvertService
{
    public string MergePdfs(IReadOnlyList<string> pdfFiles, string? targetDirectory = null)
    {
        if (pdfFiles.Count == 0)
            throw new ArgumentException("Birleştirilecek PDF dosyası bulunamadı.", nameof(pdfFiles));

        string first = pdfFiles[0];
        string dir = FileNaming.ResolveDirectory(first, targetDirectory);
        string baseName = pdfFiles.Count == 1
            ? $"{Path.GetFileNameWithoutExtension(first)}_birlesik"
            : $"{Path.GetFileNameWithoutExtension(first)}_ve_{pdfFiles.Count - 1}_dosya";
        string outputPath = FileNaming.UniqueFile(dir, baseName, "pdf");

        var pages = new List<PdfPageRef>();
        foreach (string file in pdfFiles.Where(File.Exists))
        {
            int count = GetPageCount(file);
            for (int i = 0; i < count; i++) pages.Add(new PdfPageRef(file, i));
        }
        if (pages.Count == 0)
            throw new InvalidOperationException("Birleştirilecek geçerli PDF sayfası bulunamadı.");

        return Compose(pages, outputPath);
    }

    public List<string> SplitPdf(string pdfFile, string? targetDirectory = null, IProgress<double>? progress = null)
    {
        if (!File.Exists(pdfFile))
            throw new FileNotFoundException("PDF dosyası bulunamadı.", pdfFile);

        string dir = FileNaming.ResolveDirectory(pdfFile, targetDirectory);
        string baseName = Path.GetFileNameWithoutExtension(pdfFile);

        using var inputDoc = Open(pdfFile);
        if (inputDoc.PageCount <= 1)
            throw new InvalidOperationException("Bu PDF zaten tek sayfa.");

        string outputFolder = FileNaming.UniqueDirectory(dir, $"{baseName}_sayfalar");
        Directory.CreateDirectory(outputFolder);
        int digits = Math.Max(2, inputDoc.PageCount.ToString().Length);

        for (int i = 0; i < inputDoc.PageCount; i++)
        {
            using var pageDoc = new PdfDocument();
            pageDoc.AddPage(inputDoc.Pages[i]);
            pageDoc.Save(Path.Combine(outputFolder, $"{baseName}_sayfa{(i + 1).ToString().PadLeft(digits, '0')}.pdf"));
            progress?.Report((i + 1) / (double)inputDoc.PageCount);
        }

        return [outputFolder];
    }

    /// <summary>Tüm sayfaları döndürür (90 = sağa, -90 = sola, 180 = ters).</summary>
    public string Rotate(string pdfFile, int degrees, string? targetDirectory = null)
    {
        int count = GetPageCount(pdfFile);
        var pages = Enumerable.Range(0, count).Select(i => new PdfPageRef(pdfFile, i, degrees)).ToList();
        string suffix = degrees switch { 90 => "_saga", -90 or 270 => "_sola", _ => "_ters" };
        string dir = FileNaming.ResolveDirectory(pdfFile, targetDirectory);
        return Compose(pages, FileNaming.UniqueFile(dir, Path.GetFileNameWithoutExtension(pdfFile) + suffix, "pdf"));
    }

    /// <summary>Seçilen sayfalardan yeni bir PDF oluşturur.</summary>
    public string ExtractPages(string pdfFile, IReadOnlyList<int> pageIndices, string? targetDirectory = null)
    {
        if (pageIndices.Count == 0) throw new InvalidOperationException("Hiç sayfa seçilmedi.");
        string dir = FileNaming.ResolveDirectory(pdfFile, targetDirectory);
        string label = DescribeRange(pageIndices);
        string target = FileNaming.UniqueFile(dir, $"{Path.GetFileNameWithoutExtension(pdfFile)}_s{label}", "pdf");
        return Compose(pageIndices.Select(i => new PdfPageRef(pdfFile, i)).ToList(), target);
    }

    /// <summary>
    /// Sayfaları verilen sırada ve döndürmeyle yeni bir PDF'e yazar. Hedef, kaynaklardan biriyse önce
    /// geçici dosyaya yazılır, sonra yerine taşınır.
    /// </summary>
    public string Compose(IReadOnlyList<PdfPageRef> pages, string outputPath)
    {
        if (pages.Count == 0) throw new InvalidOperationException("Kaydedilecek sayfa yok.");

        var opened = new Dictionary<string, PdfDocument>(StringComparer.OrdinalIgnoreCase);
        string tempPath = outputPath + ".tmp";
        try
        {
            using var output = new PdfDocument();
            foreach (var p in pages)
            {
                if (!opened.TryGetValue(p.SourcePath, out var source))
                    opened[p.SourcePath] = source = Open(p.SourcePath);

                var page = output.AddPage(source.Pages[p.PageIndex]);
                if (p.RotationDelta % 360 != 0)
                    page.Rotate = Normalize(page.Rotate + p.RotationDelta);
            }
            output.Save(tempPath);
        }
        finally
        {
            foreach (var doc in opened.Values) doc.Dispose();
        }

        File.Move(tempPath, outputPath, overwrite: true);
        return outputPath;
    }

    /// <summary>PDF'teki metni sayfa sırasıyla TXT dosyasına çıkarır.</summary>
    public string ExtractText(string pdfFile, string? targetDirectory = null, IProgress<double>? progress = null)
    {
        var sb = new StringBuilder();
        bool anyText = false;
        using (var doc = PigDocument.Open(pdfFile))
        {
            int total = doc.NumberOfPages;
            int n = 0;
            foreach (var page in doc.GetPages())
            {
                n++;
                string pageText = ContentOrderTextExtractor.GetText(page).Trim();
                anyText |= pageText.Length > 0;
                if (total > 1) sb.AppendLine($"───── Sayfa {n} ─────");
                sb.AppendLine(pageText);
                sb.AppendLine();
                progress?.Report(n / (double)Math.Max(1, total));
            }
        }

        if (!anyText)
            throw new InvalidOperationException("Bu PDF'te seçilebilir metin yok; taranmış veya görsel bir belge olabilir.");

        string text = sb.ToString();
        string dir = FileNaming.ResolveDirectory(pdfFile, targetDirectory);
        string target = FileNaming.UniqueFile(dir, Path.GetFileNameWithoutExtension(pdfFile), "txt");
        File.WriteAllText(target, text, new UTF8Encoding(true));
        return target;
    }

    public static int GetPageCount(string pdfFile)
    {
        using var doc = Open(pdfFile);
        return doc.PageCount;
    }

    /// <summary>"1-3, 5, 8-" gibi bir aralığı 0 tabanlı sayfa numaralarına çevirir. Hatalıysa null döner.</summary>
    public static List<int>? ParsePageRange(string text, int pageCount)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var result = new List<int>();
        foreach (string raw in text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            string part = raw.Trim();
            int dash = part.IndexOf('-');
            int start, end;
            if (dash < 0)
            {
                if (!int.TryParse(part, out start)) return null;
                end = start;
            }
            else
            {
                string a = part[..dash].Trim(), b = part[(dash + 1)..].Trim();
                start = a.Length == 0 ? 1 : int.TryParse(a, out int s) ? s : -1;
                end = b.Length == 0 ? pageCount : int.TryParse(b, out int e) ? e : -1;
                if (start < 0 || end < 0) return null;
            }
            if (start < 1 || end > pageCount || start > end) return null;
            for (int i = start; i <= end; i++)
                if (!result.Contains(i - 1)) result.Add(i - 1);
        }
        return result.Count > 0 ? result : null;
    }

    /// <summary>0 tabanlı sayfaları "1-3_5" gibi kısa bir etikete çevirir.</summary>
    public static string DescribeRange(IReadOnlyList<int> pages)
    {
        var parts = new List<string>();
        int i = 0;
        while (i < pages.Count)
        {
            int start = pages[i];
            int end = start;
            while (i + 1 < pages.Count && pages[i + 1] == end + 1) { i++; end++; }
            parts.Add(start == end ? $"{start + 1}" : $"{start + 1}-{end + 1}");
            i++;
        }
        string label = string.Join("_", parts);
        return label.Length > 40 ? $"{pages.Count}_sayfa" : label;
    }

    private static PdfDocument Open(string path)
    {
        try
        {
            return PdfReader.Open(path, PdfDocumentOpenMode.Import);
        }
        catch (Exception ex) when (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"'{Path.GetFileName(path)}' parola korumalı; önce parolasını kaldırın.", ex);
        }
    }

    private static int Normalize(int degrees) => ((degrees % 360) + 360) % 360;
}
