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

                int? percent;
                try
                {
                    percent = BatteryValue.Percent(Convert.ToInt32(rawBattery));
                }
                catch
                {
                    continue;
                }
                if (percent is null) continue;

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

    // Bağlı cihaz listesini birkaç dakika sakla (pil taraması her 30 sn'de bir çalışıyor)
    private static readonly TimeSpan EndpointCacheDuration = TimeSpan.FromMinutes(3);
    private IReadOnlyList<ConnectedBluetoothDevice> _connectedCache = [];
    private DateTime _connectedCacheTime = DateTime.MinValue;

    private async Task AddConnectedWithoutBatteryAsync(
        List<BatteryDeviceInfo> results,
        Dictionary<string, BatteryDeviceInfo> seenByContainer,
        CancellationToken ct)
    {
        if (DateTime.UtcNow - _connectedCacheTime > EndpointCacheDuration)
        {
            _connectedCache = await BluetoothPeripherals.GetConnectedAsync(ct);
            _connectedCacheTime = DateTime.UtcNow;
        }

        foreach (var dev in _connectedCache)
        {
            if (dev.Kind is null) continue; // telefon, bilgisayar vb. pil izleme dışı
            string containerId = dev.ContainerId?.ToString("N") ?? $"addr{dev.Address:X12}";
            if (seenByContainer.ContainsKey(containerId)) continue;

            string name = CleanDeviceName(dev.Name);
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (results.Any(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))) continue;

            // Huawei/Honor kulaklıklar pili Windows'a her zaman bildirmez; kendi kanallarından sor
            var huawei = !dev.IsLowEnergy && HuaweiSppBattery.IsHuawei(name)
                ? await HuaweiSppBattery.ReadAsync(dev.Address, ct)
                : null;

            var info = new BatteryDeviceInfo
            {
                Key = $"bt:{containerId}",
                Name = name,
                Kind = dev.Kind == DeviceKind.Other ? InferKind(name) : dev.Kind.Value,
                ConnectionVia = BatteryMonitorConstants.ViaBluetooth,
                Percent = huawei?.Global,
                IsCharging = huawei?.Charging ?? false,
                IsConnected = true,
                BatteryUnsupported = huawei is null,
                SourceReader = Name
            };
            if (huawei is not null)
            {
                if (huawei.Left is int l) info.SubBatteries.Add(new SubBatteryInfo("Sol", l));
                if (huawei.Right is int r) info.SubBatteries.Add(new SubBatteryInfo("Sağ", r));
                if (huawei.Case is int c) info.SubBatteries.Add(new SubBatteryInfo("Kutu", c));
            }
            seenByContainer[containerId] = info;
            results.Add(info);
        }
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
