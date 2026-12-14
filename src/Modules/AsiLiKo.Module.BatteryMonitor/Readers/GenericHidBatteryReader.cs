using AsiLiKo.Module.BatteryMonitor.Constants;
using AsiLiKo.Module.BatteryMonitor.Models;

namespace AsiLiKo.Module.BatteryMonitor.Readers;

/// <summary>
/// Markadan bağımsız okuyucu: HID standardındaki pil alanını (Battery Strength vb.) bildiren
/// her USB alıcısını ve Bluetooth cihazını okur. Marka okuyucularının zaten desteklediği
/// üreticiler atlanır ki aynı cihaz iki kez görünmesin.
/// </summary>
public sealed class GenericHidBatteryReader : IDeviceReader
{
    public string Name => "Standart HID";

    /// <summary>Kendi özel okuyucusu olan üreticiler.</summary>
    private static readonly HashSet<ushort> VendorsWithDedicatedReader =
    [
        BatteryMonitorConstants.VendorLogitech,
        BatteryMonitorConstants.VendorRazer,
        BatteryMonitorConstants.VendorCorsair,
        BatteryMonitorConstants.VendorSteelSeries,
        BatteryMonitorConstants.VendorHyperXHp,
        BatteryMonitorConstants.VendorHyperXKingston,
        BatteryMonitorConstants.VendorSony,
        BatteryMonitorConstants.VendorMicrosoft
    ];

    public Task<IReadOnlyList<BatteryDeviceInfo>> ReadAsync(CancellationToken cancellationToken)
        => Task.Run(() => Read(cancellationToken), cancellationToken);

    private static IReadOnlyList<BatteryDeviceInfo> Read(CancellationToken ct)
    {
        var results = new List<BatteryDeviceInfo>();
        IReadOnlyList<HidScanEntry> all;
        try { all = HidBatteryScanner.ScanAll(); }
        catch { return results; }

        foreach (var group in all.GroupBy(HidBatteryScanner.GetDeviceGroupKey))
        {
            if (ct.IsCancellationRequested) break;

            var first = group.First();
            if (VendorsWithDedicatedReader.Contains(first.VendorId)) continue;

            int? percent = null;
            foreach (var entry in group.Where(e => e.BatteryFields.Count > 0))
            {
                try { percent = HidBatteryScanner.TryReadPercent(entry); }
                catch { percent = null; }
                if (percent.HasValue) break;
            }
            if (!percent.HasValue) continue;

            string name = group.Select(e => e.ProductName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
                          ?? $"HID cihazı {first.VendorId:X4}:{first.ProductId:X4}";

            results.Add(new BatteryDeviceInfo
            {
                Key = $"hid:{first.VendorId:X4}:{first.ProductId:X4}",
                Name = name,
                Kind = InferKind(group),
                ConnectionVia = first.Transport switch
                {
                    "Bluetooth" or "Bluetooth LE" => BatteryMonitorConstants.ViaBluetooth,
                    _ => BatteryMonitorConstants.ViaReceiver24Ghz
                },
                Percent = Math.Clamp(percent.Value, 0, 100),
                IsConnected = true,
                SourceReader = "Standart HID"
            });
        }
        return results;
    }

    /// <summary>Aygıtın üst düzey koleksiyonlarına bakarak türünü tahmin eder.</summary>
    public static DeviceKind InferKind(IEnumerable<HidScanEntry> collections)
    {
        var list = collections.ToList();
        bool Has(ushort page, ushort usage) => list.Any(c => c.UsagePage == page && c.Usage == usage);

        if (Has(0x01, 0x05) || Has(0x01, 0x04)) return DeviceKind.Gamepad;   // Gamepad / Joystick
        if (list.Any(c => c.UsagePage == 0x0B)) return DeviceKind.Headset;  // Telephony (kulaklık düğmeleri)
        if (Has(0x01, 0x06) && !Has(0x01, 0x02)) return DeviceKind.Keyboard;
        if (Has(0x01, 0x02) && !Has(0x01, 0x06)) return DeviceKind.Mouse;
        if (Has(0x01, 0x06)) return DeviceKind.Keyboard;                    // klavye + fare alıcısı
        return DeviceKind.Other;
    }

    /// <summary>Tanılama ekranı için tür adı.</summary>
    public static string KindLabel(DeviceKind kind) => kind switch
    {
        DeviceKind.Keyboard => "Klavye",
        DeviceKind.Mouse => "Fare",
        DeviceKind.Headset => "Kulaklık",
        DeviceKind.Earbuds => "Kulak içi kulaklık",
        DeviceKind.Gamepad => "Oyun kumandası",
        _ => "Diğer"
    };
}
