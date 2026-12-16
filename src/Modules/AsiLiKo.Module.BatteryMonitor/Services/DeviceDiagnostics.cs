using System.IO;
using System.Text;
using Windows.Devices.Enumeration;
using AsiLiKo.Module.BatteryMonitor.Models;
using AsiLiKo.Module.BatteryMonitor.Readers;

namespace AsiLiKo.Module.BatteryMonitor.Services;

public enum DiagnosticStatus
{
    BatteryRead,       // AsiLiKo pili okuyor
    BatteryNotRead,    // Pil alanı var ama okunamadı
    NoBatteryInfo,     // Cihaz pil bilgisi göndermiyor
    Info               // Bilgi amaçlı (ör. kablolu cihaz)
}

/// <summary>Tanılama ekranındaki tek satır.</summary>
public sealed class DiagnosticDevice
{
    public required string Name { get; init; }
    public required string Kind { get; init; }
    public required string Connection { get; init; }
    public string Identifier { get; init; } = string.Empty;
    public required DiagnosticStatus Status { get; init; }
    public required string StatusText { get; init; }
    public string Details { get; init; } = string.Empty;
}

/// <summary>
/// Bilgisayara bağlı Bluetooth ve HID cihazlarını, pil bilgisi gönderip göndermediğiyle
/// birlikte listeler. Bir cihaz Pil İzleyici'de görünmüyorsa sebebini burada görürüz;
/// yeni bir markaya destek eklemek için gereken VID/PID ve pil alanı bilgisi de buradan alınır.
/// </summary>
public static class DeviceDiagnostics
{
    /// <summary>Son taramanın adım süreleri (rapora eklenir; yavaşlık tespiti için).</summary>
    public static string LastTimings { get; private set; } = string.Empty;

