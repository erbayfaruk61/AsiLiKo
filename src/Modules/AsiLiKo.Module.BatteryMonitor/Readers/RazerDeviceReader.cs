using AsiLiKo.Module.BatteryMonitor.Constants;
using AsiLiKo.Module.BatteryMonitor.Models;

namespace AsiLiKo.Module.BatteryMonitor.Readers;

/// <summary>
/// Razer kablosuz kulaklık ve fareleri (BlackShark / Viper / DeathAdder) HID üzerinden okur.
/// </summary>
public sealed class RazerDeviceReader : IDeviceReader
{
    public string Name => "Razer HID";

    /// <summary>Fareler: ürün kimliği (kablolu ve alıcı) → ad ve ortak anahtar.</summary>
    private static readonly Dictionary<ushort, (string Name, ushort KeyId)> Mice = new()
    {
        [0x00A5] = ("Razer Viper V2 Pro", 0x00A6),
        [0x00A6] = ("Razer Viper V2 Pro", 0x00A6),
        [0x00B6] = ("Razer DeathAdder V3 Pro", 0x00B7),
        [0x00B7] = ("Razer DeathAdder V3 Pro", 0x00B7),
        [0x00C2] = ("Razer DeathAdder V3 Pro", 0x00B7),
        [0x00C3] = ("Razer DeathAdder V3 Pro", 0x00B7),
        [0x00C0] = ("Razer Viper V3 Pro", 0x00C1),
        [0x00C1] = ("Razer Viper V3 Pro", 0x00C1),
    };

    // Razer farelerinin 90 baytlık raporu (başındaki 1 bayt rapor kimliği ile 91)
    private const int MouseReportLength = 91;
    private const byte ClassPower = 0x07;
    private const byte CommandBattery = 0x80;
    private const byte CommandCharging = 0x84;
    private const byte StatusOk = 0x02;

    public Task<IReadOnlyList<BatteryDeviceInfo>> ReadAsync(CancellationToken cancellationToken)
    {
        return Task.Run<IReadOnlyList<BatteryDeviceInfo>>(() =>
        {
            var results = new List<BatteryDeviceInfo>();
            var collections = HidNative.EnumerateDevices(BatteryMonitorConstants.VendorRazer);
            var seenKeys = new HashSet<string>();

            foreach (var c in collections)
            {
                if (cancellationToken.IsCancellationRequested) break;

                if (Mice.TryGetValue(c.ProductId, out var mouse))
                {
                    if (c.FeatureReportLength != MouseReportLength ||
                        !c.DevicePath.Contains("mi_00", StringComparison.OrdinalIgnoreCase)) continue;
                    var info = TryReadMouse(c, mouse.Name, mouse.KeyId);
                    if (info is not null && seenKeys.Add(info.Key))
                        results.Add(info);
                    continue;
                }

                if (c.UsagePage < 0xFF00 || c.OutputReportLength <= 0 || c.InputReportLength <= 0) continue;

                // BlackShark V3 Pro (1532:0577) doğrudan HID sorgusu
                if (c.ProductId == 0x0577)
                {
                    var bs = TryReadBlackSharkV3(c);
                    if (bs is not null && seenKeys.Add(bs.Key))
                        results.Add(bs);
                }
            }

            return results;
        }, cancellationToken);
    }

    private BatteryDeviceInfo? TryReadMouse(HidCollectionInfo c, string name, ushort keyId)
    {
        // Pil 0..255 arasıdır; 0, uyuyan farede döndüğü için veri sayılmaz
        if (QueryMouse(c.DevicePath, CommandBattery) is not (> 0 and var raw)) return null;

        return new BatteryDeviceInfo
        {
            Key = $"razer:{keyId:X4}",
            Name = name,
            Kind = DeviceKind.Mouse,
            ConnectionVia = c.ProductId == keyId || c.ProductId == 0x00C3
                ? BatteryMonitorConstants.ViaReceiver24Ghz
                : BatteryMonitorConstants.ViaUsbCable,
            Percent = (int)Math.Round(raw * 100.0 / 255),
            IsCharging = QueryMouse(c.DevicePath, CommandCharging) == 1,
            IsConnected = true,
            SourceReader = Name
        };
    }

    private static int? QueryMouse(string path, byte command)
    {
        var response = HidNative.QueryFeature(path, BuildMouseRequest(command), 70);
        return response is not null && response[1] == StatusOk && response[7] == ClassPower && response[8] == command
            ? response[10]
            : null;
    }

    private static byte[] BuildMouseRequest(byte command)
    {
        var report = new byte[MouseReportLength];
        report[2] = 0x1F;          // işlem kimliği
        report[6] = 0x02;          // veri boyu
        report[7] = ClassPower;
        report[8] = command;
        for (int i = 3; i <= 88; i++) report[89] ^= report[i]; // sağlama
        return report;
    }

    private BatteryDeviceInfo? TryReadBlackSharkV3(HidCollectionInfo c)
    {
        using var handle = HidNative.OpenReadWrite(c.DevicePath);
        if (handle is null) return null;

        HidNative.Flush(handle);
        if (!HidNative.WriteReport(handle, [0x00, 0x02, 0x00, 0x83], c.OutputReportLength, 250))
            return null;

        var r = HidNative.ReadReport(handle, c.InputReportLength, 300);
        if (r is null || r.Length < 6) return null;

        int? percent = BatteryValue.Percent(r[4]);
        bool charging = r[5] != 0;

        return new BatteryDeviceInfo
        {
            Key = $"razer:{c.ProductId:X4}",
            Name = "Razer BlackShark V3 Pro",
            Kind = DeviceKind.Headset,
            ConnectionVia = BatteryMonitorConstants.ViaReceiver24Ghz,
            Percent = percent,
            IsCharging = charging,
            IsConnected = true,
            SourceReader = Name
        };
    }
}
