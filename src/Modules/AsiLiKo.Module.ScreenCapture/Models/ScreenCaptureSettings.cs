using System.IO;
using AsiLiKo.Module.ScreenCapture.Constants;

namespace AsiLiKo.Module.ScreenCapture.Models;

public sealed class ScreenCaptureSettings
{
    public bool IsEnabled { get; set; } = true;

    /// <summary>Bölge yakalama kısayolu (Varsayılan: Ctrl + Print Screen)</summary>
    public string RegionHotkey { get; set; } = ScreenCaptureConstants.DefaultRegionHotkey;

    /// <summary>Tüm ekranı yakalama kısayolu (Varsayılan: Print Screen)</summary>
    public string FullScreenHotkey { get; set; } = ScreenCaptureConstants.DefaultFullScreenHotkey;

    /// <summary>Aktif pencereyi yakalama kısayolu (Varsayılan: Alt + Print Screen)</summary>
    public string ActiveWindowHotkey { get; set; } = ScreenCaptureConstants.DefaultActiveWindowHotkey;

    /// <summary>Bölge seçerek metin tanıma kısayolu (Varsayılan: Shift + Print Screen)</summary>
    public string OcrHotkey { get; set; } = ScreenCaptureConstants.DefaultOcrHotkey;

    /// <summary>Çekilen görüntüyü otomatik panoya kopyala</summary>
    public bool CopyToClipboard { get; set; } = true;

    /// <summary>Çekilen görüntüyü otomatik klasöre kaydet</summary>
    public bool SaveToFile { get; set; } = true;

    /// <summary>Kayıt klasörü</summary>
    public string SaveDirectory { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");

    /// <summary>Deklaşör sesi çal</summary>
    public bool PlaySound { get; set; } = true;
}
