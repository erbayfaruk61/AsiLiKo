using AsiLiKo.Module.BatteryMonitor.Models;

namespace AsiLiKo.Module.BatteryMonitor.Readers;

/// <summary>
/// Yeni cihaz protokolleri eklemek için uygulanan ortak okuyucu arayüzü.
/// </summary>
public interface IDeviceReader
{
    string Name { get; }
    Task<IReadOnlyList<BatteryDeviceInfo>> ReadAsync(CancellationToken cancellationToken);
}

public static class BatteryValue
{
    /// <summary>Cihazın bildirdiği yüzde 0..100 dışındaysa "veri yok" sayılır; sıkıştırılıp sahte %0 veya %100 gösterilmez.</summary>
    public static int? Percent(int value) => value is >= 0 and <= 100 ? value : null;
}
