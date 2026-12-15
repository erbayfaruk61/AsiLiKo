using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using AsiLiKo.Module.Ring.Models;
using ImageMagick;
using ImageMagick.Drawing;

namespace AsiLiKo.Module.Ring.Views;

/// <summary>
/// README için Ring görsellerini üretir: <c>AsiLiKo.exe --readme-shots &lt;klasör&gt;</c>.
/// Pencereler ekran dışında açılıp doğrudan PNG'ye çizilir; böylece görseller her sürümde aynı
/// biçimde ve tek komutla yenilenebilir.
/// </summary>
public static class ReadmeShots
{
    public static async Task RenderAllAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var settings = new RingSettings();

        string samplesDir = Path.Combine(Path.GetTempPath(), "AsiLiKo_readme");
        Directory.CreateDirectory(samplesDir);
        string samplePdf = Path.Combine(samplesDir, "Teklif_2026.pdf");
        await Task.Run(() => CreateSamplePdf(samplePdf, 8));
        string[] pdf = [samplePdf];
        string[] images = [Path.Combine(samplesDir, "tatil.jpg")];

        var ring = new DonutOverlayWindow(settings);
        await Shoot(ring, pdf, false, 2, null, Path.Combine(outDir, "ring-pdf.png"));
        await Shoot(ring, pdf, true, 3, null, Path.Combine(outDir, "ring-pdf-back.png"));
        await Shoot(ring, images, false, 1, null, Path.Combine(outDir, "ring-image.png"));
        await Shoot(ring, pdf, false, null, 0.68, Path.Combine(outDir, "ring-progress.png"));
        ring.Close();

        var editor = new PdfPageEditorWindow([samplePdf], settings, null)
        {
            Left = -6000, Top = -6000, Width = 1020, Height = 700,
            WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false
        };
        editor.Show();
        await editor.PreparePreviewAsync();
        Save(editor.Snapshot(), Path.Combine(outDir, "pdf-editor.png"));
        editor.Close();
    }

    private static async Task Shoot(DonutOverlayWindow ring, string[] files, bool back, int? highlight, double? progress, string path)
    {
        ring.PreparePreview(files, back, highlight, progress);
        await Task.Delay(350);
        Save(ring.Snapshot(), path);
        ring.Hide();
    }

    private static void Save(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    /// <summary>Metin satırları yerine gri çubuklardan oluşan, belgeye benzeyen örnek bir PDF.</summary>
    private static void CreateSamplePdf(string path, int pages)
    {
        string? font = new[] { @"C:\Windows\Fonts\segoeuib.ttf", @"C:\Windows\Fonts\arialbd.ttf" }.FirstOrDefault(File.Exists);
        MagickColor[] accents =
        [
            new("#5E6AD2"), new("#10B981"), new("#F59E0B"), new("#EF4444"),
            new("#06B6D4"), new("#8B5CF6"), new("#EC4899"), new("#64748B")
        ];

        using var collection = new MagickImageCollection();
        for (int p = 0; p < pages; p++)
        {
            const int w = 620, h = 877; // A4 oranı, 75 DPI
            var page = new MagickImage(MagickColors.White, w, h) { Density = new Density(75) };
            var accent = accents[p % accents.Length];
            var draw = new Drawables()
                .FillColor(accent).Rectangle(0, 0, w, 14)
                .FillColor(new MagickColor("#1F2937")).Rectangle(48, 56, 48 + 260 - p * 12, 78)
                .FillColor(new MagickColor("#9CA3AF")).Rectangle(48, 92, 230, 102);

            int y = 140;
            if (p % 3 == 1)
            {
                draw.FillColor(new MagickColor(accent.R, accent.G, accent.B, 60)).Rectangle(48, y, w - 48, y + 190);
                draw.FillColor(accent).Rectangle(48, y + 150, 140, y + 190).Rectangle(160, y + 110, 252, y + 190)
                    .Rectangle(272, y + 60, 364, y + 190).Rectangle(384, y + 90, 476, y + 190);
                y += 220;
            }
            var random = new Random(p * 7 + 3);
            while (y < h - 90)
            {
                int lines = random.Next(3, 6);
                for (int l = 0; l < lines && y < h - 90; l++, y += 18)
                {
                    int end = l == lines - 1 ? 48 + random.Next(160, 380) : w - 48 - random.Next(0, 30);
                    draw.FillColor(new MagickColor("#D1D5DB")).Rectangle(48, y, end, y + 8);
                }
                y += 22;
            }

            if (font is not null)
                draw.Font(font).FontPointSize(15).FillColor(new MagickColor("#6B7280"))
                    .TextAlignment(ImageMagick.TextAlignment.Center).Text(w / 2.0, h - 40, $"{p + 1}");
            draw.Draw(page);
            page.Format = MagickFormat.Pdf;
            collection.Add(page);
        }
        collection.Write(path);

        // Görsel halkası için örnek dosya adı yeterli; içerik okunmaz
        string jpg = Path.Combine(Path.GetDirectoryName(path)!, "tatil.jpg");
        if (!File.Exists(jpg))
        {
            using var img = new MagickImage(new MagickColor("#38BDF8"), 64, 64);
            img.Write(jpg, MagickFormat.Jpeg);
        }
    }
}
