using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Media.Imaging;
using WinRtBitmapDecoder = Windows.Graphics.Imaging.BitmapDecoder;
using WpfBitmapFrame = System.Windows.Media.Imaging.BitmapFrame;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace AsiLiKo.Module.ScreenCapture.Services;

/// <summary>
/// Windows.Media.Ocr tabanlı yerel ve harici bağımlılıksız OCR servisi.
/// </summary>
public static class OcrService
{
    public static bool IsOcrSupported => OcrEngine.AvailableRecognizerLanguages.Count > 0;

    public static async Task<string> ExtractTextAsync(Bitmap bitmap)
    {
        if (bitmap == null || !IsOcrSupported)
            return string.Empty;

        using var ms = new MemoryStream();
        bitmap.Save(ms, ImageFormat.Bmp);
        byte[] bytes = ms.ToArray();

        using var inMemoryStream = new InMemoryRandomAccessStream();
        using (var dataWriter = new DataWriter(inMemoryStream))
        {
            dataWriter.WriteBytes(bytes);
            await dataWriter.StoreAsync();
            await dataWriter.FlushAsync();
            dataWriter.DetachStream();
        }

        inMemoryStream.Seek(0);

        var decoder = await WinRtBitmapDecoder.CreateAsync(inMemoryStream);
        using var softwareBitmap = await decoder.GetSoftwareBitmapAsync();

        var engine = OcrEngine.TryCreateFromUserProfileLanguages()
                     ?? OcrEngine.TryCreateFromLanguage(OcrEngine.AvailableRecognizerLanguages[0]);

        if (engine == null)
            return string.Empty;

        var ocrResult = await engine.RecognizeAsync(softwareBitmap);
        return ocrResult is null ? string.Empty : Layout(ocrResult);
    }

    public static async Task<string> ExtractTextAsync(BitmapSource bitmapSource)
    {
        if (bitmapSource == null || !IsOcrSupported)
            return string.Empty;

        using var ms = new MemoryStream();
        var encoder = new BmpBitmapEncoder();
        encoder.Frames.Add(WpfBitmapFrame.Create(bitmapSource));
        encoder.Save(ms);
        byte[] bytes = ms.ToArray();

        using var inMemoryStream = new InMemoryRandomAccessStream();
        using (var dataWriter = new DataWriter(inMemoryStream))
        {
            dataWriter.WriteBytes(bytes);
            await dataWriter.StoreAsync();
            await dataWriter.FlushAsync();
            dataWriter.DetachStream();
        }

        inMemoryStream.Seek(0);

        var decoder = await WinRtBitmapDecoder.CreateAsync(inMemoryStream);
        using var softwareBitmap = await decoder.GetSoftwareBitmapAsync();

        var engine = OcrEngine.TryCreateFromUserProfileLanguages()
                     ?? OcrEngine.TryCreateFromLanguage(OcrEngine.AvailableRecognizerLanguages[0]);

        if (engine == null)
            return string.Empty;

        var ocrResult = await engine.RecognizeAsync(softwareBitmap);
        return ocrResult is null ? string.Empty : Layout(ocrResult);
    }

    /// <summary>
    /// OcrResult.Text bütün satırları tek satıra birleştirir. Görüntüdeki düzeni satır ve sözcük
    /// kutularından yeniden kurar: satır sonları, boş satırlar, girintiler ve sütun aralıkları.
    /// </summary>
    private static string Layout(OcrResult result)
    {
        var lines = result.Lines.Where(l => l.Words.Count > 0).Select(l => (
            l.Text,
            Left: l.Words.Min(w => w.BoundingRect.Left),
            Right: l.Words.Max(w => w.BoundingRect.Right),
            Top: l.Words.Min(w => w.BoundingRect.Top),
            Bottom: l.Words.Max(w => w.BoundingRect.Bottom))).ToList();
        if (lines.Count == 0) return string.Empty;

        var heights = lines.Select(l => l.Bottom - l.Top).Order().ToList();
        double height = Math.Max(1, heights[heights.Count / 2]);
        double charWidth = Math.Max(1, lines.Sum(l => l.Right - l.Left) / lines.Sum(l => Math.Max(1, l.Text.Length)));
        double margin = lines.Min(l => l.Left);

        // Aynı hizadaki parçalar (tablo, iki sütun) tek satırda toplanır
        var rows = new List<List<(string Text, double Left, double Right, double Top, double Bottom)>>();
        foreach (var line in lines.OrderBy(l => l.Top + l.Bottom))
        {
            var row = rows.LastOrDefault();
            if (row is not null && Math.Abs((line.Top + line.Bottom) - (row[0].Top + row[0].Bottom)) < height)
                row.Add(line);
            else
                rows.Add([line]);
        }

        var text = new System.Text.StringBuilder();
        double previousBottom = double.NaN;
        foreach (var row in rows)
        {
            if (!double.IsNaN(previousBottom))
            {
                text.Append(Environment.NewLine);
                double gap = row.Min(l => l.Top) - previousBottom;
                if (gap > height * 1.2) // paragraf arası
                    for (int i = 0; i < Math.Clamp((int)Math.Round(gap / (height * 2)), 1, 3); i++)
                        text.Append(Environment.NewLine);
            }

            double cursor = margin;
            bool first = true;
            foreach (var part in row.OrderBy(l => l.Left))
            {
                int spaces = (int)Math.Round((part.Left - cursor) / charWidth);
                // Bir karakterlik kayma girinti değildir
                text.Append(' ', first ? (spaces >= 2 ? spaces : 0) : Math.Max(1, spaces));
                text.Append(part.Text);
                cursor = part.Right;
                first = false;
            }
            previousBottom = row.Max(l => l.Bottom);
        }
        return text.ToString();
    }
}
