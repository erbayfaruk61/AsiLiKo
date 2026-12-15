using AsiLiKo.Module.BatteryMonitor.Constants;

namespace AsiLiKo.Module.BatteryMonitor.Models;

/// <summary>
/// BatteryMonitor modülünün kullanıcı tercihlerini tutan ayar modeli.
/// </summary>
public sealed class BatteryMonitorSettings
{
    public int PollIntervalSeconds { get; set; } = BatteryMonitorConstants.DefaultPollIntervalSeconds;
    public int LowBatteryThreshold { get; set; } = BatteryMonitorConstants.DefaultLowBatteryThreshold;
    public int CriticalBatteryThreshold { get; set; } = BatteryMonitorConstants.DefaultCriticalBatteryThreshold;

    public bool EnableLowBatteryNotifications { get; set; } = true;
    public bool NotifyBatteryFull { get; set; } = true;
    public bool ShowDisconnectedDevices { get; set; } = false;
    public bool RememberLastCharge { get; set; } = true;
    public bool ShowTaskbarWidget { get; set; } = true;
    public bool ShowOnAllMonitors { get; set; } = false; // eski ayar; WidgetScreens boşken kullanılır
    /// <summary>Widget'ın gösterileceği ekranlar. Boşsa varsayılan: ana ekran; ShowTaskbarWidget kapalıysa hiçbiri.</summary>
    public List<string> WidgetScreens { get; set; } = [];

    public EnabledReaderFlags EnabledReaders { get; set; } = new();

    public Dictionary<string, string> CustomDeviceNames { get; set; } = [];
    public Dictionary<string, int> CustomLowThresholds { get; set; } = [];
    public HashSet<string> HiddenDeviceKeys { get; set; } = [];
    public HashSet<string> UntrackedDeviceKeys { get; set; } = [];
    public Dictionary<string, CachedDeviceState> CachedDevices { get; set; } = [];

    public int GetEffectiveLowThreshold(string deviceKey)
        => CustomLowThresholds.TryGetValue(deviceKey, out int t) ? t : LowBatteryThreshold;

    public string GetEffectiveName(string deviceKey, string rawName)
        => CustomDeviceNames.TryGetValue(deviceKey, out var custom) && !string.IsNullOrWhiteSpace(custom)
            ? custom
            : rawName;
}

/// <summary>
/// Hangi okuyucuların etkin olduğunu tutan flag grubu.
/// </summary>
public sealed class EnabledReaderFlags
{
    public bool Bluetooth   { get; set; } = true;
    public bool BleGatt     { get; set; } = true;
    public bool Logitech    { get; set; } = true;
    public bool Corsair     { get; set; } = true;
    public bool Razer       { get; set; } = true;
    public bool SteelSeries { get; set; } = true;
    public bool HyperX      { get; set; } = true;
    public bool Xbox        { get; set; } = true;
    public bool PlayStation { get; set; } = true;
    public bool GenericHid  { get; set; } = true;
}

/// <summary>
/// Cihazın son bilinen durumunu önbelleğe almak için kullanılır.
/// </summary>
public sealed class CachedDeviceState
{
    public string Name { get; set; } = string.Empty;
    public DeviceKind Kind { get; set; }
    public string ConnectionVia { get; set; } = string.Empty;
    public int? Percent { get; set; }
    public DateTime LastUpdated { get; set; }
    public DateTime? LastFullyCharged { get; set; }
}
