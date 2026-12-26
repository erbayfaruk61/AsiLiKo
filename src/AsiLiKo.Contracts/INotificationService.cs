namespace AsiLiKo.Contracts;

/// <summary>
/// GitHub Releases API'den dönen sürüm bilgisi.
/// </summary>
public sealed record GitHubReleaseInfo(
    string TagName,
    string Name,
    string Body,
    string BrowserDownloadUrl,
    DateTimeOffset PublishedAt);

/// <summary>
/// Bildirim gönderme servisi kontratı.
/// </summary>
public interface INotificationService
{
    void ShowInfo(string title, string message, int durationMs = 4000);
    void ShowClickableInfo(string title, string message, Action onClick, int durationMs = 5000) => ShowInfo(title, message, durationMs);
    /// <summary>Bir iş bitti (dosya hazır, kaydedildi, indirildi).</summary>
    void ShowDone(string title, string message, Action? onClick = null, int durationMs = 5000);
    void ShowWarning(string title, string message, int durationMs = 5000);
    void ShowError(string title, string message, int durationMs = 6000);
    void ShowUpdateAvailable(GitHubReleaseInfo release, Action onDownload);
}
