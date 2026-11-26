namespace AsiLiKo.Module.BatteryMonitor.Constants;

/// <summary>
/// BatteryMonitor modülüne ait tüm sabitler.
/// </summary>
public static class BatteryMonitorConstants
{
    // Uygulama kimlikleri
    public const string ModuleId        = "battery-monitor";
    public const string SettingsFileName = "battery-monitor.json";

    // Varsayılan poll değerleri
    public const int DefaultPollIntervalSeconds  = 30;
    public const int MinPollIntervalSeconds      = 5;
    public const int MaxPollIntervalSeconds      = 120;

    // Pil eşik değerleri
    public const int DefaultLowBatteryThreshold      = 25;
    public const int MinLowBatteryThreshold          = 5;
    public const int MaxLowBatteryThreshold          = 50;
    public const int DefaultCriticalBatteryThreshold = 10;
    public const int MinCriticalBatteryThreshold     = 5;
    public const int MaxCriticalBatteryThreshold     = 30;

    // Tarihçe
    public const int MaxHistoryPoints = 30;
    public const int HidTimeoutMs     = 450;

    // Üretici (VID) kimlikleri
    public const ushort VendorCorsair        = 0x1B1C;
    public const ushort VendorSteelSeries    = 0x1038;
    public const ushort VendorLogitech       = 0x046D;
    public const ushort VendorRazer          = 0x1532;
    public const ushort VendorHyperXHp       = 0x03F0;
    public const ushort VendorHyperXKingston = 0x0951;
    public const ushort VendorSony           = 0x054C;
    public const ushort VendorMicrosoft      = 0x045E;
    public const ushort VendorGameSir        = 0x3537;

    // Bluetooth özellik anahtarları
    public const string BluetoothBatteryPropertyKey   = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    public const string DeviceConnectedPropertyKey    = "{83DA6326-97A6-4088-9453-A1923F573B29} 15";
    public const string BluetoothAepContainerPrefix   = "System.Devices.ContainerId";

    // Bağlantı türü metinleri
    public const string ViaReceiver24Ghz = "2.4 GHz Alıcı";
    public const string ViaBluetooth     = "Bluetooth";
    public const string ViaXboxWireless  = "Xbox Wireless / Bluetooth";
    public const string ViaUsbCable      = "USB Kablo";
    public const string ViaHid           = "USB HID";

    // Durum metinleri
    public const string StatusCharging      = "Şarj oluyor";
    public const string StatusFull          = "Tam dolu";
    public const string StatusConnected     = "Bağlı";
    public const string StatusDisconnected  = "Bağlı değil (Son bilinen)";
    public const string StatusNoDevices     = "Kablosuz cihaz bulunamadı";
}
