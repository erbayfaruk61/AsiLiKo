using AsiLiKo.Module.BatteryMonitor.Constants;

namespace AsiLiKo.Module.BatteryMonitor.Models;

/// <summary>
/// Desteklenen kablosuz cihaz kategorileri.
/// </summary>
public enum DeviceKind
{
    Mouse,
    Keyboard,
    Headset,
    Earbuds,
    Gamepad,
    Other
}

/// <summary>
/// Pil geçmişi grafiği (sparkline) için tek bir ölçüm noktası.
/// </summary>
public sealed record BatteryHistoryPoint(DateTime Timestamp, int Percent, bool IsCharging);

/// <summary>
/// Kulaklık/TWS gibi çoklu pil içeren cihazlar için alt pil bilgisi (Sol, Sağ, Kutu).
/// </summary>
public sealed record SubBatteryInfo(string Label, int Percent, bool IsCharging = false);

/// <summary>
/// Tek bir kablosuz cihazın anlık pil ve bağlantı durumunu temsil eder.
/// </summary>
public sealed class BatteryDeviceInfo
{
    public required string Key { get; init; }
    public required string Name { get; set; }
    public DeviceKind Kind { get; set; } = DeviceKind.Other;
    public string ConnectionVia { get; set; } = BatteryMonitorConstants.ViaHid;

    /// <summary>0..100 arası pil yüzdesi. Bilinmiyorsa null.</summary>
    public int? Percent { get; set; }

    /// <summary>Yüzde yerine metin gösterilmesi gereken durumlar (örn. XInput kaba seviye).</summary>
    public string? CoarseLevelText { get; set; }

    public bool IsCharging { get; set; }
    public bool IsConnected { get; set; } = true;
    public int? Millivolts { get; set; }
    public DateTime LastUpdated { get; set; } = DateTime.Now;
    public string SourceReader { get; set; } = string.Empty;

    public List<SubBatteryInfo> SubBatteries { get; } = [];
    public List<BatteryHistoryPoint> History { get; } = [];

    public string DisplayPercentText =>
        Percent.HasValue ? $"%{Percent.Value}" : (CoarseLevelText ?? "--");

    public string SubBatteriesText =>
        SubBatteries.Count == 0
            ? string.Empty
            : string.Join(" · ", SubBatteries.Select(b => $"{b.Label}: %{b.Percent}{(b.IsCharging ? "⚡" : string.Empty)}"));

    public string KindGlyph => Kind switch
    {
        DeviceKind.Mouse    => "\uE962",
        DeviceKind.Keyboard => "\uE765",
        DeviceKind.Headset  => "\uE7F6",
        DeviceKind.Earbuds  => "\uE95B",
        DeviceKind.Gamepad  => "\uE7FC",
        _                   => "\uE839"
    };

    public string StatusSummary
    {
        get
        {
            if (!IsConnected) return BatteryMonitorConstants.StatusDisconnected;
            if (IsCharging)   return Percent == 100 ? BatteryMonitorConstants.StatusFull : BatteryMonitorConstants.StatusCharging;
            return BatteryMonitorConstants.StatusConnected;
        }
    }
}
