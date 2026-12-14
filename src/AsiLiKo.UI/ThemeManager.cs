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

        var dictionaries = WpfApp.Current.Resources.MergedDictionaries;
        var colors = dictionaries.FirstOrDefault(d =>
            d.Source?.OriginalString.EndsWith("Styles/Colors.xaml", StringComparison.OrdinalIgnoreCase) == true);
        if (colors is null) return;

        // Açık tema sözlüğü kendi içinde tutarlı; değerlerini mevcut renk sözlüğünün üzerine yaz.
        // Controls.xaml'deki stiller ilk kullanıldıklarında oluşturulduğu için yeni renkleri alır.
        var light = new System.Windows.ResourceDictionary
        {
            Source = new Uri("/AsiLiKo;component/Styles/Colors.Light.xaml", UriKind.Relative)
        };
        foreach (var key in light.Keys.Cast<object>().ToList())
            colors[key] = light[key];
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
