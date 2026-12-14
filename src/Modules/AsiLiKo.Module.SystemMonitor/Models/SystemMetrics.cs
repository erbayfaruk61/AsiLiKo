namespace AsiLiKo.Module.SystemMonitor.Models;

public sealed record TopProcessInfo(string Name, int CpuPercent, long MemoryMb);

public sealed class NetworkAdapterStatus
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public bool IsUp { get; set; }
    public double DownloadBytesPerSec { get; set; }
    public double UploadBytesPerSec { get; set; }

    public string StatusText => IsUp ? "AKTİF" : "PASİF";

    public string DownloadSpeedText => FormatSpeed(DownloadBytesPerSec);
    public string UploadSpeedText => FormatSpeed(UploadBytesPerSec);
    public string DualSpeedText => $"↓{DownloadSpeedText} ↑{UploadSpeedText}";

    private static string FormatSpeed(double bytesPerSec)
    {
        if (bytesPerSec < 1024)
            return $"{bytesPerSec:F0} B/s";
        if (bytesPerSec < 1024 * 1024)
            return $"{bytesPerSec / 1024.0:F1} kB/s";
        if (bytesPerSec < 1024 * 1024 * 1024)
            return $"{bytesPerSec / (1024.0 * 1024.0):F1} MB/s";
        return $"{bytesPerSec / (1024.0 * 1024.0 * 1024.0):F2} GB/s";
    }
}

public sealed class SystemMetrics
{
    public int CpuUsagePercent { get; set; }
    public int RamUsagePercent { get; set; }
    public ulong TotalRamBytes { get; set; }
    public ulong UsedRamBytes { get; set; }
    public int SwapUsagePercent { get; set; }
    public ulong TotalSwapBytes { get; set; }
    public ulong UsedSwapBytes { get; set; }
    public long PingMs { get; set; } = -1;
    public int? CpuTemperatureC { get; set; }
    public int? GpuTemperatureC { get; set; }
    public List<NetworkAdapterStatus> Adapters { get; } = [];
    public List<int> CpuHistory { get; } = [];
    public List<int> RamHistory { get; } = [];
    public List<TopProcessInfo> TopProcesses { get; } = [];
}
