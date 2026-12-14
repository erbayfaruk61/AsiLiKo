using Windows.Devices.Enumeration;
using AsiLiKo.Module.BatteryMonitor.Constants;
using AsiLiKo.Module.BatteryMonitor.Models;

namespace AsiLiKo.Module.BatteryMonitor.Readers;

/// <summary>
/// Windows PnP Bluetooth pil özelliği üzerinden FreeBuds 5i, kulaklık, fare ve klavyeleri okur.
/// </summary>
public sealed class BluetoothDeviceReader : IDeviceReader
{
    public string Name => "Windows Bluetooth";

    private static readonly string[] RequestedProperties =
    [
        BatteryMonitorConstants.BluetoothBatteryPropertyKey,
        BatteryMonitorConstants.DeviceConnectedPropertyKey,
        BatteryMonitorConstants.BluetoothAepContainerPrefix,
        "System.ItemNameDisplay"
    ];

    public async Task<IReadOnlyList<BatteryDeviceInfo>> ReadAsync(CancellationToken cancellationToken)
    {
        var results = new List<BatteryDeviceInfo>();
        var connectedContainers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenByContainer = new Dictionary<string, BatteryDeviceInfo>(StringComparer.OrdinalIgnoreCase);

        try
        {
            string selector = "System.Devices.Present:=System.StructuredQueryType.Boolean#True";
            var devices = await DeviceInformation
                .FindAllAsync(selector, RequestedProperties, DeviceInformationKind.Device)
                .AsTask(cancellationToken);

            // 1. Geçiş: Aynı ContainerId altında bağlı (Connected=True) herhangi bir düğüm var mı topla
            foreach (var dev in devices)
            {
                if (cancellationToken.IsCancellationRequested) break;
                if (dev.Properties.TryGetValue(BatteryMonitorConstants.DeviceConnectedPropertyKey, out var connVal) &&
                    connVal is bool isConn && isConn &&
                    dev.Properties.TryGetValue(BatteryMonitorConstants.BluetoothAepContainerPrefix, out var cid) &&
                    cid is Guid g)
                {
                    connectedContainers.Add(g.ToString("N"));
                }
            }

            // 2. Geçiş: Pil özelliği taşıyan Bluetooth düğümlerini oku
            foreach (var dev in devices)
            {
                if (cancellationToken.IsCancellationRequested) break;

                if (!dev.Properties.TryGetValue(BatteryMonitorConstants.BluetoothBatteryPropertyKey, out var rawBattery) ||
                    rawBattery is null)
                {
                    continue;
                }

                int percent;
                try
                {
                    percent = Math.Clamp(Convert.ToInt32(rawBattery), 0, 100);
                }
                catch
                {
                    continue;
                }

                string name = CleanDeviceName(dev.Name);
                if (string.IsNullOrWhiteSpace(name)) continue;

                string? containerId = dev.Properties.TryGetValue(BatteryMonitorConstants.BluetoothAepContainerPrefix, out var cidObj) &&
                                      cidObj is Guid g2
                    ? g2.ToString("N")
                    : null;

                bool isConnected = false;
                if (containerId is not null && connectedContainers.Contains(containerId))
                {
                    isConnected = true;
                }
                else if (dev.Properties.TryGetValue(BatteryMonitorConstants.DeviceConnectedPropertyKey, out var connVal) &&
                         connVal is bool b)
                {
                    isConnected = b;
                }

                string dedupKey = containerId ?? name;
                if (seenByContainer.TryGetValue(dedupKey, out var existing))
                {
                    existing.IsConnected |= isConnected;
                    continue;
                }

                var info = new BatteryDeviceInfo
                {
                    Key = $"bt:{dedupKey}",
                    Name = name,
                    Kind = InferKind(name),
                    ConnectionVia = BatteryMonitorConstants.ViaBluetooth,
                    Percent = percent,
                    IsCharging = false,
                    IsConnected = isConnected,
                    SourceReader = Name
                };

                seenByContainer[dedupKey] = info;
                results.Add(info);
            }
        }
        catch
        {
            // Bluetooth servisi kapalıysa veya erişim yoksa sessizce boş dön
        }

        // Bağlı ama pil bilgisi göndermeyen klavye/fare/kulaklıkları da bilgi amaçlı listele
        try
        {
            await AddConnectedWithoutBatteryAsync(results, seenByContainer, cancellationToken);
        }
        catch
        {
            // AEP sorgusu desteklenmiyorsa atla
        }

        return results;
    }

    private const string ClassicBluetoothProtocol = "{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}";
    private const string LowEnergyProtocol = "{bb7bb05e-5972-42b5-94fc-76eaa7084d49}";
    private const string AepContainerId = "System.Devices.Aep.ContainerId";
    private const string AepCodMajor = "System.Devices.Aep.Bluetooth.Cod.Major";
    private const string AepCodMinor = "System.Devices.Aep.Bluetooth.Cod.Minor";
    private const string AepLeCategory = "System.Devices.Aep.Bluetooth.Le.Appearance.Category";
    private const string AepLeSubcategory = "System.Devices.Aep.Bluetooth.Le.Appearance.Subcategory";

