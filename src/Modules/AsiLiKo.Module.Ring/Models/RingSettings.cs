namespace AsiLiKo.Module.Ring.Models;

public sealed class RingSettings
{
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Sürükleme esnasında basılacak tetikleme tuşu (Shift, Ctrl, Alt)
    /// </summary>
    public string TriggerKey { get; set; } = "Shift";

    /// <summary>
    /// Dönüştürme kalitesi (WebP ve JPG için 1-100)
    /// </summary>
    public int Quality { get; set; } = 85;

    /// <summary>
    /// PDF sayfaları görsele çevrilirken kullanılacak çözünürlük (DPI)
    /// </summary>
    public int PdfDpi { get; set; } = 150;

    /// <summary>
    /// Dönüştürülen dosyayı orijinal dosyanın yanına mı kaydetsin?
    /// </summary>
    public bool SaveNextToOriginal { get; set; } = true;

    /// <summary>
    /// Özel kayıt dizini (SaveNextToOriginal false ise kullanılır)
    /// </summary>
    public string CustomSaveDirectory { get; set; } = string.Empty;

    /// <summary>
    /// Dönüştürme tamamlandığında bildirim sesi çal
    /// </summary>
    public bool PlaySoundOnComplete { get; set; } = true;

    /// <summary>
    /// Ring'in açılmayacağı uygulamalar (virgülle ayrılmış .exe listesi)
    /// </summary>
    public string ExcludedProcesses { get; set; } = string.Empty;
}
