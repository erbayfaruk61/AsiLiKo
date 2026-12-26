using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;

namespace AsiLiKo.Module.Ring.Services;

public sealed class FfmpegService
{
    private const string FfmpegDownloadUrl = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip";
    private readonly string? _customPath;

    public FfmpegService(string? customPath = null)
    {
        _customPath = customPath;
    }

    public string? ResolveFfmpegPath()
    {
        if (!string.IsNullOrWhiteSpace(_customPath) && File.Exists(_customPath))
            return _customPath;

        string localTools = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "ffmpeg.exe");
        if (File.Exists(localTools))
            return localTools;

        string appDataPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AsiLiKo", "tools", "ffmpeg.exe");
        if (File.Exists(appDataPath))
            return appDataPath;

        // PATH üzerinden ara
        string? pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrEmpty(pathEnv))
        {
            foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                string candidate = Path.Combine(dir.Trim(), "ffmpeg.exe");
                if (File.Exists(candidate))
                    return candidate;
            }
        }

        return null;
    }

    public bool IsAvailable() => ResolveFfmpegPath() != null;

    public static string GetDefaultInstallPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AsiLiKo", "tools", "ffmpeg.exe");

    // İki yerden aynı anda indirilirse dosyalar çakışmasın
    private static readonly SemaphoreSlim DownloadGate = new(1, 1);

    public async Task<string> DownloadFfmpegAsync(IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        await DownloadGate.WaitAsync(cancellationToken);
        try
        {
            string target = GetDefaultInstallPath();
            return File.Exists(target) ? target : await DownloadFileAsync(progress, cancellationToken);
        }
        finally
        {
            DownloadGate.Release();
        }
    }

    private async Task<string> DownloadFileAsync(IProgress<double>? progress, CancellationToken cancellationToken)
    {
        string targetExe = GetDefaultInstallPath();
        string toolsDir = Path.GetDirectoryName(targetExe)!;
        Directory.CreateDirectory(toolsDir);

        string tempZip = Path.Combine(Path.GetTempPath(), $"asiliKo_ffmpeg_{Guid.NewGuid():N}.zip");
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            using var response = await http.GetAsync(FfmpegDownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();

            long? totalBytes = response.Content.Headers.ContentLength;
            await using (var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var fileStream = File.Create(tempZip))
            {
                var buffer = new byte[81920];
                long totalRead = 0;
                int bytesRead;
                while ((bytesRead = await contentStream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                    totalRead += bytesRead;
                    if (totalBytes is > 0)
                    {
                        progress?.Report((double)totalRead / totalBytes.Value * 100.0);
                    }
                }
            }

            using var archive = ZipFile.OpenRead(tempZip);
            var ffmpegEntry = archive.Entries.FirstOrDefault(e =>
                e.Name.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase));

            if (ffmpegEntry == null)
                throw new FileNotFoundException("İndirilen arşivde ffmpeg.exe bulunamadı.");

            ffmpegEntry.ExtractToFile(targetExe, overwrite: true);
            progress?.Report(100.0);
            return targetExe;
        }
        finally
        {
            if (File.Exists(tempZip))
                File.Delete(tempZip);
        }
    }

    public string Convert(string sourceFilePath, string targetFormat, string? targetDirectory = null)
    {
        string? ffmpegExe = ResolveFfmpegPath();
        if (ffmpegExe == null)
            throw new FileNotFoundException("FFmpeg (ffmpeg.exe) bulunamadı. Lütfen sistem PATH'ine ekleyin veya ayarlardan yolunu belirtin.");

        if (!File.Exists(sourceFilePath))
            throw new FileNotFoundException("Kaynak dosya bulunamadı", sourceFilePath);

        string ext = targetFormat.TrimStart('.').ToLowerInvariant();
        string dir = VideoEditService.OutputFolder(sourceFilePath, targetDirectory);

        string baseName = Path.GetFileNameWithoutExtension(sourceFilePath);
        string targetFilePath = Path.Combine(dir, $"{baseName}.{ext}");

        int counter = 1;
        while (File.Exists(targetFilePath))
        {
            targetFilePath = Path.Combine(dir, $"{baseName}_{counter++}.{ext}");
        }

        // VCD (.dat): ses, dosyadaki zaman bilgisine göre hizalanır
        string align = VideoEditService.IsDat(sourceFilePath) ? "-af aresample=async=1 " : "";

        string args = ext switch
        {
            "mp3" => $"-y -i \"{sourceFilePath}\" -vn -acodec libmp3lame -q:a 2 \"{targetFilePath}\"",
            "wav" => $"-y -i \"{sourceFilePath}\" -vn -acodec pcm_s16le \"{targetFilePath}\"",
            "flac" => $"-y -i \"{sourceFilePath}\" -vn -acodec flac \"{targetFilePath}\"",
            "ogg" => $"-y -i \"{sourceFilePath}\" -vn -acodec libvorbis -q:a 4 \"{targetFilePath}\"",
            "aac" => $"-y -i \"{sourceFilePath}\" -vn -acodec aac -b:a 192k \"{targetFilePath}\"",
            "gif" => $"-y -i \"{sourceFilePath}\" -vf \"fps=15,scale=640:-1:flags=lanczos\" \"{targetFilePath}\"",
            "mp4" => $"-y -i \"{sourceFilePath}\" -c:v libx264 -preset fast -crf 23 -c:a aac {align}\"{targetFilePath}\"",
            "mkv" => $"-y -i \"{sourceFilePath}\" -c copy \"{targetFilePath}\"",
            _ => $"-y -i \"{sourceFilePath}\" \"{targetFilePath}\""
        };

        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = ffmpegExe,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            }
        };

        proc.Start();
        string stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();

        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"FFmpeg dönüştürme hatası (kod {proc.ExitCode}): {stderr.Split('\n').LastOrDefault()?.Trim()}");

        return targetFilePath;
    }
}
