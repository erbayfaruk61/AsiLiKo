using AsiLiKo.Contracts;
using AsiLiKo.UI.Shell;
using WpfApp = System.Windows.Application;
using WpfColor = System.Windows.Media.Color;

namespace AsiLiKo.UI.Services;

/// <summary>
/// Uygulamanın kendi ikonunu ve temasını kullanan modern WPF Toast bildirimlerini sunar.
/// </summary>
public sealed class TrayNotificationService : INotificationService
{
    private static readonly WpfColor InfoColor = WpfColor.FromRgb(0x38, 0xBD, 0xF8);
    private static readonly WpfColor WarningColor = WpfColor.FromRgb(0xF5, 0x9E, 0x0B);
    private static readonly WpfColor ErrorColor = WpfColor.FromRgb(0xEF, 0x44, 0x44);

    public static bool SoundEnabled { get; set; } = true;

    public TrayNotificationService(TrayIconManager _)
    {
        NotificationHub.Initialize(this);
    }

    public void ShowInfo(string title, string message, int durationMs = 4000)
        => ShowToast(title, message, InfoColor, durationMs, System.Media.SystemSounds.Asterisk);

    public void ShowClickableInfo(string title, string message, Action onClick, int durationMs = 5000)
        => ShowToast(title, message, InfoColor, durationMs, System.Media.SystemSounds.Asterisk, onClick);

    public void ShowWarning(string title, string message, int durationMs = 5000)
        => ShowToast(title, message, WarningColor, durationMs, System.Media.SystemSounds.Exclamation);

    public void ShowError(string title, string message, int durationMs = 6000)
        => ShowToast(title, message, ErrorColor, durationMs, System.Media.SystemSounds.Hand);

    public void ShowUpdateAvailable(GitHubReleaseInfo release, Action onDownload)
        => ShowToast("AsiLiKo Güncellemesi Mevcut", $"{release.TagName} sürümü indirilebilir. İndirmek için tıklayın.", InfoColor, 6000, System.Media.SystemSounds.Asterisk, onDownload);

    private static void ShowToast(string title, string message, WpfColor accentColor, int durationMs, System.Media.SystemSound? sound = null, Action? onClick = null)
    {
        if (FullscreenGuard.IsSessionLocked || FullscreenGuard.IsRemoteExcluded()) return;

        var app = WpfApp.Current;
        if (app is null) return;

        app.Dispatcher.InvokeAsync(() =>
        {
            if (SoundEnabled) sound?.Play();
            var toast = new ToastNotificationWindow(title, message, accentColor, durationMs, onClick);
            toast.Show();
        });
    }
}
