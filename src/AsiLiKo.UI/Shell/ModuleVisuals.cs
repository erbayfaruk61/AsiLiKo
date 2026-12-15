using AsiLiKo.Contracts;
using WpfBrush = System.Windows.Media.SolidColorBrush;
using WpfColor = System.Windows.Media.Color;
using WpfColorConverter = System.Windows.Media.ColorConverter;

namespace AsiLiKo.UI.Shell;

/// <summary>Modül simgesinin rengi ve arka planı; her ekran buradan alır, böylece hepsi aynı görünür.</summary>
internal static class ModuleVisuals
{
    public static WpfBrush IconBrush(IAsilikoModule m) => Frozen(ColorOf(m), 0xFF);
    public static WpfBrush BackgroundBrush(IAsilikoModule m) => Frozen(ColorOf(m), 0x28);

    private static WpfColor ColorOf(IAsilikoModule m)
    {
        try { return (WpfColor)WpfColorConverter.ConvertFromString(m.AccentColor); }
        catch { return WpfColor.FromRgb(0x5E, 0x6A, 0xD2); }
    }

    private static WpfBrush Frozen(WpfColor c, byte alpha)
    {
        var b = new WpfBrush(WpfColor.FromArgb(alpha, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }
}
