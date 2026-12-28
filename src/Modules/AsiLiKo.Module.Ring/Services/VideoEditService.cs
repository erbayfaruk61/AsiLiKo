using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace AsiLiKo.Module.Ring.Services;

/// <param name="Width">Görüntülendiği yöndeki genişlik.</param>
/// <param name="Rotation">Kayıtlı karenin doğru durması için saat yönünde döndürüleceği açı (0, 90, 180, 270).</param>
public sealed record VideoInfo(double Duration, int Width, int Height, bool HasAudio, int Rotation = 0);

/// <summary>Kesilecek bölüm (saniye).</summary>
public sealed record VideoSegment(double Start, double End)
{
    public double Length => End - Start;
}

/// <summary>Kenardan kırpma, kaynak videonun pikselleriyle.</summary>
public sealed record VideoCrop(int X, int Y, int Width, int Height);

/// <summary>Ses kaydırma (saniye). Artı değer sesi geciktirir; <c>Drift</c> videonun her saniyesinde eklenen gecikmedir.</summary>
public sealed record AudioSync(double Offset, double Drift = 0)
{
    public double At(double time) => Offset + Drift * time;

    public bool IsZero => Math.Abs(Offset) < 0.001 && Math.Abs(Drift) < 0.000001;

    /// <summary>Videonun iki anında doğru görülen gecikmeden, aradaki farkı tüm videoya yayar.</summary>
    public static AudioSync Through(double time1, double delay1, double time2, double delay2)
    {
        double drift = Math.Clamp((delay2 - delay1) / (time2 - time1), -0.1, 0.1);
        return new AudioSync(delay1 - drift * time1, drift);
    }
}

/// <param name="Segments">Boşsa videonun tamamı.</param>
/// <param name="ShortSide">Kısa kenarın en fazla kaç piksel olacağı (720 = 720p); video bundan küçükse büyütülmez.</param>
/// <param name="MaxMegabytes">Çıktının geçmemesi gereken boyut.</param>
/// <param name="Lossless">Yeniden kodlamadan keser: çok hızlı, ama kesim en yakın anahtar kareye kayar.</param>
public sealed record VideoEditRequest(
    string Source,
    IReadOnlyList<VideoSegment> Segments,
    bool Join = true,
    VideoCrop? Crop = null,
    int? ShortSide = null,
    int? MaxMegabytes = null,
    bool Lossless = false,
    string? TargetDirectory = null,
    string Suffix = "kesit",
    AudioSync? Sync = null,
    bool AutoSize = false);

/// <summary>Videodan bölüm alma, kırpma, küçültme ve boyuta sığdırma (FFmpeg ile).</summary>
public sealed class VideoEditService(string ffmpegPath)
{
    private const int MinVideoBitrate = 100_000;

    /// <summary>VCD dosyası (.dat): ses, dosyadaki zaman bilgisine göre hizalanır.</summary>
    public static bool IsDat(string path) => Path.GetExtension(path).Equals(".dat", StringComparison.OrdinalIgnoreCase);

