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

        if (e.Args.Contains("--ring-helper"))
        {
            StartRingHelperMode(e.Args);
            return;
        }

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

        Log("RingModule kaydediliyor...");
        var ringModule = new AsiLiKo.Module.Ring.RingModule();
        loader.Register(ringModule);
        ringModule.InitializeAsync(_services).GetAwaiter().GetResult();
        Log("RingModule kaydedildi.");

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
        _tray.TopmostRefreshRequested += () =>
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(40);
                Dispatcher.Invoke(RefreshTopmostWidgets);
                await Task.Delay(120);
                Dispatcher.Invoke(RefreshTopmostWidgets);
            });
        };
        _tray.Initialize();
        _tray.SetAlwaysOnTopState(settings.Global.AlwaysOnTop);
        FullscreenGuard.ExcludeInRemoteDesktop = settings.Global.ExcludeInRemoteDesktop;
        Services.TrayNotificationService.SoundEnabled = settings.Global.NotificationSoundEnabled;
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
        InstallForegroundZOrderHook();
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

    private void StartRingHelperMode(string[] args)
    {
        Log("Ring Helper (Normal Yetki) modu başlatılıyor...");

        var settingsManager = new SettingsManager();
        FullscreenGuard.ExcludeInRemoteDesktop = settingsManager.Global.ExcludeInRemoteDesktop;
        var ringSettings = settingsManager.LoadModuleSettings<AsiLiKo.Module.Ring.Models.RingSettings>("ring");
        var notifier = new RingHelperNotifier();
        var triggerService = new AsiLiKo.Module.Ring.Services.RingTriggerService(ringSettings, notifier);
        triggerService.Start();

        // Ana uygulama kapandığında helper da otomatik kapansın
        int parentPid = 0;
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--parent-pid" && int.TryParse(args[i + 1], out int pid))
            {
                parentPid = pid;
                break;
            }
        }

        if (parentPid > 0)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    using var parent = Process.GetProcessById(parentPid);
                    await parent.WaitForExitAsync();
                }
                catch { }
                Dispatcher.Invoke(() =>
                {
                    triggerService.Dispose();
                    notifier.Dispose();
                    Shutdown();
                });
            });
        }

        // Ayar değişikliklerini canlı izle (ring.json)
        try
        {
            var appDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AsiLiKo");
            var watcher = new FileSystemWatcher(appDataDir, "ring.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.CreationTime,
                EnableRaisingEvents = true
            };
            watcher.Changed += (_, _) =>
            {
                Thread.Sleep(100);
                var updated = settingsManager.LoadModuleSettings<AsiLiKo.Module.Ring.Models.RingSettings>("ring");
                ringSettings.IsEnabled = updated.IsEnabled;
                ringSettings.TriggerKey = updated.TriggerKey;
                ringSettings.Quality = updated.Quality;
                ringSettings.SaveNextToOriginal = updated.SaveNextToOriginal;
                ringSettings.CustomSaveDirectory = updated.CustomSaveDirectory;
                ringSettings.PlaySoundOnComplete = updated.PlaySoundOnComplete;
                ringSettings.ExcludedProcesses = updated.ExcludedProcesses;
                FullscreenGuard.ExcludeInRemoteDesktop = new SettingsManager().Global.ExcludeInRemoteDesktop;
            };
        }
        catch { }
    }

    private sealed class RingHelperNotifier : INotificationService, IDisposable
    {
        private readonly System.Windows.Forms.NotifyIcon _icon;

        public RingHelperNotifier()
        {
            System.Drawing.Icon? appIcon = null;
            try
            {
                var uri = new Uri("pack://application:,,,/AsiLiKo;component/Assets/app.ico");
                var streamInfo = System.Windows.Application.GetResourceStream(uri);
                if (streamInfo?.Stream is not null)
                {
                    appIcon = new System.Drawing.Icon(streamInfo.Stream, 32, 32);
                }
            }
            catch { }

            _icon = new System.Windows.Forms.NotifyIcon
            {
                Icon = appIcon ?? System.Drawing.SystemIcons.Application,
                Text = "AsiLiKo",
                Visible = false
            };
        }

        public void ShowInfo(string title, string message, int durationMs = 4000) => ShowBalloon(title, message, durationMs);
        public void ShowWarning(string title, string message, int durationMs = 5000) => ShowBalloon(title, message, durationMs);
        public void ShowError(string title, string message, int durationMs = 6000) => ShowBalloon(title, message, durationMs);
        public void ShowUpdateAvailable(GitHubReleaseInfo release, Action onDownload) { }

        private void ShowBalloon(string title, string message, int durationMs)
        {
            System.Windows.Application.Current?.Dispatcher.Invoke(() =>
            {
                _icon.Visible = true;
                _icon.ShowBalloonTip(durationMs, title, message, System.Windows.Forms.ToolTipIcon.Info);
                _ = Task.Delay(durationMs + 500).ContinueWith(_ =>
                {
                    System.Windows.Application.Current?.Dispatcher.Invoke(() => _icon.Visible = false);
                });
            });
        }

        public void Dispose() => _icon.Dispose();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    private delegate void WinEventDelegate(nint hWinEventHook, uint eventType, nint hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint SetWinEventHook(uint eventMin, uint eventMax, nint hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(nint hWinEventHook);

    private nint _winEventHook;
    private WinEventDelegate? _winEventDelegate;

    private void InstallForegroundZOrderHook()
    {
        if (_winEventHook != nint.Zero) return;
        _winEventDelegate = OnWinEventForegroundChanged;
        // EVENT_SYSTEM_FOREGROUND (0x0003) | WINEVENT_OUTOFCONTEXT (0x0000)
        _winEventHook = SetWinEventHook(0x0003, 0x0003, nint.Zero, _winEventDelegate, 0, 0, 0);
    }

    private void OnWinEventForegroundChanged(nint hWinEventHook, uint eventType, nint hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        // Görev çubuğu veya masaüstü ön plana geçtiğinde widgetları hemen yeniden üste al
        Dispatcher.BeginInvoke(RefreshTopmostWidgets);
    }

    private static void RefreshTopmostWidgets()
    {
        if (Current is null) return;
        foreach (Window w in Current.Windows)
        {
            if (w.IsVisible && w.Topmost && w is not MainShellWindow)
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(w).Handle;
                if (hwnd != nint.Zero)
                {
                    SetWindowPos(hwnd, new nint(-1), 0, 0, 0, 0, 0x0002 | 0x0001 | 0x0010 | 0x0040);
                }
            }
        }
    }

    private void ExitApp()
    {
        Log("ExitApp çağrıldı.");
        if (_winEventHook != nint.Zero)
        {
            UnhookWinEvent(_winEventHook);
            _winEventHook = nint.Zero;
        }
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
