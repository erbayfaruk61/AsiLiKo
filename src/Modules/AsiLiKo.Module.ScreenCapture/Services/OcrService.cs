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
        return ocrResult?.Text ?? string.Empty;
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
        return ocrResult?.Text ?? string.Empty;
    }
}