    private const string CopyPrefix = "asiliko_vcd_";
    private readonly ConcurrentDictionary<string, Lazy<Task<string>>> _copies = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// VCD'de (.dat) ortaya atlayınca görüntünün zamanı yarım saniye kayabiliyor. Bu yüzden bir kez,
    /// yeniden kodlamadan aranabilir geçici bir kopya çıkarılır ve işlemler onun üzerinden yapılır.
    /// </summary>
    private async Task<string> ReadableAsync(string path)
    {
        if (!IsDat(path)) return path;
        var copy = _copies.GetOrAdd(path, source => new Lazy<Task<string>>(async () =>
        {
            foreach (var old in Directory.GetFiles(Path.GetTempPath(), CopyPrefix + "*.mkv"))
                if (File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-1)) TryDelete(old);
            string target = Path.Combine(Path.GetTempPath(), $"{CopyPrefix}{Guid.NewGuid():N}.mkv");
            try
            {
                await RunCheckedAsync(["-fflags", "+genpts", "-i", source, "-map", "0:v:0", "-map", "0:a?", "-c", "copy", target],
                    1, null, CancellationToken.None);
                return target;
            }
            catch
            {
                TryDelete(target);
                throw;
            }
        }));
        try
        {
            return await copy.Value;
        }
        catch
        {
            _copies.TryRemove(path, out _); // sonraki deneme yeniden kopyalasın
            throw;
        }
    }

    /// <summary>Geçici VCD kopyalarını siler.</summary>
    public void Cleanup()
    {
        foreach (var copy in _copies.Values)
            if (copy.IsValueCreated && copy.Value.IsCompletedSuccessfully) TryDelete(copy.Value.Result);
        _copies.Clear();
    }

    private static void TryDelete(string file)
    {
        // Kullanımdaysa bir sonraki temizlikte silinir
        try { File.Delete(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Çıktı klasörü. Kaynak CD/DVD'deyse yanına yazılamaz; Videolar klasörü kullanılır.</summary>
    public static string OutputFolder(string source, string? targetDirectory)
    {
        if (!string.IsNullOrEmpty(targetDirectory) && Directory.Exists(targetDirectory)) return targetDirectory;
        string full = Path.GetFullPath(source);
        if (full is [_, ':', ..] && new DriveInfo(full[..1]).DriveType == DriveType.CDRom)
            return Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        return Path.GetDirectoryName(full)!;
    }

    /// <summary>Kaydetmeyle aynı ses ayarını kullanan kısa ön izleme parçası.</summary>
    public async Task RenderPreviewAsync(string source, VideoInfo info, double start, double seconds, AudioSync sync,
        string target, CancellationToken ct)
    {
        var segment = new VideoSegment(start, Math.Min(start + seconds, info.Duration));
        var request = new VideoEditRequest(source, [segment], ShortSide: 480, Sync: sync);
        var input = BuildInput(request, await ReadableAsync(source), info, [segment]);
        await RunCheckedAsync([.. input, "-c:v", "libx264", "-preset", "ultrafast", "-crf", "23", "-c:a", "aac", "-b:a", "160k", target],
            segment.Length, null, ct);
    }

    public async Task<VideoInfo> ProbeAsync(string path, CancellationToken ct = default)
    {
        // ffprobe indirilmiyor; ffmpeg -i bilgiyi hata akışına yazar
        var (_, log) = await RunAsync(["-hide_banner", "-i", await ReadableAsync(path)], null, ct);

        var duration = Regex.Match(log, @"Duration: (\d+):(\d+):(\d+(?:\.\d+)?)");
        var video = Regex.Matches(log, @"Stream #.*?: Video: .*")
            .Select(m => m.Value)
            .FirstOrDefault(line => !line.Contains("attached pic"));
        var size = video is null ? Match.Empty : Regex.Match(video, @", (\d{2,5})x(\d{2,5})");
        if (!duration.Success || !size.Success)
            throw new InvalidOperationException($"{Path.GetFileName(path)}: video bilgisi okunamadı.");

        int width = int.Parse(size.Groups[1].Value), height = int.Parse(size.Groups[2].Value);
        // Telefon videoları yan kaydedilip döndürme bilgisiyle gösterilir; FFmpeg çözerken döndürür
        // "rotation of" saat yönünün tersini, eski "rotate" etiketi saat yönünü gösterir
        var matrix = Regex.Match(log, @"rotation of (-?\d+)");
        var tag = Regex.Match(log, @"rotate\s*:\s*(-?\d+)");
        int rotation = matrix.Success ? -int.Parse(matrix.Groups[1].Value)
            : tag.Success ? int.Parse(tag.Groups[1].Value) : 0;
        rotation = (rotation % 360 + 360) % 360;
        if (rotation is 90 or 270) (width, height) = (height, width);

        double seconds = int.Parse(duration.Groups[1].Value) * 3600 + int.Parse(duration.Groups[2].Value) * 60
                         + double.Parse(duration.Groups[3].Value, CultureInfo.InvariantCulture);
        return new VideoInfo(seconds, width, height, Regex.IsMatch(log, @"Stream #.*?: Audio:"), rotation);
    }

    /// <summary>Ön izleme için tek kare (PNG); çıktıyla aynı yönde, döndürülmüş olarak.</summary>
    public async Task<byte[]> GetFrameAsync(string path, double seconds, CancellationToken ct = default)
    {
        string file = Path.Combine(Path.GetTempPath(), $"asiliko_kare_{Guid.NewGuid():N}.png");
        try
        {
            await RunCheckedAsync(["-ss", Number(seconds), "-i", await ReadableAsync(path), "-frames:v", "1",
                "-vf", "scale='min(1280,iw)':-2", file], 1, null, ct);
            return await File.ReadAllBytesAsync(file, ct);
        }
        finally
        {
            File.Delete(file);
        }
    }

    public async Task<List<string>> ExportAsync(VideoEditRequest request, IProgress<double>? progress = null, CancellationToken ct = default,
        Action<string>? engine = null)
    {
        var info = await ProbeAsync(request.Source, ct);
        var segments = request.Segments.Count > 0
            ? request.Segments
            : [new VideoSegment(0, info.Duration)];
        if (segments.Any(s => s.Start < 0 || s.Length <= 0))
            throw new ArgumentException("Bölümün bitişi başlangıcından sonra olmalı.");

        var groups = request.Join
            ? [segments]
            : segments.Select(s => (IReadOnlyList<VideoSegment>)[s]).ToList();
        var outputs = new List<string>();
        for (int i = 0; i < groups.Count; i++)
        {
            int index = i;
            var sub = progress is null ? null : new Relay(v => progress.Report((index + v) / groups.Count));
            // .dat uzantısına kopyalanamaz; VCD'nin içindeki biçim zaten MPEG
            string extension = !request.Lossless ? ".mp4" : IsDat(request.Source) ? ".mpg" : Path.GetExtension(request.Source);
            string target = UniquePath(request, extension);
            try
            {
                if (request.Lossless)
                {
                    engine?.Invoke("Kopya");
                    await CopyAsync(await ReadableAsync(request.Source), groups[i], target, sub, ct);
                }
                else await EncodeAsync(request, info, groups[i], target, sub, engine, ct);
            }
            catch
            {
                if (File.Exists(target)) File.Delete(target); // yarım dosya kalmasın
                throw;
            }
            outputs.Add(target);
        }
        progress?.Report(1);
        return outputs;
    }

    // ── Yeniden kodlayarak ────────────────────────────────────────────────

    private async Task EncodeAsync(VideoEditRequest request, VideoInfo info, IReadOnlyList<VideoSegment> segments,
        string target, IProgress<double>? progress, Action<string>? engine, CancellationToken ct)
    {
        double seconds = segments.Sum(s => s.Length);
        // Uzun videoda aynı boyuta küçük çözünürlük daha temiz görüntü verir
        if (request is { AutoSize: true, MaxMegabytes: int limitMb, ShortSide: int wanted })
        {
            double bitrate = limitMb * 8_000_000.0 / seconds;
            request = request with { ShortSide = Math.Min(wanted, bitrate < 300_000 ? 360 : bitrate < 700_000 ? 480 : wanted) };
        }
        var input = BuildInput(request, await ReadableAsync(request.Source), info, segments);
        string[] cpu = ["-c:v", "libx264", "-preset", "medium"];

        if (request.MaxMegabytes is not int megabytes)
        {
            await EncodeFastAsync(input, 23, [.. cpu, "-crf", "21"], ["-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart", target],
                seconds, progress, engine, ct);
            return;
        }

        long limit = megabytes * 1_000_000L; // MB'ı milyon sayan yerlerde de sınırın altında kalsın
        double totalBitrate = limit * 8 * 0.95 / seconds; // %5 kapsayıcı payı
        int audio = !info.HasAudio ? 0 : totalBitrate > 1_000_000 ? 128_000 : totalBitrate > 400_000 ? 96_000 : 48_000;
        int video = (int)Math.Min(totalBitrate - audio, 40_000_000);
        if (video < MinVideoBitrate)
            throw new InvalidOperationException($"Bu süre {megabytes} MB'a sığmaz. Daha kısa bir bölüm seçin ya da sınırı büyütün.");

        string[] audioArgs = info.HasAudio ? ["-c:a", "aac", "-b:a", audio.ToString()] : [];

        // Önce normal kalite: kısa videolar gereksiz yere sınıra kadar şişmesin
        string[] cap = ["-maxrate", video.ToString(), "-bufsize", (video * 2L).ToString()];
        await EncodeFastAsync(input, 23, [.. cpu, "-crf", "23"], [.. cap, .. audioArgs, "-movflags", "+faststart", target],
            seconds, Part(progress, 0, 0.5), engine, ct);
        if (new FileInfo(target).Length <= limit) return;

        // Sığmadıysa hedef bit hızıyla iki geçiş; boyutu tutturmak için işlemciyle
        engine?.Invoke("CPU");
        input.AddRange(cpu);
        string passLog = Path.Combine(Path.GetTempPath(), $"asiliko_pass_{Guid.NewGuid():N}");
        try
        {
            for (int attempt = 0; attempt < 2; attempt++, video = (int)(video * 0.9))
            {
                string[] rate = ["-b:v", video.ToString(), "-passlogfile", passLog];
                await RunCheckedAsync([.. input, .. rate, "-pass", "1", .. audioArgs, "-f", "null", "-"], seconds, Part(progress, 0.5, 0.2), ct);
                await RunCheckedAsync([.. input, .. rate, "-pass", "2", .. audioArgs, "-movflags", "+faststart", target],
                    seconds, Part(progress, 0.7, 0.3), ct);
                if (new FileInfo(target).Length <= limit) return;
            }
            throw new InvalidOperationException($"Video {megabytes} MB'ın altına indirilemedi. Daha küçük çözünürlük seçin.");
        }
        finally
        {
            foreach (var file in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(passLog) + "*"))
                File.Delete(file);
        }
    }

    /// <summary>Önce ekran kartıyla kodlar; kart yoksa ya da hata verirse <paramref name="cpu"/> ayarlarıyla işlemciyle.</summary>
    private async Task EncodeFastAsync(List<string> input, int quality, string[] cpu, string[] output, double seconds,
        IProgress<double>? progress, Action<string>? engine, CancellationToken ct)
    {
        // Ad, kodlayıcı gerçekten çıktı üretmeye başlayınca bildirilir (açılamayan kart sayılmaz)
        Relay Working(string name) => new(v =>
        {
            if (v > 0) engine?.Invoke(name);
            progress?.Report(v);
        });

        foreach (var (name, args) in FfmpegService.GpuEncoders(quality))
        {
            try
            {
                await RunCheckedAsync([.. input, .. args.Split(' '), .. output], seconds, Working(name), ct);
                return;
            }
            catch (InvalidOperationException) { } // sıradaki kodlayıcı; gerçek hata işlemci denemesinde görünür
        }
        await RunCheckedAsync([.. input, .. cpu, .. output], seconds, Working("CPU"), ct);
    }

    /// <summary>Girdiler ve süzgeç grafiği; hem kaydetme hem ön izleme bunu kullanır.</summary>
    private static List<string> BuildInput(VideoEditRequest request, string file, VideoInfo info, IReadOnlyList<VideoSegment> segments)
    {
        var input = new List<string>();
        foreach (var s in segments)
            input.AddRange(["-ss", Number(s.Start), "-t", Number(s.Length), "-i", file]);

        var sync = request.Sync ?? new AudioSync(0);
        bool fixAudio = info.HasAudio && (!sync.IsZero || IsDat(request.Source));
        var graph = new List<string>();
        var audio = segments.Select((_, i) => $"[{i}:a:0]").ToList();
        if (fixAudio)
        {
            // Kaydırılan ses aynı dosyadan ayrı bir girdi olarak, kendi aralığından okunur
            for (int i = 0; i < segments.Count; i++)
            {
                var s = segments[i];
                double from = s.Start - sync.At(s.Start), to = s.End - sync.At(s.End);
                input.AddRange(["-ss", Number(Math.Max(0, from)), "-t", Number(Math.Max(0.001, to - Math.Max(0, from))), "-i", file]);

                var chain = new List<string> { "aresample=async=1" };
                if (sync.Drift != 0) chain.Add("atempo=" + (1 - sync.Drift).ToString("0.########", CultureInfo.InvariantCulture));
                // Ses dosyanın başından önceye düşüyorsa aradaki boşluk sessizlikle doldurulur
                if (from < 0) chain.Add($"adelay={(long)(-from / (1 - sync.Drift) * 1000)}:all=1");
                chain.Add($"apad,atrim=duration={Number(s.Length)}");
                graph.Add($"[{segments.Count + i}:a:0]{string.Join(",", chain)}[a{i}]");
                audio[i] = $"[a{i}]";
            }
        }

        string videoSource = "[0:v:0]", audioMap = fixAudio ? "[a0]" : "0:a:0";
        if (segments.Count > 1)
        {
            var parts = string.Concat(segments.Select((_, i) => info.HasAudio ? $"[{i}:v:0]{audio[i]}" : $"[{i}:v:0]"));
            graph.Add($"{parts}concat=n={segments.Count}:v=1:a={(info.HasAudio ? "1[jv][a]" : "0[jv]")}");
            videoSource = "[jv]";
            audioMap = "[a]";
        }

        var filters = new List<string>();
        if (request.Crop is { } c) filters.Add($"crop={c.Width}:{c.Height}:{c.X}:{c.Y}");
        if (request.ShortSide is int side)
            filters.Add($"scale=w='if(gt(iw,ih),-2,min({side},iw))':h='if(gt(iw,ih),min({side},ih),-2)'");
        filters.Add("scale=trunc(iw/2)*2:trunc(ih/2)*2"); // H.264 tek sayılı kenarı kabul etmez
        filters.Add("format=yuv420p");
        graph.Add($"{videoSource}{string.Join(",", filters)}[v]");

        input.AddRange(["-filter_complex", string.Join(";", graph), "-map", "[v]"]);
        if (info.HasAudio) input.AddRange(["-map", audioMap]);
        return input;
    }

    // ── Kayıpsız (kopyalayarak) ───────────────────────────────────────────

    private async Task CopyAsync(string source, IReadOnlyList<VideoSegment> segments, string target,
        IProgress<double>? progress, CancellationToken ct)
    {
        var temp = Directory.CreateTempSubdirectory("asiliko_video_").FullName;
        try
        {
            var parts = new List<string>();
            for (int i = 0; i < segments.Count; i++)
            {
                var s = segments[i];
                string part = segments.Count == 1 ? target : Path.Combine(temp, $"{i}{Path.GetExtension(target)}");
                await RunCheckedAsync(["-ss", Number(s.Start), "-i", source, "-t", Number(s.Length), "-map", "0:v:0", "-map", "0:a?",
                    "-c", "copy", "-avoid_negative_ts", "make_zero", part], s.Length,
                    Part(progress, (double)i / segments.Count, 1.0 / segments.Count), ct);
                parts.Add(part);
            }
            if (segments.Count == 1) return;

            string list = Path.Combine(temp, "liste.txt");
            await File.WriteAllLinesAsync(list, parts.Select(p => $"file '{p.Replace("'", @"'\''")}'"), ct);
            await RunCheckedAsync(["-f", "concat", "-safe", "0", "-i", list, "-map", "0", "-c", "copy", target],
                segments.Sum(s => s.Length), null, ct);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    // ── FFmpeg çalıştırma ─────────────────────────────────────────────────

    private async Task RunCheckedAsync(IEnumerable<string> args, double seconds, IProgress<double>? progress, CancellationToken ct)
    {
        var time = progress is null ? null : new Relay(t => progress.Report(Math.Clamp(t / seconds, 0, 1)));
        var (code, log) = await RunAsync(["-y", "-hide_banner", "-nostats", "-progress", "pipe:1", .. args], time, ct);
        if (code != 0)
            throw new InvalidOperationException($"FFmpeg hatası (kod {code}): {log.TrimEnd().Split('\n').LastOrDefault()?.Trim()}");
    }

    private async Task<(int Code, string Log)> RunAsync(IEnumerable<string> args, IProgress<double>? time, CancellationToken ct)
    {
        var start = new ProcessStartInfo(ffmpegPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("FFmpeg başlatılamadı.");
        var log = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            while (await process.StandardOutput.ReadLineAsync(ct) is { } line)
                if (line.StartsWith("out_time_us=") && long.TryParse(line.AsSpan(12), out long microseconds))
                    time?.Report(microseconds / 1_000_000.0);
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            // PATH'teki ffmpeg bir ara başlatıcı olabilir; asıl süreç de kapanmazsa dosyayı tutmaya devam eder
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            await log; // hata akışı kapandıysa süreç ağacı dosyaları bırakmıştır
            throw;
        }
        return (process.ExitCode, await log);
    }

    // ── Yardımcılar ───────────────────────────────────────────────────────

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string UniquePath(VideoEditRequest request, string extension)
    {
        string dir = OutputFolder(request.Source, request.TargetDirectory);
        string name = $"{Path.GetFileNameWithoutExtension(request.Source)}_{request.Suffix}";
        string path = Path.Combine(dir, name + extension);
        for (int i = 1; File.Exists(path); i++) path = Path.Combine(dir, $"{name}_{i}{extension}");
        return path;
    }

    private static Relay? Part(IProgress<double>? parent, double from, double width) =>
        parent is null ? null : new Relay(v => parent.Report(from + v * width));

    /// <summary>Progress&lt;T&gt;'den farklı olarak sırayı bozmadan, anında iletir.</summary>
    private sealed class Relay(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
