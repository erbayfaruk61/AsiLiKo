using System.Windows;

namespace AsiLiKo.Contracts;

/// <summary>
/// Her AsiLiKo modülünün uygulaması gereken temel kontrakt.
/// Modüller bu arayüzü implement ederek uygulamaya entegre olur.
/// </summary>
public interface IAsilikoModule : IDisposable
{
    // ── Kimlik ──────────────────────────────────────────────────────────────
    string Id { get; }
    string DisplayName { get; }
    string Description { get; }
    string Version { get; }
    string IconGlyph { get; }  // Segoe MDL2 Assets glyph kodu

    /// <summary>Kurulum sihirbazında gösterilen, modülün ne işe yaradığını anlatan paragraf.</summary>
    string LongDescription => Description;

    /// <summary>Kurulum sihirbazında madde madde gösterilen öne çıkan özellikler ve kısayollar.</summary>
    IReadOnlyList<string> Highlights => [];

    /// <summary>Modülün simge rengi (#RRGGBB). Tüm ekranlarda aynı simge ve renk kullanılır.</summary>
    string AccentColor => "#5E6AD2";

    // ── Durum ───────────────────────────────────────────────────────────────
    bool IsRunning { get; }

    // ── Yaşam Döngüsü ───────────────────────────────────────────────────────
    Task InitializeAsync(IServiceProvider services, CancellationToken ct = default);
    Task StartAsync(CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);

    // ── UI Katkısı (Opsiyonel) ──────────────────────────────────────────────
    UIElement? GetPanelWidget();         // Ana panelde gösterilecek kart
    FrameworkElement? GetSettingsView(); // Ayarlar ekranında modüle ait sekme
    IEnumerable<HotkeyDescriptor> GetHotkeys(); // İstenen global kısayollar

    /// <summary>
    /// "Klavye Kısayolları" ekranında gösterilecek satırlar. Varsayılan olarak global
    /// kısayollardan üretilir; fare hareketiyle çalışan modüller bunu kendileri doldurur.
    /// </summary>
    IEnumerable<ShortcutInfo> GetShortcutHelp()
        => GetHotkeys().Select(h => new ShortcutInfo(HotkeyText.Format(h.Modifiers, h.Key), h.Description));
}
