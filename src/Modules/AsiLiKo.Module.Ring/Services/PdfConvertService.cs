using System.IO;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace AsiLiKo.Module.Ring.Services;

public sealed class PdfConvertService
{
    public string MergePdfs(IReadOnlyList<string> pdfFiles, string? targetDirectory = null)
    {
        if (pdfFiles.Count == 0)
            throw new ArgumentException("Birleştirilecek PDF dosyası bulunamadı.", nameof(pdfFiles));

        string first = pdfFiles[0];
        string dir = ResolveTargetDirectory(first, targetDirectory);
        string baseName = pdfFiles.Count == 1
            ? $"{Path.GetFileNameWithoutExtension(first)}_birlesik"
            : "AsiLiKo_Birlesik";

        string outputPath = GetUniqueFilePath(dir, baseName, "pdf");

        using var outputDoc = new PdfDocument();
        foreach (string file in pdfFiles)
        {
            if (!File.Exists(file)) continue;
            using var inputDoc = PdfReader.Open(file, PdfDocumentOpenMode.Import);
            for (int i = 0; i < inputDoc.PageCount; i++)
            {
                outputDoc.AddPage(inputDoc.Pages[i]);
            }
        }

        if (outputDoc.PageCount == 0)
            throw new InvalidOperationException("Birleştirilecek geçerli PDF sayfası bulunamadı.");

        outputDoc.Save(outputPath);
        return outputPath;
    }

    public List<string> SplitPdf(string pdfFile, string? targetDirectory = null)
    {
        if (!File.Exists(pdfFile))
            throw new FileNotFoundException("PDF dosyası bulunamadı.", pdfFile);

        string dir = ResolveTargetDirectory(pdfFile, targetDirectory);
        string baseName = Path.GetFileNameWithoutExtension(pdfFile);
        string outputFolder = Path.Combine(dir, $"{baseName}_sayfalar");

        int counter = 1;
        while (Directory.Exists(outputFolder))
        {
            outputFolder = Path.Combine(dir, $"{baseName}_sayfalar_{counter++}");
        }
        Directory.CreateDirectory(outputFolder);

        var results = new List<string>();
        using var inputDoc = PdfReader.Open(pdfFile, PdfDocumentOpenMode.Import);
        for (int i = 0; i < inputDoc.PageCount; i++)
        {
            using var pageDoc = new PdfDocument();
            pageDoc.AddPage(inputDoc.Pages[i]);
            string pagePath = Path.Combine(outputFolder, $"{baseName}_sayfa_{i + 1}.pdf");
            pageDoc.Save(pagePath);
            results.Add(pagePath);
        }

        return results;
    }

    private static string ResolveTargetDirectory(string referenceFile, string? targetDirectory)
    {
        return !string.IsNullOrEmpty(targetDirectory) && Directory.Exists(targetDirectory)
            ? targetDirectory
            : Path.GetDirectoryName(referenceFile) ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
    }

    private static string GetUniqueFilePath(string dir, string baseName, string ext)
    {
        string path = Path.Combine(dir, $"{baseName}.{ext}");
        int counter = 1;
        while (File.Exists(path))
        {
            path = Path.Combine(dir, $"{baseName}_{counter++}.{ext}");
        }
        return path;
    }
}
