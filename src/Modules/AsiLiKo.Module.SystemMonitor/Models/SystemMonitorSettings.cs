namespace AsiLiKo.Module.SystemMonitor.Models;

public sealed class SystemMonitorSettings
{
    public int PollIntervalMs { get; set; } = 1000;
    public bool ShowTaskbarWidget { get; set; } = true;
    public bool ShowOnAllMonitors { get; set; } = false; // eski ayar; WidgetScreens boşken kullanılır
    /// <summary>Widget'ın gösterileceği ekranlar (Screen.DeviceName). Boşsa varsayılan: ana ekran; ShowTaskbarWidget kapalıysa hiçbiri.</summary>
    public List<string> WidgetScreens { get; set; } = [];
    public bool ShowUploadSpeed { get; set; } = true;
    public bool ShowPing { get; set; } = true;
    public int OffsetLeftPx { get; set; } = 12;
    public double WidgetFontSize { get; set; } = 12.5;
    public bool NotifyHighCpu { get; set; } = false;
    public int HighCpuThreshold { get; set; } = 90;
    public bool SuppressNotificationsInFullscreen { get; set; } = true;

    // Sıcaklık Ayarları
    public bool ShowCpuTemp { get; set; } = true;
    public bool ShowGpuTemp { get; set; } = true;
    public bool NotifyHighCpuTemp { get; set; } = false;
    public int HighCpuTempThreshold { get; set; } = 85;
    public bool NotifyHighGpuTemp { get; set; } = false;
    public int HighGpuTempThreshold { get; set; } = 85;
    public int TempNotifyCooldownSeconds { get; set; } = 30;

    public List<string> SelectedNetworkAdapters { get; set; } = [];
}
