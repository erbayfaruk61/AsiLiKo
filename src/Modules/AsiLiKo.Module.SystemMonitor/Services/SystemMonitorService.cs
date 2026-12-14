using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using AsiLiKo.Module.SystemMonitor.Models;

namespace AsiLiKo.Module.SystemMonitor.Services;

/// <summary>
/// CPU, RAM, SWAP, ağ hızları ve ping değerlerini toplar.
/// </summary>
public sealed class SystemMonitorService : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out long lpIdleTime, out long lpKernelTime, out long lpUserTime);

    private readonly SystemMonitorSettings _settings;
    private PeriodicTimer? _timer;
    private CancellationTokenSource? _cts;

    private long _prevIdleTime;
    private long _prevKernelTime;
    private long _prevUserTime;
    private bool _hasPrevCpu;

    private readonly Dictionary<string, (long BytesRecv, long BytesSent, DateTime Timestamp)> _prevNetStats = new();
    private DateTime _lastPingTime = DateTime.MinValue;
    private DateTime _lastTempTime = DateTime.MinValue;

    public event Action<SystemMetrics>? MetricsUpdated;
    public event Action<int>? HighCpuDetected;
    public event Action<int>? HighCpuTempDetected;
    public event Action<int>? HighGpuTempDetected;
    public SystemMetrics Current { get; } = new();

    private DateTime _lastCpuNotifyUtc = DateTime.MinValue;
    private DateTime _lastCpuTempNotifyUtc = DateTime.MinValue;
    private DateTime _lastGpuTempNotifyUtc = DateTime.MinValue;

    public SystemMonitorService(SystemMonitorSettings settings)
    {
        _settings = settings;
    }

    public void Start()
    {
        Stop();
        _cts = new CancellationTokenSource();
        _timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(500, _settings.PollIntervalMs)));
        _ = RunLoopAsync(_cts.Token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _timer?.Dispose();
        _timer = null;
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        await PollAsync();
        while (_timer is not null && await _timer.WaitForNextTickAsync(ct))
        {
            if (ct.IsCancellationRequested) break;
            await PollAsync();
        }
    }

    public async Task PollAsync()
    {
        ReadCpu();
        ReadMemory();
        ReadNetwork();

        if ((DateTime.Now - _lastTempTime).TotalSeconds >= 2.0)
        {
            _lastTempTime = DateTime.Now;
            await Task.Run(ReadTemperatures);
        }

        if (_settings.ShowPing && (DateTime.Now - _lastPingTime).TotalSeconds >= 4.0)
        {
            _lastPingTime = DateTime.Now;
            _ = Task.Run(PingAsync);
        }

        MetricsUpdated?.Invoke(Current);
    }

    private void ReadTemperatures()
    {
        try
        {
            if (_settings.ShowCpuTemp || _settings.NotifyHighCpuTemp)
            {
                int? cpuTemp = HardwareMonitorHelper.GetCpuTemperature();
                Current.CpuTemperatureC = cpuTemp;
                if (cpuTemp.HasValue && _settings.NotifyHighCpuTemp && cpuTemp.Value >= _settings.HighCpuTempThreshold)
                {
                    int cooldown = Math.Max(3, _settings.TempNotifyCooldownSeconds);
                    if ((DateTime.UtcNow - _lastCpuTempNotifyUtc).TotalSeconds >= cooldown)
                    {
                        _lastCpuTempNotifyUtc = DateTime.UtcNow;
                        HighCpuTempDetected?.Invoke(cpuTemp.Value);
                    }
                }
            }
            else
            {
                Current.CpuTemperatureC = null;
            }

            if (_settings.ShowGpuTemp || _settings.NotifyHighGpuTemp)
            {
                int? gpuTemp = HardwareMonitorHelper.GetGpuTemperature();
                Current.GpuTemperatureC = gpuTemp;
                if (gpuTemp.HasValue && _settings.NotifyHighGpuTemp && gpuTemp.Value >= _settings.HighGpuTempThreshold)
                {
                    int cooldown = Math.Max(3, _settings.TempNotifyCooldownSeconds);
                    if ((DateTime.UtcNow - _lastGpuTempNotifyUtc).TotalSeconds >= cooldown)
                    {
                        _lastGpuTempNotifyUtc = DateTime.UtcNow;
                        HighGpuTempDetected?.Invoke(gpuTemp.Value);
                    }
                }
            }
            else
            {
                Current.GpuTemperatureC = null;
            }
        }
        catch { }
    }

    private void ReadCpu()
    {
        if (GetSystemTimes(out long idleTime, out long kernelTime, out long userTime))
        {
            if (_hasPrevCpu)
            {
                long idleDiff = idleTime - _prevIdleTime;
                long kernelDiff = kernelTime - _prevKernelTime;
                long userDiff = userTime - _prevUserTime;
                long totalDiff = kernelDiff + userDiff;

                if (totalDiff > 0)
                {
                    long busyDiff = totalDiff - idleDiff;
                    int percent = (int)Math.Clamp((busyDiff * 100) / totalDiff, 0, 100);
                    Current.CpuUsagePercent = percent;

                    Current.CpuHistory.Add(percent);
                    if (Current.CpuHistory.Count > 30)
                        Current.CpuHistory.RemoveAt(0);

                    if (_settings.NotifyHighCpu && percent >= _settings.HighCpuThreshold)
                    {
                        int cooldown = Math.Max(5, _settings.TempNotifyCooldownSeconds);
                        if ((DateTime.UtcNow - _lastCpuNotifyUtc).TotalSeconds >= cooldown)
                        {
                            _lastCpuNotifyUtc = DateTime.UtcNow;
                            HighCpuDetected?.Invoke(percent);
                        }
                    }
                }
            }

            _prevIdleTime = idleTime;
            _prevKernelTime = kernelTime;
            _prevUserTime = userTime;
            _hasPrevCpu = true;
        }
    }

    private void ReadMemory()
    {
        var mem = new MemoryStatusEx { dwLength = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (GlobalMemoryStatusEx(ref mem))
        {
            Current.RamUsagePercent = (int)mem.dwMemoryLoad;
            Current.TotalRamBytes = mem.ullTotalPhys;
            Current.UsedRamBytes = mem.ullTotalPhys - mem.ullAvailPhys;

            ulong totalCommit = mem.ullTotalPageFile;
            ulong availCommit = mem.ullAvailPageFile;
            if (totalCommit > 0)
            {
                Current.TotalSwapBytes = totalCommit;
                Current.UsedSwapBytes = totalCommit - availCommit;
                Current.SwapUsagePercent = (int)Math.Clamp(((Current.UsedSwapBytes * 100) / totalCommit), 0, 100);
            }

            Current.RamHistory.Add(Current.RamUsagePercent);
            if (Current.RamHistory.Count > 30)
                Current.RamHistory.RemoveAt(0);
        }
    }

    private void ReadNetwork()
    {
        try
        {
            var now = DateTime.Now;
            var interfaces = NetworkInterface.GetAllNetworkInterfaces();

            foreach (var iface in interfaces)
            {
                // Sadece gerçek Ethernet, Wi-Fi ve Gigabit bağdaştırıcıları al
                if (iface.NetworkInterfaceType != NetworkInterfaceType.Ethernet &&
                    iface.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 &&
                    iface.NetworkInterfaceType != NetworkInterfaceType.GigabitEthernet &&
                    iface.NetworkInterfaceType != NetworkInterfaceType.FastEthernetFx &&
                    iface.NetworkInterfaceType != NetworkInterfaceType.FastEthernetT)
                {
                    continue;
                }

                string desc = iface.Description ?? string.Empty;
                string name = iface.Name ?? string.Empty;

                // Sanal filtre, WAN Miniport, sanal köprü ve loopback gibi hayali bağdaştırıcıları filtrele
                if (desc.Contains("Filter", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("Scheduler", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("LightWeight", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("PspKernel", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("WAN Miniport", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("Filter", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Yerel Ağ Bağlantısı*", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Local Area Connection*", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (iface.OperationalStatus != OperationalStatus.Up && iface.OperationalStatus != OperationalStatus.Down) continue;

                var stats = iface.GetIPStatistics();
                long curRecv = stats.BytesReceived;
                long curSent = stats.BytesSent;

                double rxBps = 0;
                double txBps = 0;

                if (_prevNetStats.TryGetValue(iface.Id, out var prev))
                {
                    double elapsed = (now - prev.Timestamp).TotalSeconds;
                    if (elapsed > 0.1)
                    {
                        rxBps = Math.Max(0, (curRecv - prev.BytesRecv) / elapsed);
                        txBps = Math.Max(0, (curSent - prev.BytesSent) / elapsed);
                    }
                }

                _prevNetStats[iface.Id] = (curRecv, curSent, now);

                var existing = Current.Adapters.FirstOrDefault(a => a.Id == iface.Id);
                if (existing is null)
                {
                    existing = new NetworkAdapterStatus
                    {
                        Id = iface.Id,
                        Name = iface.Name ?? string.Empty,
                        Description = iface.Description ?? string.Empty
                    };
                    Current.Adapters.Add(existing);
                }

                existing.IsUp = iface.OperationalStatus == OperationalStatus.Up;
                existing.DownloadBytesPerSec = rxBps;
                existing.UploadBytesPerSec = txBps;
            }
        }
        catch { }
    }

    private async Task PingAsync()
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync("8.8.8.8", 1200);
            if (reply.Status == IPStatus.Success)
            {
                Current.PingMs = reply.RoundtripTime;
            }
            else
            {
                Current.PingMs = -1;
            }
        }
        catch
        {
            Current.PingMs = -1;
        }
    }

    public void Dispose()
    {
        Stop();
    }
}
