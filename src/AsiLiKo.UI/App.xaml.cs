using System.Diagnostics;
using System.IO;
using System.Windows;
using AsiLiKo.Contracts;
using AsiLiKo.Core;
using AsiLiKo.Module.BatteryMonitor;
using AsiLiKo.Module.WindowManager;
using AsiLiKo.Module.ScreenCapture;
using AsiLiKo.Module.SystemMonitor;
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
    private bool _isPaused;

    public static void Log(string msg)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AsiLiKo");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "startup.log"), $"[{DateTime.Now:HH:mm:ss.fff}] {msg}\n");
        }
        catch { }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Log("OnStartup başladı.");

        // ── Hata Yakalayıcı ────────────────────────────────────────────────────────
        AppDomain.CurrentDomain.ProcessExit += (s, ev) =>
        {
            Log($"PROCESS EXIT TETİKLENDİ! Environment.StackTrace:\n{Environment.StackTrace}");
        };
        DispatcherUnhandledException += (s, args) =>
        {
            Log($"DispatcherUnhandledException: {args.Exception.Message}\n{args.Exception.StackTrace}");
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (s, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                Log($"UnhandledException: {ex.Message}\n{ex.StackTrace}");
        };

        // ── Tek örnek ──────────────────────────────────────────────────────────────
        Log("Mutex kontrolü...");
        try
        {
            _mutex = new Mutex(true, "Local\\AsiLiKo_SingleInstance_App", out bool created);
            if (!created)
            {
                Log("Mutex alınamadı! Başka örnek çalışıyor.");
                Shutdown();
                return;
            }
            Log("Mutex başarıyla alındı.");
        }
        catch (Exception ex)
        {
            Log($"Mutex HATA: {ex.Message}");
        }

        // ── DI Container ───────────────────────────────────────────────────────────
        Log("DI kuruluyor...");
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
        Log("DI kuruldu.");

        var settings = _services.GetRequiredService<SettingsManager>();
        var loader   = _services.GetRequiredService<ModuleLoader>();
        var update   = _services.GetRequiredService<UpdateService>();
        var hotkeys  = _services.GetRequiredService<HotkeyManager>();
        _shell       = _services.GetRequiredService<MainShellWindow>();
        _tray        = _services.GetRequiredService<TrayIconManager>();
        Log("Servisler çözümlendi.");

        // ── Modülleri kaydet ───────────────────────────────────────────────────────
        Log("BatteryModule kaydediliyor...");
        var batteryModule = new BatteryMonitorModule();
        batteryModule.OpenModuleRequested += () => Dispatcher.Invoke(() =>
        {
            if (!_shell.IsVisible) _shell.ToggleOpen();
            _shell.NavigateToModule(batteryModule.Id);
        });
        loader.Register(batteryModule);
        batteryModule.InitializeAsync(_services).GetAwaiter().GetResult();
        Log("BatteryModule kaydedildi.");

        Log("WindowManagerModule kaydediliyor...");
        var windowManagerModule = new WindowManagerModule();
        loader.Register(windowManagerModule);
        windowManagerModule.InitializeAsync(_services).GetAwaiter().GetResult();
        Log("WindowManagerModule kaydedildi.");

        Log("ScreenCaptureModule kaydediliyor...");
        var screenCaptureModule = new ScreenCaptureModule();
        loader.Register(screenCaptureModule);
        screenCaptureModule.InitializeAsync(_services).GetAwaiter().GetResult();
        Log("ScreenCaptureModule kaydedildi.");

        Log("SystemMonitorModule kaydediliyor...");
        var systemMonitorModule = new SystemMonitorModule();
        systemMonitorModule.OpenModuleRequested += () => Dispatcher.Invoke(() =>
        {
            if (!_shell.IsVisible) _shell.ToggleOpen();
            _shell.NavigateToModule(systemMonitorModule.Id);
        });
        loader.Register(systemMonitorModule);
        systemMonitorModule.InitializeAsync(_services).GetAwaiter().GetResult();
        Log("SystemMonitorModule kaydedildi.");

        Log("FileeModule kaydediliyor...");
        var fileeModule = new AsiLiKo.Module.Filee.FileeModule();
        loader.Register(fileeModule);
        fileeModule.InitializeAsync(_services).GetAwaiter().GetResult();
        Log("FileeModule kaydedildi.");

        // ── Güncelleme servisi başlat ──────────────────────────────────────────────
        update.UpdateAvailable += info =>
        {
            Dispatcher.Invoke(() => _shell.ShowUpdateBanner(info));
        };
        update.Start();
        Log("Update servisi başlatıldı.");

        // ── Tray ikonu kur ─────────────────────────────────────────────────────────
        Log("TrayIcon kuruluyor...");
        _tray.OpenRequested    += () => Dispatcher.Invoke(() => _shell.ToggleOpen());
        _tray.OpenScreenshotsFolderRequested += () => Dispatcher.Invoke(() =>
        {
            try
            {
                var screenSettings = settings.LoadModuleSettings<AsiLiKo.Module.ScreenCapture.Models.ScreenCaptureSettings>("screen-capture");
                string dir = !string.IsNullOrWhiteSpace(screenSettings.SaveDirectory)
                    ? screenSettings.SaveDirectory
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");

                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo
                {
                    FileName = dir,
                    UseShellExecute = true
                });
            }
            catch { }
        });
        _tray.SettingsRequested += () => Dispatcher.Invoke(() =>
        {
            if (!_shell.IsVisible) _shell.ToggleOpen();
            _shell.NavigateToGeneralSettings();
        });
        _tray.AlwaysOnTopToggled += isTop => Dispatcher.Invoke(() => _shell.SetAlwaysOnTop(isTop));
        _tray.PauseToggled += () => Dispatcher.Invoke(async () =>
        {
            _isPaused = !_isPaused;
            _tray.SetPauseState(_isPaused);
            hotkeys.IsPaused = _isPaused;

            if (_isPaused)
            {
                await loader.StopAllAsync();
                _tray.ShowNotification("AsiLiKo Duraklatıldı", "Tüm modüller ve kısayollar geçici olarak durduruldu.");
            }
            else
            {
                await loader.StartEnabledAsync();
                _tray.ShowNotification("AsiLiKo Aktif", "Modüller ve kısayollar yeniden çalışmaya başladı.");
            }
        });
        _tray.ExitRequested    += () => Dispatcher.Invoke(() => ExitApp());
        _tray.Initialize();
        _tray.SetAlwaysOnTopState(settings.Global.AlwaysOnTop);
        Log("TrayIcon kuruldu.");

        // ── Modülleri başlat ───────────────────────────────────────────────────────
        Log("Modüller başlatılıyor...");
        loader.StartEnabledAsync().GetAwaiter().GetResult();
        Log("Modüller başlatıldı.");

        // ── Global Kısayolları Kaydet ──────────────────────────────────────────────
        Log("Global kısayollar kaydediliyor...");
        hotkeys.Attach(_shell);
        foreach (var mod in loader.Modules.Values)
        {
            if (settings.Global.EnabledModuleIds.Contains(mod.Id))
            {
                hotkeys.RegisterAll(mod.GetHotkeys());
            }
        }
        Log("Global kısayollar kaydedildi.");

        // ── İlk çalıştırma sihirbazı veya Ana panel ───────────────────────────────
        Log($"FirstRun: {settings.Global.FirstRun}");
        if (settings.Global.FirstRun)
        {
            Log("SetupWizard açılıyor...");
            var wizard = _services.GetRequiredService<SetupWizardWindow>();
            MainWindow = wizard;
            wizard.Closed += (_, _) =>
            {
                Log("SetupWizard kapandı.");
                MainWindow = _shell;
                _shell.ToggleOpen();
            };
            wizard.Show();
            wizard.Activate();
            Log("SetupWizard Show() ve Activate() tamamlandı.");
        }
        else
        {
            Log("Ana panel gösteriliyor...");
            MainWindow = _shell;
            _shell.ToggleOpen();
        }
    }

    private void ExitApp()
    {
        Log("ExitApp çağrıldı.");
        _tray?.Dispose();
        _ = _services?.GetRequiredService<ModuleLoader>().StopAllAsync();
        _mutex?.ReleaseMutex();
        _mutex?.Dispose();
        _services?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log($"OnExit tetiklendi! ExitCode: {e.ApplicationExitCode}");
        base.OnExit(e);
    }
}
