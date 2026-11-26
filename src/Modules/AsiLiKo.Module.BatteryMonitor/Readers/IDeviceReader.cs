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
