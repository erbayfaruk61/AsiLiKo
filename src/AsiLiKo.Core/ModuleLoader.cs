using System.Text.Json;
using AsiLiKo.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace AsiLiKo.Core;

/// <summary>
/// Modülleri yükler, başlatır ve durdurur. İzolasyon için AssemblyLoadContext kullanır.
/// </summary>
public sealed class ModuleLoader : IDisposable
{
    private readonly IServiceProvider _services;
    private readonly SettingsManager _settings;
    private readonly Dictionary<string, IAsilikoModule> _modules = new();
    private bool _disposed;

    public IReadOnlyDictionary<string, IAsilikoModule> Modules => _modules;
    public event Action<IAsilikoModule>? ModuleStarted;
    public event Action<IAsilikoModule>? ModuleStopped;
    public event Action<IAsilikoModule, Exception>? ModuleFailed;

    public ModuleLoader(IServiceProvider services, SettingsManager settings)
    {
        _services = services;
        _settings = settings;
    }

    /// <summary>Modülü kayıt eder (henüz başlatmaz).</summary>
    public void Register(IAsilikoModule module)
    {
        _modules[module.Id] = module;
    }

    /// <summary>Aktif olan tüm modülleri başlatır.</summary>
    public async Task StartEnabledAsync(CancellationToken ct = default)
    {
        var global = _settings.Global;
        foreach (var module in _modules.Values)
        {
            bool enabled = global.EnabledModuleIds.Contains(module.Id);
            if (!enabled) continue;
            await StartModuleAsync(module, ct);
        }
    }

    public async Task StartModuleAsync(IAsilikoModule module, CancellationToken ct = default)
    {
        try
        {
            await module.InitializeAsync(_services, ct);
            await module.StartAsync(ct);
            ModuleStarted?.Invoke(module);
        }
        catch (Exception ex)
        {
            ModuleFailed?.Invoke(module, ex);
        }
    }

    public async Task StopModuleAsync(IAsilikoModule module, CancellationToken ct = default)
    {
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

    public async Task StopAllAsync(CancellationToken ct = default)
    {
        foreach (var module in _modules.Values.Where(m => m.IsRunning))
            await StopModuleAsync(module, ct);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var m in _modules.Values)
        {
            try { m.Dispose(); } catch { /* izole et */ }
        }
        _modules.Clear();
    }
}
