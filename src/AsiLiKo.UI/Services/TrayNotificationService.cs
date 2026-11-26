using AsiLiKo.Contracts;
using AsiLiKo.UI.Shell;
using WinForms = System.Windows.Forms;

namespace AsiLiKo.UI.Services;

/// <summary>
/// Sistem tepsisi üzerinden masaüstü bildirimleri sunar.
/// </summary>
public sealed class TrayNotificationService : INotificationService
{
    private readonly TrayIconManager _tray;

    public TrayNotificationService(TrayIconManager tray)
    {
        _tray = tray;
    }

    public void ShowInfo(string title, string message, int durationMs = 4000)
    {
        _tray.ShowNotification(title, message, WinForms.ToolTipIcon.Info, durationMs);
    }

    public void ShowWarning(string title, string message, int durationMs = 5000)
    {
        _tray.ShowNotification(title, message, WinForms.ToolTipIcon.Warning, durationMs);
    }

    public void ShowError(string title, string message, int durationMs = 6000)
    {
        _tray.ShowNotification(title, message, WinForms.ToolTipIcon.Error, durationMs);
    }

    public void ShowUpdateAvailable(GitHubReleaseInfo release, Action onDownload)
    {
        _tray.ShowNotification(
            "AsiLiKo Güncellemesi Mevcut",
            $"{release.TagName} sürümü indirilebilir.",
            WinForms.ToolTipIcon.Info,
            6000);
    }
}
