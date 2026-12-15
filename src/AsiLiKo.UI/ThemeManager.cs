using Microsoft.Win32;
using WpfApp = System.Windows.Application;

namespace AsiLiKo.UI;

/// <summary>
/// Koyu / Açık / Sistem temasını uygular. Renk sözlüğü uygulama açılırken, pencereler
/// oluşturulmadan değiştirilir; bu yüzden tema değişikliği yeniden başlatınca geçerli olur.
/// </summary>
public static class ThemeManager
{
    public const string Dark = "Dark";
    public const string Light = "Light";
    public const string SystemTheme = "System";

    /// <summary>"System" seçiliyse Windows'un uygulama temasına bakarak gerçek temayı döndürür.</summary>
    public static string Resolve(string? setting)
    {
        if (string.Equals(setting, Light, StringComparison.OrdinalIgnoreCase)) return Light;
        if (string.Equals(setting, SystemTheme, StringComparison.OrdinalIgnoreCase))
            return IsWindowsLightTheme() ? Light : Dark;
        return Dark;
    }

    /// <summary>Uygulama açılışında uygulanan (görünen) tema.</summary>
    public static string Applied { get; private set; } = Dark;

    public static void Apply(string? setting)
    {
        Applied = Resolve(setting);
        if (Applied != Light) return; // Colors.xaml zaten koyu tema

        // Açık tema sözlüğü kendi içinde tutarlı; değerlerini renk sözlüğünün üzerine yaz.
        // Controls.xaml de Colors.xaml'i ayrıca yüklüyor ve o kopya öncelikli; bu yüzden tüm kopyalara yaz.
        var light = new System.Windows.ResourceDictionary
        {
            Source = new Uri("/AsiLiKo;component/Styles/Colors.Light.xaml", UriKind.Relative)
        };
        var keys = light.Keys.Cast<object>().ToList();
        foreach (var colors in ColorDictionaries(WpfApp.Current.Resources))
            foreach (var key in keys)
                colors[key] = light[key];
    }

    private static IEnumerable<System.Windows.ResourceDictionary> ColorDictionaries(System.Windows.ResourceDictionary root)
    {
        foreach (var d in root.MergedDictionaries)
        {
            if (d.Source?.OriginalString.EndsWith("Colors.xaml", StringComparison.OrdinalIgnoreCase) == true) yield return d;
            foreach (var inner in ColorDictionaries(d)) yield return inner;
        }
    }

    private static bool IsWindowsLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 1;
        }
        catch
        {
            return false;
        }
    }
}
