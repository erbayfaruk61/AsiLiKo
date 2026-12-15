using System.Windows;
using AsiLiKo.Contracts;
using AsiLiKo.Core;
using AsiLiKo.Module.ColorPicker.Models;
using AsiLiKo.Module.ColorPicker.Services;
using AsiLiKo.Module.ColorPicker.Views;
using WpfColor = System.Windows.Media.Color;

namespace AsiLiKo.Module.ColorPicker;

public sealed class ColorPickerModule : IAsilikoModule
{
    public string Id          => "color-picker";
    public string DisplayName => "Renk Seçici";
    public string Description => "Ekrandaki herhangi bir pikselin rengini HEX, RGB veya HSL olarak kopyalar";
    public string LongDescription =>
        "Kısayola basınca ekranda büyüteçli bir damlalık açılır. Tıkladığınız noktanın rengi panoya kopyalanır; son seçtiğiniz renkler saklanır.";
    public IReadOnlyList<string> Highlights =>
    [
        "Win + Shift + C: damlalığı aç, tıkla ve rengi kopyala",
        "Büyüteç, ok tuşlarıyla piksel piksel kaydırma, tekerlekle yakınlaştırma",
        "HEX, RGB veya HSL biçiminde kopyalama; son 18 rengin geçmişi"
    ];
    public string Version     => "1.0.0";
    public string IconGlyph   => "\uEF3C"; // Segoe MDL2: Eyedropper
    public string AccentColor => "#FB923C";

    private ColorPickerSettings _settings = new();
    private SettingsManager? _settingsManager;
    private HotkeyManager? _hotkeyManager;
    private INotificationService? _notifier;
    private bool _isRunning;
    private bool _picking;

    public bool IsRunning => _isRunning;

    /// <summary>Bildirime tıklanınca modül sayfası açılsın.</summary>
    public event Action? OpenModuleRequested;

    /// <summary>Geçmiş değişince ayar ekranı yenilensin.</summary>
    public event Action? HistoryChanged;

