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

    private const long MaxLogBytes = 5 * 1024 * 1024;
    private static bool _logRotated;

    public static void Log(string msg)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AsiLiKo");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "startup.log");

            // Günlük sınırsız büyümesin: 5 MB'ı aşınca bir önceki kopya olarak sakla
            if (!_logRotated)
            {
                _logRotated = true;
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxLogBytes)
                    File.Move(path, Path.Combine(dir, "startup.old.log"), overwrite: true);
            }

            File.AppendAllText(path, $"[{DateTime.Now:dd.MM HH:mm:ss.fff}] {msg}\n");
        }
        catch { }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        if (e.Args.Contains("--replace"))
        {
            RunReplaceMode(e.Args);
            return;
        }

        if (e.Args.Contains("--ring-helper"))
        {
            StartRingHelperMode(e.Args);
            return;
        }

        // Ring araçlarını doğrudan çalıştır: --pdf-editor dosya.pdf / --convert İŞLEM dosya…
        if (AsiLiKo.Module.Ring.Views.RingCommandLine.Handles(e.Args))
        {
            var notifier = new RingHelperNotifier();
            _ = AsiLiKo.Module.Ring.Views.RingCommandLine.RunAsync(e.Args, notifier, Log, async () =>
            {
                await Task.Delay(e.Args.Contains("--convert") ? 0 : 4000); // son bildirim görünsün
                notifier.Dispose();
                Shutdown();
            });
            return;
        }

        // Gerçek CPU sıcaklığı: yönetici yetkili sensör yardımcısı ve kurulumu
        if (e.Args.Contains("--sensor-helper"))
        {
            new Thread(() =>
            {
                AsiLiKo.Module.SystemMonitor.Services.CpuSensorHelper.RunHelperLoop(m => Log($"[Sensör] {m}"));
                Dispatcher.Invoke(Shutdown);
            }) { IsBackground = true, Name = "SensorHelper" }.Start();
            return;
        }
        if (e.Args.Contains("--sensor-setup") || e.Args.Contains("--sensor-remove"))
        {
            bool remove = e.Args.Contains("--sensor-remove");
            Task.Run(async () =>
            {
                int code = remove
                    ? AsiLiKo.Module.SystemMonitor.Services.CpuSensorHelper.Remove(m => Log($"[Sensör] {m}"))
                    : await AsiLiKo.Module.SystemMonitor.Services.CpuSensorHelper.SetupAsync(m => Log($"[Sensör] {m}"));
                Dispatcher.Invoke(() => Shutdown(code));
            });
            return;
        }

        // README görsellerini üret: AsiLiKo.exe --readme-shots <klasör>
        if (e.Args.Contains("--readme-shots"))
        {
            RunReadmeShots(e.Args);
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

        // "Yeniden başlat" ile açıldıysa eski sürecin kapanmasını bekle
        if (int.TryParse(GetArgValue(e.Args, "--wait-pid"), out int waitPid))
            WaitForProcessExitAsync(waitPid, TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();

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
        sc.AddTransient<SetupWizardWindow>(); // her açılışta yeni pencere
        sc.AddSingleton<INotificationService, TrayNotificationService>();

        _services = sc.BuildServiceProvider();
        Log("DI kuruldu.");

        var settings = _services.GetRequiredService<SettingsManager>();
        // Tema, pencereler oluşturulmadan önce uygulanmalı (stiller açılışta çözülür)
        ThemeManager.Apply(settings.Global.Theme);
        var loader   = _services.GetRequiredService<ModuleLoader>();
        var update   = _services.GetRequiredService<UpdateService>();
        var hotkeys  = _services.GetRequiredService<HotkeyManager>();
        _shell       = _services.GetRequiredService<MainShellWindow>();
        _tray        = _services.GetRequiredService<TrayIconManager>();
        _services.GetRequiredService<INotificationService>(); // NotificationHub'ı erkenden hazırla
        Log("Servisler çözümlendi.");

        // ── Modülleri kaydet ───────────────────────────────────────────────────────
        // Kurulum (InitializeAsync) her modül için yalnızca bir kez, ModuleLoader içinde yapılır.
        var batteryModule = new BatteryMonitorModule();
        batteryModule.OpenModuleRequested += () => Dispatcher.Invoke(() =>
        {
            if (!_shell.IsVisible) _shell.ToggleOpen();
            _shell.NavigateToModule(batteryModule.Id);
        });

        var systemMonitorModule = new SystemMonitorModule();
        systemMonitorModule.OpenModuleRequested += () => Dispatcher.Invoke(() =>
        {
            if (!_shell.IsVisible) _shell.ToggleOpen();
            _shell.NavigateToModule(systemMonitorModule.Id);
        });

        var colorPickerModule = new AsiLiKo.Module.ColorPicker.ColorPickerModule();
        colorPickerModule.OpenModuleRequested += () => Dispatcher.Invoke(() =>
        {
            if (!_shell.IsVisible) _shell.ToggleOpen();
            _shell.NavigateToModule(colorPickerModule.Id);
        });

        IAsilikoModule[] modules =
        [
            batteryModule,
            new WindowManagerModule(),
            new ScreenCaptureModule(),
            systemMonitorModule,
            new AsiLiKo.Module.Ring.RingModule(),
            colorPickerModule
        ];

        loader.ModuleFailed += (mod, ex) =>
        {
            Log($"Modül hatası [{mod.Id}]: {ex.Message}\n{ex.StackTrace}");
            Dispatcher.InvokeAsync(() => NotificationHub.ShowError(
                $"{mod.DisplayName} başlatılamadı", ex.Message));
        };

        foreach (var module in modules)
            loader.Register(module);

        loader.InitializeAllAsync().GetAwaiter().GetResult();
        Log("Modüller kaydedildi ve kuruldu.");

        // ── Güncelleme servisi başlat ──────────────────────────────────────────────
        update.UpdateAvailable += info =>
        {
            Dispatcher.Invoke(() =>
            {
                _shell.ShowUpdateBanner(info);
                _tray?.SetUpdateAvailable(info.TagName);
            });
        };
        update.Start();
        Log("Update servisi başlatıldı.");

        // ── Tray ikonu kur ─────────────────────────────────────────────────────────
        Log("TrayIcon kuruluyor...");
        _tray.OpenRequested    += () => Dispatcher.Invoke(() => _shell.ToggleOpen());
        _tray.OpenScreenshotsFolderRequested += () => Dispatcher.Invoke(OpenScreenshotsFolder);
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

        // ── Global kısayol penceresi ───────────────────────────────────────────────
        // Modüller başlarken kendi kısayollarını kaydeder; bu yüzden önce bağlanmalı.
        hotkeys.RegistrationFailed += d =>
        {
            Log($"Kısayol kaydedilemedi: {d.Id} ({d.Modifiers}+{d.Key})");
            Dispatcher.InvokeAsync(() => NotificationHub.ShowWarning(
                "Kısayol kullanılamıyor",
                $"\"{d.Description}\" kısayolu ({FormatHotkey(d)}) başka bir uygulama tarafından kullanılıyor olabilir. Ayarlardan farklı bir tuş seçebilirsiniz."));
        };
        hotkeys.Attach(_shell);

        // ── Modülleri başlat ───────────────────────────────────────────────────────
        // İlk çalıştırmada modüller, kullanıcı sihirbazda seçim yapana kadar başlatılmaz
        if (!settings.Global.FirstRun)
        {
            Log("Modüller başlatılıyor...");
            loader.StartEnabledAsync().GetAwaiter().GetResult();
            Log("Modüller başlatıldı.");
        }

        // Uygulama taşındıysa Windows açılış kaydındaki yolu güncelle
        if (settings.Global.StartWithWindows)
        {
            try { settings.RepairStartupPathIfMissing(); }
            catch (Exception ex) { Log($"Başlangıç kaydı güncellenemedi: {ex.Message}"); }
        }

        // Kısayollar: eski kurulumlara bir kez masaüstü + Başlat menüsü kısayolu ekle,
        // uygulama taşındıysa var olan kısayolları yeni yola yönlendir
        if (!settings.Global.FirstRun && !settings.Global.ShortcutsOffered)
        {
            try
            {
                Services.ShortcutHelper.CreateDesktopShortcut();
                Services.ShortcutHelper.CreateStartMenuShortcut();
            }
            catch (Exception ex) { Log($"Kısayol oluşturulamadı: {ex.Message}"); }
            settings.Global.ShortcutsOffered = true;
            settings.Save();
        }
        else
        {
            Services.ShortcutHelper.RepairExistingShortcuts();
        }

        // Güncellemeden sonra ilk açılış: geçici güncelleme dosyasını temizle
        int updatedIdx = Array.IndexOf(e.Args, "--updated");
        if (updatedIdx >= 0 && updatedIdx + 1 < e.Args.Length)
        {
            CleanupUpdateFile(e.Args[updatedIdx + 1]);
            Dispatcher.InvokeAsync(() => NotificationHub.ShowInfo(
                "AsiLiKo güncellendi", $"Sürüm {update.GetCurrentVersion()} kullanıma hazır."));
        }

        // ── İlk çalıştırma sihirbazı veya Ana panel ───────────────────────────────
        InstallForegroundZOrderHook();
        Log($"FirstRun: {settings.Global.FirstRun}");
        // "--setup" ile kurulum sihirbazı istendiğinde yeniden açılabilir
        bool showWizard = settings.Global.FirstRun || e.Args.Contains("--setup");
        if (showWizard)
        {
            ShowSetupWizard(openShellWhenClosed: true);
        }
        else
        {
            Log("Ana panel gösteriliyor...");
            MainWindow = _shell;
            _shell.ToggleOpen();
        }
    }

    // ── Ana ekran kısayolları için yardımcılar ───────────────────────────────────
    private SetupWizardWindow? _openWizard;

    /// <summary>Kurulum sihirbazını açar (açıksa öne getirir).</summary>
    public static void OpenSetupWizard()
    {
        if (Current is App app) app.ShowSetupWizard(openShellWhenClosed: false);
    }

    private void ShowSetupWizard(bool openShellWhenClosed)
    {
        if (_services is null) return;
        if (_openWizard is not null)
        {
            _openWizard.Activate();
            return;
        }

        Log("SetupWizard açılıyor...");
        var loader = _services.GetRequiredService<ModuleLoader>();
        var wizard = _services.GetRequiredService<SetupWizardWindow>();
        _openWizard = wizard;
        if (openShellWhenClosed) MainWindow = wizard;

        wizard.Closed += async (_, _) =>
        {
            _openWizard = null;
            Log($"SetupWizard kapandı. Tamamlandı: {wizard.Completed}");
            // Sihirbaz yarıda kapatıldıysa kullanıcının onaylamadığı değişiklikleri uygulama;
            // ilk çalıştırmadaysa sihirbaz bir sonraki açılışta tekrar gösterilir.
            if (wizard.Completed)
                await loader.ApplyEnabledStateAsync();

            if (_shell is null) return;
            MainWindow = _shell;
            _shell.RefreshAll();
            if (openShellWhenClosed || !_shell.IsVisible) _shell.ToggleOpen();
        };
        wizard.Show();
        wizard.Activate();
    }

    /// <summary>Ekran görüntülerinin kaydedildiği klasörü açar.</summary>
    public static void OpenScreenshotsFolder()
    {
        try
        {
            var screenSettings = new SettingsManager()
                .LoadModuleSettings<AsiLiKo.Module.ScreenCapture.Models.ScreenCaptureSettings>("screen-capture");
            string dir = !string.IsNullOrWhiteSpace(screenSettings.SaveDirectory)
                ? screenSettings.SaveDirectory
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
            OpenFolder(dir);
        }
        catch (Exception ex)
        {
            Log($"Ekran görüntüsü klasörü açılamadı: {ex.Message}");
        }
    }

    /// <summary>Klasörü (yoksa oluşturup) Dosya Gezgini'nde açar.</summary>
    public static void OpenFolder(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            NotificationHub.ShowError("Klasör açılamadı", ex.Message);
        }
    }

    // Yerel değişkende tutulan FileSystemWatcher çöp toplayıcı tarafından toplanabilir
    private FileSystemWatcher? _ringSettingsWatcher;

    private static string FormatHotkey(HotkeyDescriptor d)
    {
        var parts = new List<string>();
        if (d.Modifiers.HasFlag(AsiLiKo.Contracts.ModifierKeys.Control)) parts.Add("Ctrl");
        if (d.Modifiers.HasFlag(AsiLiKo.Contracts.ModifierKeys.Alt)) parts.Add("Alt");
        if (d.Modifiers.HasFlag(AsiLiKo.Contracts.ModifierKeys.Shift)) parts.Add("Shift");
        if (d.Modifiers.HasFlag(AsiLiKo.Contracts.ModifierKeys.Win)) parts.Add("Win");
        parts.Add(d.Key.ToString());
        return string.Join(" + ", parts);
    }

    // ── Güncelleme: yeni exe'nin eski exe'nin yerine geçmesi ─────────────────────
    /// <summary>
    /// UpdateService tarafından indirilen yeni exe bu modda başlatılır:
    /// eski sürecin kapanmasını bekler, kendisini eski exe'nin üzerine kopyalar
    /// ve uygulamayı yeniden açar.
    /// </summary>
    private void RunReplaceMode(string[] args)
    {
        Log("Güncelleme (replace) modu başlatıldı.");

        string? target = GetArgValue(args, "--replace");
        int.TryParse(GetArgValue(args, "--pid"), out int oldPid);
        string? self = Environment.ProcessPath;

        _ = Task.Run(async () =>
        {
            bool success = false;
            try
            {
                if (string.IsNullOrWhiteSpace(target) || string.IsNullOrWhiteSpace(self))
                    throw new InvalidOperationException("Geçersiz güncelleme parametreleri.");

                await WaitForProcessExitAsync(oldPid, TimeSpan.FromSeconds(20));

                // Dosya kilidi hemen bırakılmayabilir; birkaç kez dene
                Exception? last = null;
                for (int i = 0; i < 20 && !success; i++)
                {
                    try
                    {
                        File.Copy(self, target, overwrite: true);
                        success = true;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        last = ex;
                        await Task.Delay(500);
                    }
                }
                if (!success) throw last ?? new IOException("Dosya değiştirilemedi.");

                var psi = new ProcessStartInfo(target) { UseShellExecute = false };
                psi.ArgumentList.Add("--updated");
                psi.ArgumentList.Add(self);
                Process.Start(psi);
                Log("Güncelleme tamamlandı, yeni sürüm başlatıldı.");
            }
            catch (Exception ex)
            {
                Log($"Güncelleme HATA: {ex.Message}\n{ex.StackTrace}");
                Dispatcher.Invoke(() => System.Windows.MessageBox.Show(
                    $"Güncelleme uygulanamadı:\n{ex.Message}\n\nEski sürüm yeniden açılacak.",
                    "AsiLiKo Güncelleme", MessageBoxButton.OK, MessageBoxImage.Warning));

                // Eski sürümü geri aç ki kullanıcı uygulamasız kalmasın
                if (!success && !string.IsNullOrWhiteSpace(target) && File.Exists(target))
                {
                    try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
                }
            }
            finally
            {
                Dispatcher.Invoke(() => Shutdown());
            }
        });
    }

    private static async Task WaitForProcessExitAsync(int pid, TimeSpan timeout)
    {
        if (pid <= 0) return;
        try
        {
            using var proc = Process.GetProcessById(pid);
            using var cts = new CancellationTokenSource(timeout);
            try
            {
                await proc.WaitForExitAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                // Eski süreç kendiliğinden kapanmadı; zorla sonlandır
                proc.Kill(entireProcessTree: true);
                await proc.WaitForExitAsync();
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // Süreç zaten kapanmış
        }
    }

    private static void CleanupUpdateFile(string path)
    {
        // Yalnızca geçici klasördeki kendi güncelleme dosyalarımızı sil
        var fileName = Path.GetFileName(path);
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))?.TrimEnd(Path.DirectorySeparatorChar);
        var tempDir = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar);
        if (!fileName.StartsWith("AsiLiKo_update", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(dir, tempDir, StringComparison.OrdinalIgnoreCase))
            return;

        _ = Task.Run(async () =>
        {
            for (int i = 0; i < 10; i++)
            {
                try
                {
                    if (File.Exists(path)) File.Delete(path);
                    return;
                }
                catch
                {
                    await Task.Delay(1000);
                }
            }
        });
    }

    private static string? GetArgValue(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private async void RunReadmeShots(string[] args)
    {
        string dir = GetArgValue(args, "--readme-shots") ?? Path.Combine(Environment.CurrentDirectory, "docs", "images");
        try
        {
            ThemeManager.Apply(ThemeManager.Dark);
            await AsiLiKo.Module.Ring.Views.ReadmeShots.RenderAllAsync(dir);
            Log($"README görselleri üretildi: {dir}");
        }
        catch (Exception ex)
        {
            Log($"README görselleri üretilemedi: {ex}");
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "AsiLiKo_readme_error.txt"), ex.ToString());
        }
        Shutdown();
    }

    private void StartRingHelperMode(string[] args)
    {
        Log("Ring Helper (Normal Yetki) modu başlatılıyor...");

        var settingsManager = new SettingsManager();
        ThemeManager.Apply(settingsManager.Global.Theme);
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
            _ringSettingsWatcher = new FileSystemWatcher(appDataDir, "ring.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.CreationTime,
                EnableRaisingEvents = true
            };
            _ringSettingsWatcher.Changed += (_, _) =>
            {
                Thread.Sleep(150);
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

    private bool _isExiting;

    /// <summary>Uygulamayı kapatıp yeniden açar (ör. tema değişikliğinden sonra).</summary>
    public static void RequestRestart()
    {
        try
        {
            var psi = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            psi.ArgumentList.Add("--wait-pid");
            psi.ArgumentList.Add(Environment.ProcessId.ToString());
            Process.Start(psi);
            RequestExit();
        }
        catch (Exception ex)
        {
            NotificationHub.ShowError("Yeniden başlatılamadı", ex.Message);
        }
    }

    /// <summary>Uygulamayı düzgünce kapatır (ör. güncelleme indirildikten sonra).</summary>
    public static void RequestExit()
    {
        if (Current is App app) app.ExitApp();
    }

    private async void ExitApp()
    {
        if (_isExiting) return;
        _isExiting = true;

        Log("ExitApp çağrıldı.");
        if (_winEventHook != nint.Zero)
        {
            UnhookWinEvent(_winEventHook);
            _winEventHook = nint.Zero;
        }
        _tray?.Dispose();

        try
        {
            // Modüllerin kancalarını/zamanlayıcılarını bırakmasını bekle (en fazla 3 sn)
            var stopTask = _services?.GetRequiredService<ModuleLoader>().StopAllAsync() ?? Task.CompletedTask;
            await Task.WhenAny(stopTask, Task.Delay(3000));
        }
        catch (Exception ex)
        {
            Log($"Modüller durdurulurken hata: {ex.Message}");
        }

        try { _mutex?.ReleaseMutex(); } catch { }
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
