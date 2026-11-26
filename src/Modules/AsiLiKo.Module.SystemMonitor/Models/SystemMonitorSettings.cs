namespace AsiLiKo.Module.SystemMonitor.Models;

public sealed class SystemMonitorSettings
{
    public int PollIntervalMs { get; set; } = 1000;
    public bool ShowTaskbarWidget { get; set; } = true;
    public bool ShowOnAllMonitors { get; set; } = true;
    public bool ShowUploadSpeed { get; set; } = false;
    public bool ShowPing { get; set; } = true;
    public bool NotifyHighCpu { get; set; } = false;
    public int HighCpuThreshold { get; set; } = 90;
    public List<string> SelectedNetworkAdapters { get; set; } = [];
}
