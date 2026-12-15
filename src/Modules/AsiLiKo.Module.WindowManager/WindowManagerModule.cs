using System.Windows;
using AsiLiKo.Contracts;
using AsiLiKo.Core;
using AsiLiKo.Module.WindowManager.Constants;
using AsiLiKo.Module.WindowManager.Models;
using AsiLiKo.Module.WindowManager.Services;
using AsiLiKo.Module.WindowManager.Views;

namespace AsiLiKo.Module.WindowManager;

/// <summary>
/// Gelişmiş Pencere Yönetimi Modülü (AltSnap tarzı).
/// IAsilikoModule kontratını implement eder.
/// </summary>
public sealed class WindowManagerModule : IAsilikoModule
{
    public string Id          => WindowManagerConstants.ModuleId;
    public string DisplayName => "Pencere Yöneticisi";
    public string Description => "Alt + sürükle ile pencere boyutlandırma, saydamlık ve en üste sabitleme";
    public string LongDescription =>
        "Pencerelerin kenarını aramadan, bir tuşa basılı tutup fareyle boyutlandırmanızı ve yönetmenizi sağlar.";
    public IReadOnlyList<string> Highlights =>
    [
        "Alt + Sol Tık ile sürükle: pencereyi en yakın köşeden boyutlandırır",
        "Alt + Fare Tekerleği: pencere saydamlığı (ayarlardan açılır)",
        "Alt + Orta Tık: pencereyi her zaman üstte sabitler (ayarlardan açılır)",
        "İstediğiniz uygulamalarda devre dışı bırakılabilir"
    ];
    public string Version     => "1.0.0";
    public string IconGlyph   => "\uE737"; // Segoe MDL2: Window
    public string AccentColor => "#818CF8";

    private WindowHookService? _hookService;
    private WindowManagerSettings _settings = new();
    private INotificationService? _notifier;
    private SettingsManager? _settingsManager;

    public bool IsRunning => _hookService is not null;

    public Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        _settingsManager = (SettingsManager?)services.GetService(typeof(SettingsManager));
        _settings = _settingsManager?.LoadModuleSettings<WindowManagerSettings>(Id) ?? new WindowManagerSettings();
        _notifier = (INotificationService?)services.GetService(typeof(INotificationService));
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        if (_hookService is not null) return Task.CompletedTask;
        _hookService = new WindowHookService(_settings);
        _hookService.AlwaysOnTopToggled += OnAlwaysOnTopToggled;
        _hookService.Start();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        if (_hookService is not null)
        {
            _hookService.AlwaysOnTopToggled -= OnAlwaysOnTopToggled;
            _hookService.Dispose();
            _hookService = null;
        }
        return Task.CompletedTask;
    }

    private void OnAlwaysOnTopToggled(nint hwnd, bool isTopmost)
    {
        // Kanca kendi iş parçacığında çalışıyor; bildirimi arayüz iş parçacığında göster
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => _notifier?.ShowInfo(
            "Pencere Sabitleme",
            isTopmost ? "Pencere en üste sabitlendi." : "Pencere sabitlemesi kaldırıldı."));
    }

    public UIElement? GetPanelWidget() => null;

    public FrameworkElement? GetSettingsView()
    {
        // Ayarlar daha önce hiç kaydedilmiyordu; uygulama yeniden açılınca sıfırlanıyordu
        return new WindowManagerSettingsControl(_settings, () => _settingsManager?.SaveModuleSettings(Id, _settings));
    }

    public IEnumerable<HotkeyDescriptor> GetHotkeys() => [];

    public IEnumerable<ShortcutInfo> GetShortcutHelp()
    {
        string mod = _settings.ModifierKey switch
        {
            ModifierKeyChoice.Ctrl => "Ctrl",
            ModifierKeyChoice.Win => "Win",
            _ => "Alt"
        };

        if (_settings.EnableResize)
            yield return new ShortcutInfo($"{mod} + Sol Tık ile sürükle", "Pencereyi en yakın köşeden boyutlandır");
        if (_settings.EnableOpacityScroll)
            yield return new ShortcutInfo($"{mod} + Fare Tekerleği", "Pencere saydamlığını değiştir");
        if (_settings.MiddleClickAction == MiddleClickAction.ToggleAlwaysOnTop)
            yield return new ShortcutInfo($"{mod} + Orta Tık", "Pencereyi her zaman üstte sabitle / bırak");
    }

    public void Dispose()
    {
        StopAsync().GetAwaiter().GetResult();
    }
}
