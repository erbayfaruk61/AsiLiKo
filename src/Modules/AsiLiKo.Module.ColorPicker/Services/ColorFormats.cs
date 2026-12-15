using System.Globalization;
using System.Windows.Media;

namespace AsiLiKo.Module.ColorPicker.Services;

/// <summary>Renk değerlerini yaygın metin biçimlerine çevirir.</summary>
public static class ColorFormats
{
    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    public static string Rgb(Color c) => $"rgb({c.R}, {c.G}, {c.B})";

    public static string Hsl(Color c)
    {
        var (h, s, l) = ToHsl(c);
        return $"hsl({h:0}, {s:0}%, {l:0}%)";
    }

    public static string Format(Color c, string format) => format switch
    {
        "HEX_NOHASH" => Hex(c)[1..],
        "RGB" => Rgb(c),
        "HSL" => Hsl(c),
        _ => Hex(c)
    };

    public static (double H, double S, double L) ToHsl(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2, h = 0, s = 0;
        double d = max - min;
        if (d > 1e-9)
        {
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h *= 60;
        }
        return (h, s * 100, l * 100);
    }

    public static bool TryParseHex(string? text, out Color color)
    {
        color = Colors.Transparent;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string t = text.Trim().TrimStart('#');
        if (t.Length != 6 || !int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v)) return false;
        color = Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }

    /// <summary>Renk üzerinde okunaklı yazı rengi (siyah veya beyaz).</summary>
    public static Color Contrast(Color c) =>
        (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) > 150 ? Colors.Black : Colors.White;
}
