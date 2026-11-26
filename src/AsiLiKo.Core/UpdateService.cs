using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using AsiLiKo.Contracts;

namespace AsiLiKo.Core;

/// <summary>
/// GitHub Releases API üzerinden otomatik güncelleme kontrolü ve indirilmesini yönetir.
/// </summary>
public sealed class UpdateService : IDisposable
{
    private const string GitHubApiBase = "https://api.github.com";
    private const string RepoOwner = "erbayfaruk61";
    private const string RepoName = "AsiLiKo";

    private readonly SettingsManager _settings;
    private readonly HttpClient _http;
    private readonly System.Timers.Timer _timer;

    public event Action<GitHubReleaseInfo>? UpdateAvailable;

    public UpdateService(SettingsManager settings)
    {
        _settings = settings;
        _http = new HttpClient();
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"AsiLiKo/{GetCurrentVersion()}");

        _timer = new System.Timers.Timer();
        _timer.Elapsed += async (_, _) => await CheckAsync();
    }

    public string GetCurrentVersion()
    {
        var asm = System.Reflection.Assembly.GetEntryAssembly();
        return asm?.GetName().Version?.ToString(3) ?? "0.0.1";
    }

    public void Start()
    {
        var intervalHours = _settings.Global.UpdateCheckIntervalHours;
        _timer.Interval = TimeSpan.FromHours(intervalHours).TotalMilliseconds;
        _timer.AutoReset = true;
        _timer.Start();

        // İlk kontrol: son kontrol üzerinden interval geçmişse hemen çalıştır
        var elapsed = DateTimeOffset.UtcNow - _settings.Global.LastUpdateCheck;
        if (elapsed.TotalHours >= intervalHours)
            _ = CheckAsync();
    }

    public async Task CheckAsync(CancellationToken ct = default)
    {
        try
        {
            var url = $"{GitHubApiBase}/repos/{RepoOwner}/{RepoName}/releases/latest";
            var release = await _http.GetFromJsonAsync<GitHubRelease>(url, ct);
            if (release is null) return;

            _settings.Global.LastUpdateCheck = DateTimeOffset.UtcNow;
            _settings.Save();

            var current = new Version(GetCurrentVersion());
            var latest = new Version(release.TagName.TrimStart('v'));

            if (latest > current && release.TagName != _settings.Global.LastSeenVersion)
            {
                var assetUrl = release.Assets?.FirstOrDefault()?.BrowserDownloadUrl ?? string.Empty;
                UpdateAvailable?.Invoke(new GitHubReleaseInfo(
                    release.TagName,
                    release.Name ?? release.TagName,
                    release.Body ?? string.Empty,
                    assetUrl,
                    release.PublishedAt));
            }
        }
        catch
        {
            // Ağ hatası sessizce geçilir
        }
    }

    public async Task DownloadAndUpdateAsync(GitHubReleaseInfo release, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(release.BrowserDownloadUrl)) return;

        var tempPath = Path.Combine(Path.GetTempPath(), "AsiLiKo_update.exe");
        var currentExe = Environment.ProcessPath ?? string.Empty;

        using var response = await _http.GetAsync(release.BrowserDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength ?? 0L;
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        await using var fileStream = File.Create(tempPath);

        var buffer = new byte[81920];
        long bytesRead = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0)
        {
            await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
            bytesRead += read;
            if (totalBytes > 0) progress?.Report((double)bytesRead / totalBytes);
        }

        // Launcher: yeni exe çalıştır, o bizim pid'i sonlandıracak
        var launchArgs = $"--replace \"{currentExe}\" --pid {Environment.ProcessId}";
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(tempPath, launchArgs)
        {
            UseShellExecute = true
        });
    }

    public void Dispose()
    {
        _timer.Dispose();
        _http.Dispose();
    }

    // ── GitHub API DTO ──────────────────────────────────────────────────────
    private sealed class GitHubRelease
    {
        [JsonPropertyName("tag_name")] public string TagName { get; init; } = string.Empty;
        [JsonPropertyName("name")] public string? Name { get; init; }
        [JsonPropertyName("body")] public string? Body { get; init; }
        [JsonPropertyName("published_at")] public DateTimeOffset PublishedAt { get; init; }
        [JsonPropertyName("assets")] public List<GitHubAsset>? Assets { get; init; }
    }

    private sealed class GitHubAsset
    {
        [JsonPropertyName("browser_download_url")] public string BrowserDownloadUrl { get; init; } = string.Empty;
    }
}
