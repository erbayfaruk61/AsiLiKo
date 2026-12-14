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
    public static async Task<IReadOnlyList<DiagnosticDevice>> CollectAsync(
        IReadOnlyList<BatteryDeviceInfo> trackedDevices, CancellationToken ct = default)
    {
        var list = new List<DiagnosticDevice>();
        var trackedByName = trackedDevices
            .Where(d => d.IsConnected)
            .GroupBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        // 1) Bluetooth (eşleştirilmiş ve bağlı cihazlar)
        try
        {
            string selector =
                "(System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\" OR " +
                "System.Devices.Aep.ProtocolId:=\"{bb7bb05e-5972-42b5-94fc-76eaa7084d49}\")" +
                " AND System.Devices.Aep.IsConnected:=System.StructuredQueryType.Boolean#True";
            var endpoints = await DeviceInformation
                .FindAllAsync(selector, ["System.Devices.Aep.DeviceAddress", "System.Devices.Aep.ProtocolId"],
                    DeviceInformationKind.AssociationEndpoint)
                .AsTask(ct);

            foreach (var ep in endpoints)
            {
                if (string.IsNullOrWhiteSpace(ep.Name)) continue;
                bool isLe = ep.Properties.TryGetValue("System.Devices.Aep.ProtocolId", out var proto) &&
                            proto?.ToString()?.Contains("bb7bb05e", StringComparison.OrdinalIgnoreCase) == true;
                string address = ep.Properties.TryGetValue("System.Devices.Aep.DeviceAddress", out var a) ? a?.ToString() ?? "" : "";

                trackedByName.TryGetValue(ep.Name.Trim(), out var tracked);
                list.Add(new DiagnosticDevice
                {
                    Name = ep.Name.Trim(),
                    Kind = tracked is not null ? GenericHidBatteryReader.KindLabel(tracked.Kind) : "Bluetooth cihazı",
                    Connection = isLe ? "Bluetooth LE" : "Bluetooth",
                    Identifier = address,
                    Status = tracked switch
                    {
                        { Percent: not null } => DiagnosticStatus.BatteryRead,
                        _ => DiagnosticStatus.NoBatteryInfo
                    },
                    StatusText = tracked is { Percent: not null }
                        ? $"Pil %{tracked.Percent} ({tracked.SourceReader})"
                        : "Windows bu cihaz için pil bilgisi almıyor",
                });
            }
        }
        catch
        {
            // Bluetooth kapalı olabilir
        }

        // 2) HID aygıtları (USB alıcılar ve Bluetooth HID)
        IReadOnlyList<HidScanEntry> hid = [];
        try { hid = await Task.Run(() => HidBatteryScanner.ScanAll(), ct); }
        catch { /* yok say */ }

        foreach (var group in hid.GroupBy(HidBatteryScanner.GetDeviceGroupKey))
        {
            var entries = group.ToList();
            var first = entries[0];
            var kind = GenericHidBatteryReader.InferKind(entries);

            // Yalnızca giriş aygıtları ve pil alanı olanlar (sistem içi sanal HID'leri gizle)
            bool interesting = kind != DeviceKind.Other || entries.Any(e => e.BatteryFields.Count > 0);
            if (!interesting) continue;

            string name = entries.Select(e => e.ProductName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
                          ?? "(adsız HID aygıtı)";
            string manufacturer = entries.Select(e => e.Manufacturer).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "";
            var fields = entries.SelectMany(e => e.BatteryFields).ToList();

            int? percent = null;
            foreach (var e in entries.Where(e => e.BatteryFields.Count > 0))
            {
                try { percent = HidBatteryScanner.TryReadPercent(e); } catch { }
                if (percent.HasValue) break;
            }

            trackedByName.TryGetValue(name, out var tracked);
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
                Details = $"Koleksiyonlar: {usages} · Pil alanları: {fieldText}"
            });
        }

        return list
            .OrderBy(d => d.Status)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Destek istemek için kopyalanabilir düz metin rapor.</summary>
    public static string BuildTextReport(IReadOnlyList<DiagnosticDevice> devices, string appVersion)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"AsiLiKo {appVersion} — Cihaz Tanılama Raporu");
        sb.AppendLine($"Tarih: {DateTime.Now:dd.MM.yyyy HH:mm}  ·  Windows {Environment.OSVersion.Version}");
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