    public static async Task<IReadOnlyList<DiagnosticDevice>> CollectAsync(
        IReadOnlyList<BatteryDeviceInfo> trackedDevices, CancellationToken ct = default)
    {
        var list = new List<DiagnosticDevice>();
        var trackedByName = trackedDevices
            .Where(d => d.IsConnected)
            .GroupBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var sw = System.Diagnostics.Stopwatch.StartNew();

        // 1) Bağlı Bluetooth cihazları
        try
        {
            var connected = await BluetoothPeripherals.GetConnectedAsync(ct);
            foreach (var bt in connected)
            {
                if (string.IsNullOrWhiteSpace(bt.Name)) continue;
                string name = bt.Name.Trim();
                trackedByName.TryGetValue(name, out var tracked);
                var kind = tracked?.Kind ?? bt.Kind;

                list.Add(new DiagnosticDevice
                {
                    Name = name,
                    Kind = kind is null ? "Diğer Bluetooth cihazı" : GenericHidBatteryReader.KindLabel(kind.Value),
                    Connection = bt.IsLowEnergy ? "Bluetooth LE" : "Bluetooth",
                    Identifier = FormatAddress(bt.Address),
                    Status = tracked is { Percent: not null } ? DiagnosticStatus.BatteryRead
                           : kind is null ? DiagnosticStatus.Info
                           : DiagnosticStatus.NoBatteryInfo,
                    StatusText = tracked is { Percent: not null }
                        ? $"Pil %{tracked.Percent} ({tracked.SourceReader})"
                        : kind is null
                            ? "Pil izleme kapsamı dışında (telefon, bilgisayar vb.)"
                            : "Windows bu cihaz için pil bilgisi almıyor",
                });
            }
        }
        catch
        {
            // Bluetooth kapalı olabilir
        }

        long btMs = sw.ElapsedMilliseconds;

        // HID taraması ve pil okuması arayüzü kilitlemesin: tamamı arka planda
        var hidRows = await Task.Run(() => CollectHid(trackedByName), ct);

        // Bluetooth cihazı HID listesinde de görünür: tek satırda birleştir (HID ayrıntıları korunur)
        foreach (var row in hidRows)
        {
            int btIndex = row.Connection.StartsWith("Bluetooth", StringComparison.Ordinal)
                ? list.FindIndex(b => string.Equals(b.Name, row.Name, StringComparison.OrdinalIgnoreCase))
                : -1;
            if (btIndex < 0) { list.Add(row); continue; }

            var bt = list[btIndex];
            list[btIndex] = new DiagnosticDevice
            {
                Name = bt.Name,
                Kind = row.Kind,
                Connection = bt.Connection,
                Identifier = $"{bt.Identifier} · {row.Identifier}",
                Status = bt.Status <= row.Status ? bt.Status : row.Status,
                StatusText = bt.Status <= row.Status ? bt.StatusText : row.StatusText,
                Details = row.Details
            };
        }
        LastTimings = $"Bluetooth {btMs} ms, HID {sw.ElapsedMilliseconds - btMs} ms";

        return list
            .OrderBy(d => d.Status)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Özel okuyucusu olan üreticiler ve okuyucu adları.</summary>
    private static readonly Dictionary<ushort, string> DedicatedReaders = new()
    {
        [0x046D] = "Logitech HID++",
        [0x1532] = "Razer HID",
        [0x1B1C] = "Corsair HID",
        [0x1038] = "SteelSeries HID",
        [0x03F0] = "HyperX HID",
        [0x0951] = "HyperX HID",
        [0x054C] = "PlayStation HID",
        [0x045E] = "Xbox / XInput",
    };

    /// <summary>HID ürün adı boşsa (çoğu Bluetooth LE cihazında) Windows'un verdiği cihaz adını kullan.</summary>
    private static string? TryGetWindowsName(string devicePath)
    {
        try
        {
            var task = DeviceInformation.CreateFromIdAsync(devicePath).AsTask();
            if (!task.Wait(800)) return null;
            string? n = task.Result?.Name?.Trim();
            return string.IsNullOrWhiteSpace(n) || n.StartsWith("HID", StringComparison.OrdinalIgnoreCase) ? null : n;
        }
        catch
        {
            return null;
        }
    }

    private static readonly string[] BuiltInPathMarkers = ["hid#pnp0c50", "hid#acpi", "hid#msft", "hid#elan", "hid#syna"];

    private static List<DiagnosticDevice> CollectHid(Dictionary<string, BatteryDeviceInfo> trackedByName)
    {
        var list = new List<DiagnosticDevice>();
        IReadOnlyList<HidScanEntry> hid = [];
        try { hid = HidBatteryScanner.ScanAll(); }
        catch { return list; }

        // Aynı cihazın farklı arayüzleri (ör. klavye + medya tuşları) tek satırda gösterilsin
        foreach (var group in hid.GroupBy(e => (e.VendorId, e.ProductId, e.Transport)))
        {
            var entries = group.ToList();
            var first = entries[0];
            var kind = GenericHidBatteryReader.InferKind(entries);

            // Yalnızca giriş aygıtları ve pil alanı olanlar (sürücülerin oluşturduğu sanal HID'leri gizle)
            if (entries.All(e => e.DevicePath.Contains("virtualdevice", StringComparison.OrdinalIgnoreCase))) continue;
            // Dizüstünün dahili dokunmatik yüzeyi/klavyesi (I2C/ACPI): pili yoktur, listeye girmesin
            // kısayol: yol adına bakıyor, yeni bir üretici kodu çıkarsa listeye eklenmeli
            if (entries.All(e => BuiltInPathMarkers.Any(m => e.DevicePath.Contains(m, StringComparison.OrdinalIgnoreCase)))) continue;
            bool interesting = kind != DeviceKind.Other || entries.Any(e => e.BatteryFields.Count > 0);
            if (!interesting) continue;

            string name = entries.Select(e => e.ProductName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
                          ?? entries.Select(e => TryGetWindowsName(e.DevicePath)).FirstOrDefault(n => n is not null)
                          ?? "(adı bildirilmeyen HID cihazı)";
            string manufacturer = entries.Select(e => e.Manufacturer).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "";
            var fields = entries.SelectMany(e => e.BatteryFields).ToList();

            int? percent = null;
            foreach (var e in entries.Where(e => e.BatteryFields.Count > 0))
            {
                try { percent = HidBatteryScanner.TryReadPercent(e); } catch { }
                if (percent.HasValue) break;
            }

            trackedByName.TryGetValue(name, out var tracked);
            DedicatedReaders.TryGetValue(first.VendorId, out var dedicatedReader);
            if (tracked is null && dedicatedReader is not null)
                tracked = trackedByName.Values.FirstOrDefault(t => t.SourceReader == dedicatedReader && t.Percent.HasValue);

            DiagnosticStatus status;
            string statusText;
            if (tracked is { Percent: not null })
            {
                status = DiagnosticStatus.BatteryRead;
                statusText = $"Pil %{tracked.Percent} ({tracked.SourceReader})";
            }
            else if (percent.HasValue)
            {
                status = DiagnosticStatus.BatteryRead;
                statusText = $"Pil %{percent} (Standart HID)";
            }
            else if (dedicatedReader is not null)
            {
                status = DiagnosticStatus.BatteryNotRead;
                statusText = $"Bu marka için özel okuyucu var ({dedicatedReader}) ama pil okunamadı. Kablolu cihazların pili yoktur; kablosuzsa cihaz kapalı/uykuda olabilir ya da model desteklenmiyor.";
            }
            else if (fields.Count > 0)
            {
                status = DiagnosticStatus.BatteryNotRead;
                statusText = "Pil alanı bildiriyor ama değer okunamadı";
            }
            else if (first.Transport == "USB" && kind is DeviceKind.Keyboard or DeviceKind.Mouse)
            {
                status = DiagnosticStatus.NoBatteryInfo;
                statusText = "Kablolu cihaz veya alıcısı pil bilgisi göndermiyor";
            }
            else
            {
                status = DiagnosticStatus.NoBatteryInfo;
                statusText = "Pil bilgisi göndermiyor";
            }

            var usages = string.Join(", ", entries
                .Select(e => $"{e.UsagePage:X2}/{e.Usage:X2}")
                .Distinct());
            var fieldText = fields.Count == 0
                ? "yok"
                : string.Join(", ", fields.Select(f =>
                    $"{(f.ReportType == 2 ? "Feature" : "Input")} #{f.ReportId} {f.UsagePage:X2}/{f.Usage:X2} [{f.LogicalMin}..{f.LogicalMax}]"));

            list.Add(new DiagnosticDevice
            {
                Name = string.IsNullOrWhiteSpace(manufacturer) || name.Contains(manufacturer, StringComparison.OrdinalIgnoreCase)
                    ? name
                    : $"{manufacturer} {name}",
                Kind = GenericHidBatteryReader.KindLabel(kind),
                Connection = first.Transport == "USB" ? "USB / 2.4 GHz alıcı" : first.Transport,
                Identifier = $"VID {first.VendorId:X4} · PID {first.ProductId:X4}",
                Status = status,
                StatusText = statusText,
                Details = $"Koleksiyonlar: {usages} · Pil alanları: {fieldText} · Yol: {ShortPath(first.DevicePath)}"
            });
        }

        return list;
    }

    private static string FormatAddress(ulong address)
    {
        var hex = address.ToString("X12");
        return string.Join(":", Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2)));
    }

