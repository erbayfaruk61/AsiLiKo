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
    public DateTime? LastFullyCharged { get; set; }
    public string SourceReader { get; set; } = string.Empty;

    /// <summary>Cihaz bağlı ama pil bilgisini bilgisayara göndermiyor (yalnızca listede bilgi amaçlı gösterilir).</summary>
    public bool BatteryUnsupported { get; set; }

    public List<SubBatteryInfo> SubBatteries { get; } = [];
    public List<BatteryHistoryPoint> History { get; } = [];

    public string DisplayPercentText =>
        Percent.HasValue ? $"%{Percent.Value}" : BatteryUnsupported ? "—" : (CoarseLevelText ?? "--");

    public string SubBatteriesText =>
        SubBatteries.Count == 0
            ? string.Empty
            : string.Join(" · ", SubBatteries.Select(b => $"{b.Label}: %{b.Percent}{(b.IsCharging ? " (şarj)" : string.Empty)}"));

    /// <summary>
    /// Saatlik deşarj/şarj hızına veya tipik cihaz tüketim profiline göre kalan tahmini süreyi ve tam dolum bilgisini üretir.
    /// </summary>
    public string EstimatedRemainingText
    {
        get
        {
            if (BatteryUnsupported) return "Bu cihaz pil bilgisini bilgisayara göndermiyor";
            if (!Percent.HasValue) return "Pil bilinmiyor";
            if (!IsConnected) return "Bağlantı kesildi";

            int p = Percent.Value;

            // Şarj halindeyse
            if (IsCharging)
            {
                if (p >= 100) return "Tam dolu (%100), şarjda";

                double ratePerHour = CalculateChargeRatePerHour();
                double hoursLeft = (100 - p) / ratePerHour;
                return $"Şarj oluyor, %100'e ~{FormatDuration(TimeSpan.FromHours(hoursLeft))}";
            }

            // Deşarj (Pilde kullanım) halindeyse
            if (p >= 100)
            {
                if (LastFullyCharged.HasValue)
                    return $"Tam dolu ({FormatRelativeTime(LastFullyCharged.Value)})";
                return "Tam dolu (%100)";
            }

            double drainPerHour = CalculateDrainRatePerHour();
            double hoursRemaining = p / drainPerHour;

            string remText = $"⏳ ~{FormatDuration(TimeSpan.FromHours(hoursRemaining))} kaldı";
            if (LastFullyCharged.HasValue)
            {
                return $"{remText} · Dolum: {FormatRelativeTime(LastFullyCharged.Value)}";
            }
            return remText;
        }
    }

    private double CalculateChargeRatePerHour()
    {
        if (History.Count >= 2)
        {
            var first = History[0];
            var last = History[^1];
            var hours = (last.Timestamp - first.Timestamp).TotalHours;
            if (hours >= 0.02)
            {
                var delta = last.Percent - first.Percent;
                if (delta > 0)
                {
                    double rate = delta / hours;
                    if (rate is >= 5 and <= 150) return rate;
                }
            }
        }
        return 35.0; // Tipik USB şarj hızı: saatte %35
    }

    private double CalculateDrainRatePerHour()
    {
        if (History.Count >= 2)
        {
            var first = History[0];
            var last = History[^1];
            var hours = (last.Timestamp - first.Timestamp).TotalHours;
            if (hours >= 0.02)
            {
                var delta = first.Percent - last.Percent;
                if (delta > 0)
                {
                    double drain = delta / hours;
                    if (drain is >= 0.2 and <= 25) return drain;
                }
            }
        }

        return Kind switch
        {
            DeviceKind.Mouse    => 1.6, // ~60 saat kullanım
            DeviceKind.Keyboard => 1.2, // ~80 saat kullanım
            DeviceKind.Headset  => 5.0, // ~20 saat kullanım
            DeviceKind.Earbuds  => 14.0, // ~7 saat kullanım
            DeviceKind.Gamepad  => 3.5, // ~30 saat kullanım
            _                   => 2.5
        };
    }

    private static string FormatRelativeTime(DateTime dt)
    {
        var diff = DateTime.Now - dt;
        if (diff.TotalMinutes < 2) return "az önce";
        if (diff.TotalHours < 1) return $"{(int)diff.TotalMinutes} dk önce";
        if (diff.TotalHours < 24) return $"{(int)diff.TotalHours} sa önce";
        return dt.ToString("dd.MM HH:mm");
    }

    private static string FormatDuration(TimeSpan ts)
    {
        if (ts.TotalHours >= 1)
            return $"{(int)ts.TotalHours} sa {ts.Minutes} dk";
        return $"{Math.Max(1, ts.Minutes)} dk";
    }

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
