using System.Windows;
using AsiLiKo.Contracts;
using AsiLiKo.Core;
using AsiLiKo.Module.BatteryMonitor;
using AsiLiKo.UI.Services;
using AsiLiKo.UI.Shell;
using AsiLiKo.UI.Setup;
using Microsoft.Extensions.DependencyInjection;

namespace AsiLiKo.UI;

public partial class App : System.Windows.Application
{
    private Mutex? _mutex;
    private ServiceProvider? _services;
    private MainShellWindow? _shell;
    private TrayIconManager? _tray;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // ── Tek örnek ──────────────────────────────────────────────────────────────
        _mutex = new Mutex(true, "AsiLiKo_SingleInstance", out bool created);
        if (!created) { Shutdown(); return; }

        // ── DI Container ───────────────────────────────────────────────────────────
        var sc = new ServiceCollection();
        sc.AddSingleton<SettingsManager>();
        sc.AddSingleton<ModuleLoader>();
        sc.AddSingleton<HotkeyManager>();
        sc.AddSingleton<UpdateService>();
        sc.AddSingleton<MainShellWindow>();
        sc.AddSingleton<TrayIconManager>();
        sc.AddSingleton<SetupWizardWindow>();
        sc.AddSingleton<INotificationService, TrayNotificationService>();

        _services = sc.BuildServiceProvider();

        var settings = _services.GetRequiredService<SettingsManager>();
        var loader   = _services.GetRequiredService<ModuleLoader>();
        var update   = _services.GetRequiredService<UpdateService>();
        _shell       = _services.GetRequiredService<MainShellWindow>();
        _tray        = _services.GetRequiredService<TrayIconManager>();

        // ── Modülleri kaydet ───────────────────────────────────────────────────────
        var batteryModule = new BatteryMonitorModule();
        loader.Register(batteryModule);
        await batteryModule.InitializeAsync(_services);

        // ── Güncelleme servisi başlat ──────────────────────────────────────────────
        update.UpdateAvailable += info =>
        {
            Dispatcher.Invoke(() => _shell.ShowUpdateBanner(info));
        };
        update.Start();

        // ── Tray ikonu kur ─────────────────────────────────────────────────────────
        _tray.OpenRequested    += () => Dispatcher.Invoke(() => _shell.ToggleOpen());
        _tray.SettingsRequested += () => Dispatcher.Invoke(() => _shell.OpenSettings());
        _tray.ExitRequested    += () => Dispatcher.Invoke(() => ExitApp());
        _tray.Initialize();

        // ── İlk çalıştırma sihirbazı ──────────────────────────────────────────────
        if (settings.Global.FirstRun)
        {
            var wizard = _services.GetRequiredService<SetupWizardWindow>();
            wizard.ShowDialog();
        }

        // ── Modülleri başlat ───────────────────────────────────────────────────────
        await loader.StartEnabledAsync();

        // ── Ana paneli göster ─────────────────────────────────────────────────────
        if (!settings.Global.FirstRun)
            _shell.Show();
    }

    private void ExitApp()
    {
        _tray?.Dispose();
        _ = _services?.GetRequiredService<ModuleLoader>().StopAllAsync();
        _mutex?.ReleaseMutex();
        _mutex?.Dispose();
        _services?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        base.OnExit(e);
    }
}