    private async Task AddConnectedWithoutBatteryAsync(
        List<BatteryDeviceInfo> results,
        Dictionary<string, BatteryDeviceInfo> seenByContainer,
        CancellationToken ct)
    {
        string selector =
            $"(System.Devices.Aep.ProtocolId:=\"{ClassicBluetoothProtocol}\" OR System.Devices.Aep.ProtocolId:=\"{LowEnergyProtocol}\")" +
            " AND System.Devices.Aep.IsConnected:=System.StructuredQueryType.Boolean#True";

        var endpoints = await DeviceInformation
            .FindAllAsync(selector, [AepContainerId, AepCodMajor, AepCodMinor, AepLeCategory, AepLeSubcategory],
                DeviceInformationKind.AssociationEndpoint)
            .AsTask(ct);

        foreach (var ep in endpoints)
        {
            if (!ep.Properties.TryGetValue(AepContainerId, out var cidObj) || cidObj is not Guid cid) continue;
            string containerId = cid.ToString("N");
            if (seenByContainer.ContainsKey(containerId)) continue;

            string name = CleanDeviceName(ep.Name);
            if (string.IsNullOrWhiteSpace(name)) continue;

            DeviceKind? kind = ClassifyEndpoint(ep);
            if (kind is null) continue; // telefon, hoparlör vb. pil izleme dışı

            var info = new BatteryDeviceInfo
            {
                Key = $"bt:{containerId}",
                Name = name,
                Kind = kind.Value,
                ConnectionVia = BatteryMonitorConstants.ViaBluetooth,
                Percent = null,
                IsConnected = true,
                BatteryUnsupported = true,
                SourceReader = Name
            };
            seenByContainer[containerId] = info;
            results.Add(info);
        }
    }

    /// <summary>Bluetooth sınıf/görünüm bilgisinden giriş ve ses cihazlarını ayırt eder.</summary>
    private static DeviceKind? ClassifyEndpoint(DeviceInformation ep)
    {
        uint? Get(string key) => ep.Properties.TryGetValue(key, out var v) && v is not null
            ? Convert.ToUInt32(v)
            : null;

        // Klasik Bluetooth: ana sınıf 5 = çevre birimi, 4 = ses/görüntü
        uint? major = Get(AepCodMajor);
        uint? minor = Get(AepCodMinor);
        if (major == 5)
        {
            uint m = minor ?? 0;
            if ((m & 0x30) == 0x10) return DeviceKind.Keyboard;
            if ((m & 0x30) == 0x20) return DeviceKind.Mouse;
            if ((m & 0x30) == 0x30) return DeviceKind.Keyboard; // klavye + fare
            if ((m & 0x0F) is 1 or 2) return DeviceKind.Gamepad;
            return InferKind(ep.Name);
        }
        if (major == 4)
        {
            var k = InferKind(ep.Name);
            return k == DeviceKind.Earbuds ? k : DeviceKind.Headset;
        }

        // Bluetooth LE: görünüm kategorisi 0x0F = HID (klavye, fare, kumanda)
        uint? category = Get(AepLeCategory);
        if (category == 0x0F)
        {
            return Get(AepLeSubcategory) switch
            {
                1 => DeviceKind.Keyboard,
                2 => DeviceKind.Mouse,
                3 or 4 => DeviceKind.Gamepad,
                _ => InferKind(ep.Name)
            };
        }
        return null;
    }

    private static string CleanDeviceName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        string cleaned = raw.Trim();
        string[] suffixes = [" Hands-Free AG Audio", " Hands-Free AG", " Stereo", " Avrcp Transport", " LE"];
        foreach (var suffix in suffixes)
        {
            if (cleaned.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                cleaned = cleaned[..^suffix.Length].Trim();
        }
        return cleaned;
    }

    private static DeviceKind InferKind(string name)
    {
        if (name.Contains("FreeBuds", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("AirPods", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Buds", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Earbud", StringComparison.OrdinalIgnoreCase))
            return DeviceKind.Earbuds;

        if (name.Contains("Mouse", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Rival", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Dark Core", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Viper", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("DeathAdder", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("LIFT", StringComparison.OrdinalIgnoreCase))
            return DeviceKind.Mouse;

        if (name.Contains("Keyboard", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Klavye", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Keychron", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("AULA", StringComparison.OrdinalIgnoreCase))
            return DeviceKind.Keyboard;

        if (name.Contains("Xbox", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("DualSense", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Controller", StringComparison.OrdinalIgnoreCase))
            return DeviceKind.Gamepad;

        if (name.Contains("Headset", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Void", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Arctis", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Cloud", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Headphone", StringComparison.OrdinalIgnoreCase))
            return DeviceKind.Headset;

        return DeviceKind.Other;
    }
}
