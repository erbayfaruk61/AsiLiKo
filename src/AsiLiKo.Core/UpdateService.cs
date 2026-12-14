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
        var intervalHours = Math.Max(1, _settings.Global.UpdateCheckIntervalHours);
        _timer.Interval = TimeSpan.FromHours(intervalHours).TotalMilliseconds;
        _timer.AutoReset = true;
        _timer.Start();

        // İlk kontrol: son kontrol üzerinden interval geçmişse hemen çalıştır
        var elapsed = DateTimeOffset.UtcNow - _settings.Global.LastUpdateCheck;
        if (elapsed.TotalHours >= intervalHours)
            _ = CheckAsync();
    }

    /// <summary>Arka planda periyodik denetim: hatalar sessizce geçilir.</summary>
    public async Task CheckAsync(CancellationToken ct = default)
    {
        try
        {
            var release = await FetchNewerReleaseAsync(respectSkipped: true, ct);
            if (release is not null) UpdateAvailable?.Invoke(release);
        }
        catch
        {
            // Ağ hatası sessizce geçilir
        }
    }

    /// <summary>
    /// Kullanıcının "Güncellemeleri denetle" isteği: yeni sürüm varsa döndürür, yoksa null.
    /// Ağ hataları çağırana iletilir ki kullanıcıya gösterilebilsin.
    /// </summary>
    public Task<GitHubReleaseInfo?> CheckNowAsync(CancellationToken ct = default)
        => FetchNewerReleaseAsync(respectSkipped: false, ct);

    private async Task<GitHubReleaseInfo?> FetchNewerReleaseAsync(bool respectSkipped, CancellationToken ct)
    {
        var url = $"{GitHubApiBase}/repos/{RepoOwner}/{RepoName}/releases/latest";
        using var response = await _http.GetAsync(url, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null; // Henüz yayınlanmış sürüm yok
        response.EnsureSuccessStatusCode();

        var release = await response.Content.ReadFromJsonAsync<GitHubRelease>(cancellationToken: ct);
        if (release is null) return null;

        _settings.Global.LastUpdateCheck = DateTimeOffset.UtcNow;
        _settings.Save();

        if (!TryParseVersion(GetCurrentVersion(), out var current) ||
            !TryParseVersion(release.TagName, out var latest))
            return null;

        if (latest <= current) return null;
        if (respectSkipped && release.TagName == _settings.Global.LastSeenVersion) return null;

        // Birden fazla dosya yüklenmişse .exe olanı seç
        var asset = release.Assets?.FirstOrDefault(a => a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    ?? release.Assets?.FirstOrDefault();

        return new GitHubReleaseInfo(
            release.TagName,
            release.Name ?? release.TagName,
            release.Body ?? string.Empty,
            asset?.BrowserDownloadUrl ?? string.Empty,
            release.PublishedAt);
    }

    /// <summary>
    /// "v1.2.3" veya "1.2.3-beta" gibi etiketleri Version'a çevirir.
    /// </summary>
    private static bool TryParseVersion(string text, out Version version)
    {
        var core = text.Trim().TrimStart('v', 'V');
        int dash = core.IndexOfAny(['-', '+']);
        if (dash >= 0) core = core[..dash];
        if (Version.TryParse(core, out var parsed))
        {
            version = parsed;
            return true;
        }
        version = new Version(0, 0);
        return false;
    }

    /// <summary>
    /// Yeni sürümü indirir ve "--replace" modunda başlatır. Dönüş değeri true ise
    /// çağıran taraf uygulamayı kapatmalıdır; yeni süreç eski exe'nin yerine geçip
    /// uygulamayı yeniden açar.
    /// </summary>
    public async Task<bool> DownloadAndUpdateAsync(GitHubReleaseInfo release, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(release.BrowserDownloadUrl)) return false;

        var currentExe = Environment.ProcessPath ?? string.Empty;
        if (string.IsNullOrEmpty(currentExe)) return false;

        var tempPath = Path.Combine(Path.GetTempPath(), $"AsiLiKo_update_{Guid.NewGuid():N}.exe");

        using var response = await _http.GetAsync(release.BrowserDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength ?? 0L;
        await using (var stream = await response.Content.ReadAsStreamAsync(ct))
        await using (var fileStream = File.Create(tempPath))
        {
            var buffer = new byte[81920];
            long bytesRead = 0;
            int read;
            while ((read = await stream.ReadAsync(buffer, ct)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
                bytesRead += read;
                if (totalBytes > 0) progress?.Report((double)bytesRead / totalBytes);
            }
        }

        if (totalBytes > 0 && new FileInfo(tempPath).Length != totalBytes)
        {
            File.Delete(tempPath);
            throw new IOException("İndirilen güncelleme dosyası eksik.");
        }

        // Yeni exe, bu süreç kapanınca eski exe'nin yerine kendini kopyalayıp uygulamayı yeniden açar
        var psi = new System.Diagnostics.ProcessStartInfo(tempPath) { UseShellExecute = false };
        psi.ArgumentList.Add("--replace");
        psi.ArgumentList.Add(currentExe);
        psi.ArgumentList.Add("--pid");
        psi.ArgumentList.Add(Environment.ProcessId.ToString());
        System.Diagnostics.Process.Start(psi);
        return true;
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
        [JsonPropertyName("name")] public string Name { get; init; } = string.Empty;
        [JsonPropertyName("browser_download_url")] public string BrowserDownloadUrl { get; init; } = string.Empty;
    }
}
