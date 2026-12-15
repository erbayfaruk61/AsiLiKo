namespace AsiLiKo.Module.ColorPicker.Models;

public sealed class ColorPickerSettings
{
    /// <summary>Seçiciyi açan kısayol (ör. "Win+Shift+C").</summary>
    public string Hotkey { get; set; } = "Win+Shift+C";

    /// <summary>Panoya kopyalanacak biçim: HEX, HEX_NOHASH, RGB, HSL.</summary>
    public string CopyFormat { get; set; } = "HEX";

    /// <summary>Son seçilen renkler (#RRGGBB, en yenisi başta).</summary>
    public List<string> History { get; set; } = [];

    public const int MaxHistory = 18;
}