    private static string ShortPath(string path)
    {
        // \\?\hid#vid_xxxx&pid_yyyy...#örnek#{guid} → ilk iki bölüm (kişisel bilgi içermez)
        var parts = path.Split('#');
        return parts.Length >= 2 ? $"{parts[0].TrimStart('\\', '?')}#{parts[1]}" : path;
    }

    /// <summary>Destek istemek için kopyalanabilir düz metin rapor.</summary>
    /// <summary>Raporu masaüstüne metin dosyası olarak kaydeder; dosyanın yolunu döner.</summary>
    public static string SaveReport(IReadOnlyList<DiagnosticDevice> devices, string appVersion)
    {
        string dir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string path = Path.Combine(dir, $"AsiLiKo_rapor_{Environment.MachineName}_{DateTime.Now:yyyyMMdd_HHmm}.txt");
        File.WriteAllText(path, BuildTextReport(devices, appVersion), Encoding.UTF8);
        return path;
    }

    public static string BuildTextReport(IReadOnlyList<DiagnosticDevice> devices, string appVersion)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"AsiLiKo {appVersion} — Cihaz Tanılama Raporu");
        sb.AppendLine($"Tarih: {DateTime.Now:dd.MM.yyyy HH:mm}  ·  Windows {Environment.OSVersion.Version}");
        if (!string.IsNullOrEmpty(LastTimings)) sb.AppendLine($"Tarama süresi: {LastTimings}");
        sb.AppendLine(new string('-', 60));
        foreach (var d in devices)
        {
            sb.AppendLine($"{d.Name}  [{d.Kind}, {d.Connection}]");
            if (!string.IsNullOrEmpty(d.Identifier)) sb.AppendLine($"  {d.Identifier}");
            sb.AppendLine($"  Durum: {d.StatusText}");
            if (!string.IsNullOrEmpty(d.Details)) sb.AppendLine($"  {d.Details}");
        }
        return sb.ToString();
    }
}
