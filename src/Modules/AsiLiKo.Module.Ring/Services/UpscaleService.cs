using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ImageMagick;

namespace AsiLiKo.Module.Ring.Services;

/// <summary>
/// Resmi yapay zekâ ile büyütür. Upscayl'ın komut satırı motoru (AGPL-3.0) ayrı bir program olarak
/// çalıştırılır; uygulamayla dağıtılmaz, istenince kendi sürüm sayfasından indirilir.
/// </summary>
public sealed class UpscaleService
{
    private const string EngineUrl =
        "https://github.com/upscayl/upscayl-ncnn/releases/download/20251207-174704/upscayl-bin-20251207-174704-windows.zip";
    private const string EngineSha256 = "1f0f65c5d2ade866555e2ac467d35952c35a47080a4060fe56a1ab028f67258a";
    private const string ModelBaseUrl = "https://raw.githubusercontent.com/upscayl/upscayl/v2.15.0/resources/models/";
    private const string Model = "upscayl-standard-4x";
    private const long MaxOutputPixels = 150_000_000;

    // Git dosya özetleri: indirilen model değiştirilmişse kullanılmaz
    private static readonly (string File, string Sha)[] ModelFiles =
    [
        (Model + ".param", "d14d62ebb815bdd522ed112e67695b3377f86ca0"),
        (Model + ".bin", "5cea94783710c25d6fffa9fe9b59999498aec3d4")
    ];

    public static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AsiLiKo", "tools", "upscayl");

    private static string EnginePath => Path.Combine(Folder, "upscayl-bin.exe");

    // Motor model klasörünün adının "models" olmasını şart koşuyor
    private static string ModelFolder => Path.Combine(Folder, "models");

    public static bool IsInstalled => File.Exists(EnginePath) && ModelFiles.All(m => File.Exists(Path.Combine(ModelFolder, m.File)));

    // İki yerden aynı anda indirilirse dosyalar çakışmasın
    private static readonly SemaphoreSlim DownloadGate = new(1, 1);

    public static async Task DownloadAsync(IProgress<double>? progress = null, CancellationToken ct = default)
    {
        await DownloadGate.WaitAsync(ct);
        try
        {
            if (!IsInstalled) await DownloadFilesAsync(progress, ct);
        }
        finally
        {
            DownloadGate.Release();
        }
    }

    private static async Task DownloadFilesAsync(IProgress<double>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(ModelFolder);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };

        byte[] zip = await http.GetByteArrayAsync(EngineUrl, ct);
        if (!Convert.ToHexString(SHA256.HashData(zip)).Equals(EngineSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("İndirilen motorun özeti tutmuyor; dosya kullanılmadı.");
        progress?.Report(10);

        using (var archive = new ZipArchive(new MemoryStream(zip)))
            foreach (var entry in archive.Entries.Where(e => e.Name.EndsWith(".exe") || e.Name.EndsWith(".dll")))
                entry.ExtractToFile(Path.Combine(Folder, entry.Name), overwrite: true);

        for (int i = 0; i < ModelFiles.Length; i++)
        {
            var (file, sha) = ModelFiles[i];
            byte[] data = await http.GetByteArrayAsync(ModelBaseUrl + file, ct);
            byte[] blob = [.. Encoding.ASCII.GetBytes($"blob {data.Length}\0"), .. data];
            if (!Convert.ToHexString(SHA1.HashData(blob)).Equals(sha, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"İndirilen {file} dosyasının özeti tutmuyor; dosya kullanılmadı.");
            await File.WriteAllBytesAsync(Path.Combine(ModelFolder, file), data, ct);
            progress?.Report(10 + 90.0 * (i + 1) / ModelFiles.Length);
        }
    }

    /// <param name="scale">2 ya da 4.</param>
    public async Task<string> UpscaleAsync(string source, int scale, int quality, string? targetDirectory,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (!IsInstalled)
            throw new FileNotFoundException("Büyütme motoru kurulu değil. Genel Ayarlar > Harici Araçlar bölümünden indirebilirsiniz.");

        string temp = Directory.CreateTempSubdirectory("asiliko_buyut_").FullName;
        try
        {
            string input = Path.Combine(temp, "girdi.png"), output = Path.Combine(temp, "cikti.png");
            bool alpha;
            // Motor HEIC gibi biçimleri okumaz ve döndürme bilgisini yok sayar: önce düz PNG'ye çevir
            using (var image = new MagickImage(source))
            {
                image.AutoOrient();
                if ((long)image.Width * image.Height * scale * scale > MaxOutputPixels)
                    throw new InvalidOperationException($"{Path.GetFileName(source)}: {scale}× büyütünce resim çok büyük oluyor. Daha küçük bir kat ya da resim seçin.");
                alpha = image.HasAlpha;
                image.Write(input, MagickFormat.Png);
            }

            await RunEngineAsync(["-i", input, "-o", output, "-m", ModelFolder, "-n", Model, "-z", "4",
                "-s", scale.ToString(), "-f", "png"], output, progress, ct);

            progress?.Report(1);

            string ext = Path.GetExtension(source).TrimStart('.').ToLowerInvariant();
            bool png = alpha || ext is "png" or "bmp" or "tif" or "tiff" or "gif";
            string target = FileNaming.UniqueFile(FileNaming.ResolveDirectory(source, targetDirectory),
                $"{Path.GetFileNameWithoutExtension(source)}_{scale}x", png ? "png" : "jpg");
            if (png)
            {
                File.Move(output, target);
            }
            else
            {
                using var result = new MagickImage(output);
                result.Quality = (uint)Math.Clamp(quality, 1, 100);
                result.Write(target, MagickFormat.Jpeg);
            }
            return target;
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    private static async Task RunEngineAsync(string[] args, string output, IProgress<double>? progress, CancellationToken ct)
    {
        var start = new ProcessStartInfo(EnginePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Büyütme motoru başlatılamadı.");
        string lastLine = "";
        try
        {
            while (await process.StandardError.ReadLineAsync(ct) is { } line)
            {
                var percent = Regex.Match(line, @"^(\d+(?:[.,]\d+)?)%");
                if (percent.Success)
                    progress?.Report(Math.Min(1, double.Parse(percent.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture) / 100));
                else if (line.Length > 0)
                    lastLine = line;
            }
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            throw;
        }

        // Ekran kartı Vulkan desteklemiyorsa motor hata kodu vermeden de çıkabiliyor
        if (process.ExitCode != 0 || !File.Exists(output))
            throw new InvalidOperationException($"Büyütme başarısız (Vulkan destekli ekran kartı gerekir). {lastLine}");
    }
}
