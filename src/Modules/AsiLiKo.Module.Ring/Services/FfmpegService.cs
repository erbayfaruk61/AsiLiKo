using System.Diagnostics;
using System.Globalization;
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

    public string Convert(string sourceFilePath, string targetFormat, string? targetDirectory = null,
        IProgress<double>? progress = null, Action<string>? engine = null,
        CancellationToken ct = default)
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

        try
        {
            // MP4: önce ekran kartı (NVIDIA, sonra AMD); kart yoksa ya da hata verirse işlemci
            if (ext == "mp4")
            {
                foreach (var (name, video) in GpuEncoders(23))
                {
                    string gpuArgs = $"-y -hwaccel auto -i \"{sourceFilePath}\" {video} -pix_fmt yuv420p -c:a aac {align}\"{targetFilePath}\"";
                    if (Run(ffmpegExe, gpuArgs, progress, () => engine?.Invoke(name), ct).Code == 0) return targetFilePath;
                }
            }

            var (code, lastError) = Run(ffmpegExe, args, progress, () => engine?.Invoke(ext == "mkv" ? "Kopya" : "CPU"), ct);
            if (code != 0)
                throw new InvalidOperationException($"FFmpeg dönüştürme hatası (kod {code}): {lastError}");

            return targetFilePath;
        }
        catch (OperationCanceledException)
        {
            File.Delete(targetFilePath); // yarım dosya kalmasın
            throw;
        }
    }

    /// <summary>Denenme sırasıyla ekran kartı kodlayıcıları; küçük <paramref name="quality"/> daha iyi görüntü demektir.</summary>
    internal static (string Name, string Args)[] GpuEncoders(int quality) =>
    [
        ("NVIDIA NVENC", $"-c:v h264_nvenc -preset p5 -rc vbr -cq {quality} -b:v 0"),
        ("AMD AMF", $"-c:v h264_amf -quality balanced -rc cqp -qp_i {quality} -qp_p {quality}")
    ];

    /// <param name="working">Kodlayıcı gerçekten çıktı üretmeye başlayınca çağrılır (açılamayan kart sayılmaz).</param>
    private static (int Code, string LastError) Run(string ffmpegExe, string args, IProgress<double>? progress, Action working,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = ffmpegExe,
                Arguments = "-nostats -progress pipe:1 " + args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }
        };

        // Yüzde: toplam süre hata akışındaki dosya bilgisinden, işlenen süre ilerleme akışından okunur
        double seconds = 0;
        string lastError = "";
        proc.ErrorDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            lastError = e.Data.Trim();
            if (seconds == 0 && lastError.StartsWith("Duration: ", StringComparison.Ordinal)
                && TimeSpan.TryParse(lastError[10..].Split(',')[0], CultureInfo.InvariantCulture, out var duration))
                seconds = duration.TotalSeconds;
        };

        proc.Start();
        using var kill = ct.Register(() =>
        {
            try { proc.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { } // zaten kapanmış
        });
        proc.BeginErrorReadLine();
        while (proc.StandardOutput.ReadLine() is { } line)
            if (line.StartsWith("out_time_us=", StringComparison.Ordinal)
                && long.TryParse(line.AsSpan(12), out long microseconds))
            {
                if (microseconds > 0) working();
                if (seconds <= 0) continue;

                // Bazı dosyalar (ör. VCD) süresini olduğundan kısa bildirir; aşılınca yüzde bilinmiyor (-1) sayılır
                double done = microseconds / 1_000_000.0;
                progress?.Report(done > seconds + 2 ? -1 : Math.Clamp(done / seconds, 0, 0.99));
            }
        proc.WaitForExit();
        ct.ThrowIfCancellationRequested();

        return (proc.ExitCode, lastError);
    }
}
