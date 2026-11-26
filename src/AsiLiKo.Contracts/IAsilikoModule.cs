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
}
