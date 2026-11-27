using System.Windows;
using AsiLiKo.Contracts;
using AsiLiKo.Module.Filee.Views;

namespace AsiLiKo.Module.Filee;

public sealed class FileeModule : IAsilikoModule
{
    public string Id          => "filee";
    public string DisplayName => "Filee";
    public string Description => "Görsel, video, ses ve belge formatlarını hızlı ve toplu dönüştürme";
    public string Version     => "0.1.0";
    public string IconGlyph   => "\uE8B7"; // Segoe MDL2: File / Media format converter

    private bool _isRunning;
    public bool IsRunning => _isRunning;

    public Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        _isRunning = true;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        _isRunning = false;
        return Task.CompletedTask;
    }

    public UIElement? GetTrayMenuExtension() => null;
    public UIElement? GetPanelWidget() => null;
    public FrameworkElement? GetSettingsView() => new FileeView();

    public IEnumerable<HotkeyDescriptor> GetHotkeys() => [];

    public void Dispose()
    {
    }
}
