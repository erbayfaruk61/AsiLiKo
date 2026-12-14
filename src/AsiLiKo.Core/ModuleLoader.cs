using AsiLiKo.Contracts;

namespace AsiLiKo.Core;

/// <summary>
/// Modülleri kaydeder, bir kez başlangıç kurulumunu yapar, başlatır ve durdurur.
/// Modüllerin global kısayolları da modül çalıştığı sürece kayıtlı tutulur.
/// </summary>
public sealed class ModuleLoader : IDisposable
{
    private readonly IServiceProvider _services;
    private readonly SettingsManager _settings;
    private readonly HotkeyManager _hotkeys;
    private readonly Dictionary<string, IAsilikoModule> _modules = new();
    private readonly HashSet<string> _initialized = new();
    private bool _disposed;

    public IReadOnlyDictionary<string, IAsilikoModule> Modules => _modules;
    public event Action<IAsilikoModule>? ModuleStarted;
    public event Action<IAsilikoModule>? ModuleStopped;
    public event Action<IAsilikoModule, Exception>? ModuleFailed;

    public ModuleLoader(IServiceProvider services, SettingsManager settings, HotkeyManager hotkeys)
    {
        _services = services;
        _settings = settings;
        _hotkeys = hotkeys;
    }

    /// <summary>Modülü kayıt eder (henüz başlatmaz).</summary>
    public void Register(IAsilikoModule module)
    {
        _modules[module.Id] = module;
    }

    /// <summary>
    /// Kayıtlı tüm modüllerin başlangıç kurulumunu yapar. Kapalı modüllerin de
    /// ayar ekranları gösterilebilsin diye kurulum, başlatmadan bağımsızdır.
    /// </summary>
    public async Task InitializeAllAsync(CancellationToken ct = default)
    {
        foreach (var module in _modules.Values)
            await EnsureInitializedAsync(module, ct);
    }

    private async Task<bool> EnsureInitializedAsync(IAsilikoModule module, CancellationToken ct)
    {
        if (_initialized.Contains(module.Id)) return true;
        try
        {
            await module.InitializeAsync(_services, ct);
            _initialized.Add(module.Id);
            return true;
        }
        catch (Exception ex)
        {
            ModuleFailed?.Invoke(module, ex);
            return false;
        }
    }

    /// <summary>Ayarlarda etkin olan ve henüz çalışmayan tüm modülleri başlatır.</summary>
    public async Task StartEnabledAsync(CancellationToken ct = default)
    {
        var enabledIds = _settings.Global.EnabledModuleIds;
        foreach (var module in _modules.Values)
        {
            if (!enabledIds.Contains(module.Id)) continue;
            await StartModuleAsync(module, ct);
        }
    }

    /// <summary>
    /// Çalışan modülleri ayarlardaki etkin listeyle eşitler: kapatılanları durdurur,
    /// açılanları başlatır (ör. ilk kurulum sihirbazından sonra).
    /// </summary>
    public async Task ApplyEnabledStateAsync(CancellationToken ct = default)
    {
        var enabledIds = _settings.Global.EnabledModuleIds;
        foreach (var module in _modules.Values.ToList())
        {
            if (enabledIds.Contains(module.Id))
                await StartModuleAsync(module, ct);
            else
                await StopModuleAsync(module, ct);
        }
    }

    public async Task StartModuleAsync(IAsilikoModule module, CancellationToken ct = default)
    {
        if (!await EnsureInitializedAsync(module, ct)) return;
        if (module.IsRunning) return;

        try
        {
            await module.StartAsync(ct);
            _hotkeys.RegisterFor(module.Id, module.GetHotkeys());
            ModuleStarted?.Invoke(module);
        }
        catch (Exception ex)
        {
            ModuleFailed?.Invoke(module, ex);
        }
    }

    public async Task StopModuleAsync(IAsilikoModule module, CancellationToken ct = default)
    {
        _hotkeys.UnregisterFor(module.Id);
        if (!module.IsRunning) return;

        try
        {
            await module.StopAsync(ct);
            ModuleStopped?.Invoke(module);
        }
        catch (Exception ex)
        {
            ModuleFailed?.Invoke(module, ex);
        }
    }

    /// <summary>
    /// Çalışan bir modülün kısayollarını yeniden kaydeder (ör. kullanıcı kısayolu değiştirdiğinde).
    /// </summary>
    public void RefreshHotkeys(string moduleId)
    {
        if (_modules.TryGetValue(moduleId, out var module) && module.IsRunning)
            _hotkeys.RegisterFor(module.Id, module.GetHotkeys());
    }

    public async Task StopAllAsync(CancellationToken ct = default)
    {
        foreach (var module in _modules.Values.ToList())
            await StopModuleAsync(module, ct);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var m in _modules.Values)
        {
            _hotkeys.UnregisterFor(m.Id);
            try { m.Dispose(); } catch { /* izole et */ }
        }
        _modules.Clear();
    }
}