    public Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        _settingsManager = (SettingsManager?)services.GetService(typeof(SettingsManager));
        _hotkeyManager = (HotkeyManager?)services.GetService(typeof(HotkeyManager));
        _notifier = (INotificationService?)services.GetService(typeof(INotificationService));
        _settings = _settingsManager?.LoadModuleSettings<ColorPickerSettings>(Id) ?? new ColorPickerSettings();
        if (_hotkeyManager is not null) _hotkeyManager.RegistrationFailed += OnHotkeyFailed;
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken ct = default) { _isRunning = true; return Task.CompletedTask; }
    public Task StopAsync(CancellationToken ct = default) { _isRunning = false; return Task.CompletedTask; }

    public UIElement? GetTrayMenuExtension() => null;
    public UIElement? GetPanelWidget() => null;

    public FrameworkElement? GetSettingsView() => new ColorPickerSettingsControl(this, _settings, SaveSettings);

    private void SaveSettings()
    {
        _settingsManager?.SaveModuleSettings(Id, _settings);
        if (_isRunning) _hotkeyManager?.RegisterFor(Id, GetHotkeys());
    }

    public IEnumerable<HotkeyDescriptor> GetHotkeys()
    {
        var (mods, key) = HotkeyParser.Parse(_settings.Hotkey, ModifierKeys.Win | ModifierKeys.Shift, Key.C);
        return [new HotkeyDescriptor("color-picker.pick", "Ekrandan renk seç", mods, key, StartPicking)];
    }

    /// <summary>Ayar ekranındaki seçeneklerle aynı sıra.</summary>
    internal static readonly string[] HotkeyChoices = ["Win+Shift+C", "Ctrl+Shift+C", "Ctrl+Alt+C", "Ctrl+Shift+X", "Win+Shift+X"];
    private readonly HashSet<string> _triedHotkeys = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Kısayol başka bir programda kullanılıyorsa sıradaki boş seçeneğe geç ve kullanıcıya söyle.</summary>
    private void OnHotkeyFailed(HotkeyDescriptor d)
    {
        if (d.Id != "color-picker.pick" || !_isRunning) return;
        _triedHotkeys.Add(_settings.Hotkey);
        string? next = HotkeyChoices.FirstOrDefault(h => !_triedHotkeys.Contains(h));
        if (next is null) return; // hepsi doluysa uygulamanın genel uyarısı yeterli

        string old = _settings.Hotkey;
        _settings.Hotkey = next;
        _settingsManager?.SaveModuleSettings(Id, _settings);
        // RegisterFor bu olayı kendi içinde tetikliyor; yeniden kaydı sonraya bırak
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            _hotkeyManager?.RegisterFor(Id, GetHotkeys());
            _notifier?.ShowInfo("Renk Seçici", $"{old.Replace("+", " + ")} başka bir programda kullanılıyor. Kısayol {next.Replace("+", " + ")} olarak değiştirildi.", 6000);
        });
    }

    /// <summary>Damlalığı açar; seçilen rengi kopyalar ve geçmişe ekler.</summary>
    public void StartPicking()
    {
        Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            if (_picking) return;
            _picking = true;
            try
            {
                var overlay = new ColorPickerOverlay();
                if (overlay.ShowDialog() == true && overlay.PickedColor is WpfColor color)
                    OnPicked(color);
            }
            catch (Exception ex)
            {
                _notifier?.ShowError("Renk Seçici", ex.Message);
            }
            finally
            {
                _picking = false;
            }
        });
    }

    private void OnPicked(WpfColor color)
    {
        string text = ColorFormats.Format(color, _settings.CopyFormat);
        CopyText(text);

        string hex = ColorFormats.Hex(color);
        _settings.History.Remove(hex);
        _settings.History.Insert(0, hex);
        if (_settings.History.Count > ColorPickerSettings.MaxHistory)
            _settings.History.RemoveRange(ColorPickerSettings.MaxHistory, _settings.History.Count - ColorPickerSettings.MaxHistory);
        _settingsManager?.SaveModuleSettings(Id, _settings);
        HistoryChanged?.Invoke();

        _notifier?.ShowClickableInfo($"{text} kopyalandı",
            $"HEX {hex}   ·   RGB {color.R}, {color.G}, {color.B}   ·   {ColorFormats.Hsl(color)}\nRenk Seçici'yi açmak için tıklayın.",
            () => OpenModuleRequested?.Invoke());
    }

    internal static void CopyText(string text)
    {
        for (int i = 0; i < 5; i++)
        {
            try { Clipboard.SetText(text); return; }
            catch { Thread.Sleep(60); } // pano başka bir uygulamada açıksa kısa süre bekle
        }
    }

    public IEnumerable<ShortcutInfo> GetShortcutHelp()
    {
        var (mods, key) = HotkeyParser.Parse(_settings.Hotkey, ModifierKeys.Win | ModifierKeys.Shift, Key.C);
        return
        [
            new ShortcutInfo(HotkeyText.Format(mods, key), "Damlalığı aç; tıklanan rengi kopyala"),
            new ShortcutInfo("Damlalık açıkken ok tuşları", "1 piksel kaydır (Shift ile 10)"),
            new ShortcutInfo("Damlalık açıkken tekerlek", "Yakınlaştır / uzaklaştır"),
        ];
    }

    public void Dispose()
    {
        if (_hotkeyManager is not null) _hotkeyManager.RegistrationFailed -= OnHotkeyFailed;
    }
}

/// <summary>"Win+Shift+C" gibi bir metni kısayola çevirir.</summary>
internal static class HotkeyParser
{
    public static (ModifierKeys, Key) Parse(string? text, ModifierKeys fallbackMods, Key fallbackKey)
    {
        if (string.IsNullOrWhiteSpace(text)) return (fallbackMods, fallbackKey);
        var mods = ModifierKeys.None;
        var key = Key.None;
        foreach (var part in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL" or "CONTROL": mods |= ModifierKeys.Control; break;
                case "ALT": mods |= ModifierKeys.Alt; break;
                case "SHIFT": mods |= ModifierKeys.Shift; break;
                case "WIN" or "WINDOWS": mods |= ModifierKeys.Win; break;
                default:
                    if (Enum.TryParse<Key>(part, true, out var k)) key = k;
                    break;
            }
        }
        return key == Key.None ? (fallbackMods, fallbackKey) : (mods, key);
    }
}
