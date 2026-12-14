using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using AsiLiKo.Module.BatteryMonitor.Models;

namespace AsiLiKo.Module.BatteryMonitor.Readers;

/// <summary>Bağlı bir Bluetooth cihazı (klasik veya LE).</summary>
public sealed record ConnectedBluetoothDevice(
    string Name,
    Guid? ContainerId,
    bool IsLowEnergy,
    ulong Address,
    DeviceKind? Kind);

/// <summary>
/// Bağlı Bluetooth cihazlarını hızlıca listeler. Eşleştirme uç noktası (AEP) sorgusu yerine
/// cihaz seçicilerini kullanır: AEP sorgusu Bluetooth taramasını tetikleyip ~30 saniye sürebiliyor.
/// </summary>
public static class BluetoothPeripherals
{
    private const string ContainerIdKey = "System.Devices.ContainerId";

    public static async Task<IReadOnlyList<ConnectedBluetoothDevice>> GetConnectedAsync(CancellationToken ct)
    {
        var results = new List<ConnectedBluetoothDevice>();

        // Klasik Bluetooth
        try
        {
            var selector = BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected);
            var infos = await DeviceInformation.FindAllAsync(selector, [ContainerIdKey]).AsTask(ct);
            foreach (var info in infos)
            {
                try
                {
                    using var dev = await BluetoothDevice.FromIdAsync(info.Id).AsTask(ct);
                    if (dev is null) continue;
                    results.Add(new ConnectedBluetoothDevice(
                        dev.Name,
                        GetContainer(info),
                        false,
                        dev.BluetoothAddress,
                        ClassifyClassic(dev.ClassOfDevice)));
                }
                catch { /* tek cihaz hatası listeyi bozmasın */ }
            }
        }
        catch { /* Bluetooth kapalı olabilir */ }

        // Bluetooth LE
        try
        {
            var selector = BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected);
            var infos = await DeviceInformation.FindAllAsync(selector, [ContainerIdKey]).AsTask(ct);
            foreach (var info in infos)
            {
                try
                {
                    using var dev = await BluetoothLEDevice.FromIdAsync(info.Id).AsTask(ct);
                    if (dev is null) continue;
                    results.Add(new ConnectedBluetoothDevice(
                        dev.Name,
                        GetContainer(info),
                        true,
                        dev.BluetoothAddress,
                        ClassifyLe(dev.Appearance)));
                }
                catch { }
            }
        }
        catch { }

        return results;
    }

    private static Guid? GetContainer(DeviceInformation info)
        => info.Properties.TryGetValue(ContainerIdKey, out var v) && v is Guid g ? g : null;

    /// <summary>Klasik Bluetooth sınıfı: çevre birimi (klavye/fare/kumanda) veya ses cihazı.</summary>
    private static DeviceKind? ClassifyClassic(BluetoothClassOfDevice? cod)
    {
        if (cod is null) return null;
        return cod.MajorClass switch
        {
            BluetoothMajorClass.Peripheral => cod.MinorClass switch
            {
                BluetoothMinorClass.PeripheralJoystick or BluetoothMinorClass.PeripheralGamepad => DeviceKind.Gamepad,
                _ => ((int)cod.RawValue & 0xC0) switch
                {
                    0x40 => DeviceKind.Keyboard,
                    0x80 => DeviceKind.Mouse,
                    0xC0 => DeviceKind.Keyboard,
                    _ => DeviceKind.Other
                }
            },
            BluetoothMajorClass.AudioVideo => DeviceKind.Headset,
            _ => null // telefon, bilgisayar vb.
        };
    }

    /// <summary>LE görünüm kategorisi: 0x0F = HID (klavye, fare, kumanda).</summary>
    private static DeviceKind? ClassifyLe(BluetoothLEAppearance? appearance)
    {
        if (appearance is null) return null;
        if (appearance.Category == 0x0F)
        {
            return appearance.SubCategory switch
            {
                1 => DeviceKind.Keyboard,
                2 => DeviceKind.Mouse,
                3 or 4 => DeviceKind.Gamepad,
                _ => DeviceKind.Other
            };
        }
        if (appearance.Category is 0x29 or 0x21) return DeviceKind.Headset; // kulaklık / ses
        return null;
    }
}
