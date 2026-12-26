using System.Diagnostics;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AsiLiKo.Module.ScreenCapture.Services;

/// <summary>
/// Türkçe ↔ İngilizce çevrimdışı çeviri. translateLocally (MIT) ayrı bir program olarak çalıştırılır;
/// motor ve modeller uygulamayla dağıtılmaz, istenince kendi adreslerinden indirilir.
/// Modeller: tr-en Bergamot (CC-BY-SA-4.0), en-tr Mozilla Firefox çeviri modeli.
/// </summary>
public static class TranslateService
{
    private const string EngineUrl =
        "https://github.com/XapaJIaMnu/translateLocally/releases/download/latest/translateLocally.windows-2022.core-avx-i.exe";
    private const string EngineSha256 = "b7cb0f58369cc508812f049af8c07ed59f2340e8007d31ee672dcef450e53aa4";
    private const string TrEnUrl = "https://data.statmt.org/bergamot/models/tren/tren.student.tiny11.v1.d7728d17a313230a.tar.gz";
    private const string TrEnSha256 = "d7728d17a313230a7a12b99106c5d588c3ac7a65950211b2aac455b258ca0b30";
    private const string EnTrBaseUrl =
        "https://storage.googleapis.com/moz-fx-translations-data--303e-prod-translations-data/models/en-tr/spring-2024_LiFGeNrEQpKdNlziG2qP_A/exported/";

    // Özetler açılmış dosyalara aittir
    private static readonly (string File, string Sha)[] EnTrFiles =
    [
        ("model.entr.intgemm.alphas.bin", "ea3cd4ee09de190df265c78d84260e277a9a8a3ddff05eb55d72afe7fc0fdbf4"),
        ("lex.50.50.entr.s2t.bin", "3aba0be842bd4c192659c781e6fdce8eb9b2b1fff29a40d22f75da369d59f46f"),
        ("vocab.entr.spm", "a220363d60391f7ce3df8ec9785424dbc00c24d5786d1a4308cf8ca3ed3385c2")
    ];

    // Mozilla modeli motorun beklediği iki ayar dosyasıyla gelmiyor
    private const string EnTrConfig = """
        relative-paths: true
        models:
            - model.entr.intgemm.alphas.bin
        vocabs:
            - vocab.entr.spm
            - vocab.entr.spm
        shortlist:
            - lex.50.50.entr.s2t.bin
            - false
        beam-size: 1
        normalize: 1.0
        word-penalty: 0
        mini-batch: 16
        maxi-batch: 1000
        maxi-batch-sort: src
        workspace: 256
        max-length-factor: 2.0
        skip-cost: true
        gemm-precision: int8shiftAlphaAll
        """;
    private const string EnTrInfo =
        """{"modelName":"English-Turkish tiny","shortName":"en-tr-tiny","type":"tiny","src":"English","trg":"Turkish","version":1.0,"API":1.0}""";

    public static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AsiLiKo", "tools", "translate");

    private static string EnginePath => Path.Combine(Folder, "translateLocally.exe");
    private static string EnTrFolder => Path.Combine(Folder, "en-tr");

    // Motor en son yazılır: yarım kalan indirme kurulu sayılmaz
    public static bool IsInstalled => File.Exists(EnginePath);

    // OCR penceresi ile ayarlar aynı anda indirmeye kalkarsa dosyalar çakışmasın
    private static readonly SemaphoreSlim DownloadGate = new(1, 1);

    public static async Task DownloadAsync(IProgress<string>? progress = null, CancellationToken ct = default)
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

    private static async Task DownloadFilesAsync(IProgress<string>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(EnTrFolder);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };

        progress?.Report("Türkçe → İngilizce modeli indiriliyor (1/3)...");
        byte[] archive = await http.GetByteArrayAsync(TrEnUrl, ct);
        Verify(archive, TrEnSha256, "tr-en modeli");
        using (var gzip = new GZipStream(new MemoryStream(archive), CompressionMode.Decompress))
            await TarFile.ExtractToDirectoryAsync(gzip, Folder, overwriteFiles: true, ct);

        progress?.Report("İngilizce → Türkçe modeli indiriliyor (2/3)...");
        foreach (var (file, sha) in EnTrFiles)
        {
            using var gzip = new GZipStream(new MemoryStream(await http.GetByteArrayAsync(EnTrBaseUrl + file + ".gz", ct)), CompressionMode.Decompress);
            using var data = new MemoryStream();
            await gzip.CopyToAsync(data, ct);
            Verify(data.ToArray(), sha, file);
            await File.WriteAllBytesAsync(Path.Combine(EnTrFolder, file), data.ToArray(), ct);
        }
        await File.WriteAllTextAsync(Path.Combine(EnTrFolder, "config.intgemm8bitalpha.yml"), EnTrConfig, ct);
        await File.WriteAllTextAsync(Path.Combine(EnTrFolder, "model_info.json"), EnTrInfo, ct);

        progress?.Report("Çeviri motoru indiriliyor (3/3)...");
        byte[] engine = await http.GetByteArrayAsync(EngineUrl, ct);
        Verify(engine, EngineSha256, "çeviri motoru");
        await File.WriteAllBytesAsync(EnginePath + ".tmp", engine, ct);
        File.Move(EnginePath + ".tmp", EnginePath, overwrite: true);
    }

    public static async Task<string> TranslateAsync(string text, bool toEnglish, CancellationToken ct = default)
    {
        // Motor her satırı ayrı çevirir: ortasından bölünen cümleyi birleştir (sonraki satır küçük harfle başlıyorsa)
        string joined = Regex.Replace(text.Replace("\r\n", "\n"), @"(?<![.!?:;…\n])\n[ \t]*(?=\p{Ll})", " ");
        // Motor satır başı boşluklarını ve sütun aralıklarını korumaz: onları ayırıp yalnızca metni çevir
        // (çift indeksler metin, tek indeksler aynen geri konacak ayraç)
        string[] parts = Regex.Split(joined, @"(\n[ \t]*|[ \t]{3,}|^[ \t]+)");
        text = string.Join('\n', parts.Where((_, i) => i % 2 == 0));

        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var start = new ProcessStartInfo(EnginePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            // Motor modelleri çalışma klasöründe arar
            WorkingDirectory = Folder,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = utf8,
            StandardOutputEncoding = utf8
        };
        start.ArgumentList.Add("-m");
        start.ArgumentList.Add(toEnglish ? "tr-en-tiny" : "en-tr-tiny");

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Çeviri motoru başlatılamadı.");
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(ct);
            var error = process.StandardError.ReadToEndAsync(ct);
            await process.StandardInput.WriteAsync(text.AsMemory(), ct);
            process.StandardInput.Close();
            await process.WaitForExitAsync(ct);

            string result = (await output).TrimEnd();
            if (process.ExitCode != 0 || result.Length == 0)
                throw new InvalidOperationException($"Çeviri başarısız. {(await error).Trim()}");
            string[] translated = result.Replace("\r", "").Split('\n');
            for (int i = 0; i < parts.Length; i += 2)
                parts[i] = i / 2 < translated.Length ? translated[i / 2].Trim() : "";
            return string.Concat(parts).ReplaceLineEndings();
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
    }

    private static void Verify(byte[] data, string sha256, string name)
    {
        if (!Convert.ToHexString(SHA256.HashData(data)).Equals(sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"İndirilen {name} dosyasının özeti tutmuyor; dosya kullanılmadı.");
    }
}
