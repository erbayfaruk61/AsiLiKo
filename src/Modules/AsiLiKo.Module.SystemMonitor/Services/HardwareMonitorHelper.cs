using System;
using System.Linq;
using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;

namespace AsiLiKo.Module.SystemMonitor.Services;

internal static class HardwareMonitorHelper
{
    // ─── Windows Fullscreen Detection ───────────────────────────────────────
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern int GetClassName(nint hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint hWnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(nint hMonitor, ref MONITORINFO lpmi);

    private const uint MonitorDefaultToNearest = 2;

    public static bool IsForegroundAppFullscreen() => AsiLiKo.Contracts.FullscreenGuard.IsForegroundAppFullscreen();

    // ─── GPU Temperature (NVIDIA NVML) ──────────────────────────────────────
    [DllImport("nvml.dll", EntryPoint = "nvmlInit_v2")]
    private static extern int NvmlInit();

    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
    private static extern int NvmlDeviceGetHandleByIndex(uint index, out nint device);

    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetTemperature")]
    private static extern int NvmlDeviceGetTemperature(nint device, int sensorType, out uint temp);

    private static bool _nvmlInitialized;
    private static bool _nvmlUnavailable;
    private static nint _nvmlDevice = nint.Zero;

    public static int? GetGpuTemperature()
    {
        if (!_nvmlUnavailable)
        {
            try
            {
                if (!_nvmlInitialized)
                {
                    int initRes = NvmlInit();
                    if (initRes != 0)
                    {
                        _nvmlUnavailable = true;
                    }
                    else if (NvmlDeviceGetHandleByIndex(0, out _nvmlDevice) != 0 || _nvmlDevice == nint.Zero)
                    {
                        _nvmlUnavailable = true;
                    }
                    else
                    {
                        _nvmlInitialized = true;
                    }
                }

                if (_nvmlInitialized && NvmlDeviceGetTemperature(_nvmlDevice, 0, out uint temp) == 0 && temp is > 0 and < 150)
                {
                    return (int)temp;
                }
            }
            catch
            {
                _nvmlUnavailable = true;
            }
        }

        // Yedek: LibreHardwareMonitor üzerinden GPU oku
        if (CpuSensorHelper.ReadFresh() is { Gpu: int fromHelper }) return fromHelper;
        return CpuSensorHelper.IsElevated() ? GetGpuTemperatureFromLhm() : null;
    }

    // ─── CPU Temperature via LibreHardwareMonitor (Ring0 MSR Core Temp) ──────
    private static Computer? _lhmComputer;
    private static bool _lhmInitialized;
    private static readonly object _lhmLock = new();

    private static void EnsureLhmOpen()
    {
        if (_lhmInitialized) return;
        lock (_lhmLock)
        {
            if (_lhmInitialized) return;
            try
            {
                _lhmComputer = new Computer
                {
                    IsCpuEnabled = true,
                    IsGpuEnabled = true,
                    IsMotherboardEnabled = false,
                    IsControllerEnabled = false,
                    IsMemoryEnabled = false,
                    IsStorageEnabled = false,
                    IsNetworkEnabled = false
                };
                _lhmComputer.Open();
                _lhmInitialized = true;
            }
            catch
            {
                _lhmInitialized = true;
            }
        }
    }

    /// <summary>
    /// Gerçek CPU sıcaklığı. Önce yönetici yetkili sensör yardımcısının verisine bakar; AsiLiKo zaten
    /// yönetici olarak çalışıyorsa doğrudan okur. Okunamazsa null döner: anakartın ACPI bölge
    /// sıcaklığı CPU sıcaklığı olmadığı için artık yedek olarak gösterilmiyor.
    /// </summary>
    public static int? GetCpuTemperature()
    {
        if (CpuSensorHelper.ReadFresh() is { Cpu: int fromHelper }) return fromHelper;
        if (!CpuSensorHelper.IsElevated()) return null;

        EnsureLhmOpen();
        if (_lhmComputer is null) return null;
        try
        {
            lock (_lhmLock)
            {
                var cpu = _lhmComputer.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);
                if (cpu is null) return null;
                cpu.Update();
                return CpuSensorHelper.PickCpuTemperature(cpu).Value;
            }
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Gerçek CPU sıcaklığı okunabiliyor mu? (ayar ekranındaki durum için)</summary>
    public static bool IsCpuTemperatureAvailable() =>
        CpuSensorHelper.ReadFresh() is { Cpu: not null } || (CpuSensorHelper.IsElevated() && GetCpuTemperature() is not null);

    private static int? GetGpuTemperatureFromLhm()
    {
        EnsureLhmOpen();
        if (_lhmComputer == null) return null;

        try
        {
            lock (_lhmLock)
            {
                var gpu = _lhmComputer.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.GpuNvidia || h.HardwareType == HardwareType.GpuAmd);
                if (gpu != null)
                {
                    gpu.Update();
                    var core = gpu.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature && s.Name.Contains("Core", StringComparison.OrdinalIgnoreCase));
                    if (core?.Value.HasValue == true && core.Value.Value is > 10 and < 125)
                    {
                        return (int)Math.Round(core.Value.Value);
                    }
                }
            }
        }
        catch { }

        return null;
    }

    public static void Dispose()
    {
        lock (_lhmLock)
        {
            try
            {
                _lhmComputer?.Close();
                _lhmComputer = null;
            }
            catch { }
        }
    }
}
