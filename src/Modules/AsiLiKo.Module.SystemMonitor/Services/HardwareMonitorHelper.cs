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

    public static bool IsForegroundAppFullscreen()
    {
        try
        {
            nint fg = GetForegroundWindow();
            if (fg == nint.Zero) return false;

            var sb = new System.Text.StringBuilder(128);
            GetClassName(fg, sb, sb.Capacity);
            string cls = sb.ToString();

            // Masaüstü veya görev çubuğu pencerelerini yoksay
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
                return false;

            if (!GetWindowRect(fg, out var rect)) return false;

            nint monitor = MonitorFromWindow(fg, MonitorDefaultToNearest);
            if (monitor == nint.Zero) return false;

            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(monitor, ref mi)) return false;

            // Pencere ekran sınırlarını tamamen kaplıyorsa tam ekran (Oyun/Video vb.)
            return rect.Left <= mi.rcMonitor.Left &&
                   rect.Top <= mi.rcMonitor.Top &&
                   rect.Right >= mi.rcMonitor.Right &&
                   rect.Bottom >= mi.rcMonitor.Bottom;
        }
        catch
        {
            return false;
        }
    }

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
        return GetGpuTemperatureFromLhm();
    }

    // ─── CPU Temperature via LibreHardwareMonitor (Ring0 MSR Core Temp) ──────
    private static Computer? _lhmComputer;
    private static bool _lhmInitialized;
    private static bool _loggedSensors;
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
                    IsGpuEnabled = false,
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

    public static int? GetCpuTemperature()
    {
        EnsureLhmOpen();

        if (_lhmComputer != null)
        {
            try
            {
                lock (_lhmLock)
                {
                    var cpu = _lhmComputer.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);
                    if (cpu != null)
                    {
                        cpu.Update();

                        // Diagnostic log: Sensörleri tespit et
                        if (!_loggedSensors)
                        {
                            _loggedSensors = true;
                            try
                            {
                                var logPath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AsiLiKo", "sensors.log");
                                var lines = cpu.Sensors.Where(s => s.SensorType == SensorType.Temperature)
                                    .Select(s => $"{s.Name} = {s.Value}°C")
                                    .ToList();
                                System.IO.File.WriteAllLines(logPath, lines);
                            }
                            catch { }
                        }

                        // 1. Tercih: CPU Package (En standart ve doğru CPU genel sıcaklığı)
                        var pkg = cpu.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature && s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase));
                        if (pkg?.Value.HasValue == true && pkg.Value.Value is > 15 and < 125)
                        {
                            return (int)Math.Round(pkg.Value.Value);
                        }

                        // 2. Tercih: Core Average (Çekirdeklerin ortalama sıcaklığı)
                        var avg = cpu.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature && s.Name.Contains("Average", StringComparison.OrdinalIgnoreCase));
                        if (avg?.Value.HasValue == true && avg.Value.Value is > 15 and < 125)
                        {
                            return (int)Math.Round(avg.Value.Value);
                        }

                        // 3. Tercih: Core Max (En sıcak çekirdek)
                        var max = cpu.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature && s.Name.Contains("Max", StringComparison.OrdinalIgnoreCase));
                        if (max?.Value.HasValue == true && max.Value.Value is > 15 and < 125)
                        {
                            return (int)Math.Round(max.Value.Value);
                        }

                        // 4. Tercih: Çekirdeklerin ortalaması
                        var cores = cpu.Sensors.Where(s => s.SensorType == SensorType.Temperature && s.Name.StartsWith("CPU Core #", StringComparison.OrdinalIgnoreCase) && s.Value.HasValue && s.Value.Value is > 15 and < 125).ToList();
                        if (cores.Count > 0)
                        {
                            return (int)Math.Round(cores.Average(c => c.Value!.Value));
                        }

                        // 5. Tercih: Herhangi bir çekirdek sıcaklığı
                        var anyCore = cpu.Sensors.Where(s => s.SensorType == SensorType.Temperature && s.Value.HasValue && s.Value.Value is > 15 and < 125).ToList();
                        if (anyCore.Count > 0)
                        {
                            return (int)Math.Round(anyCore.Average(c => c.Value!.Value));
                        }
                    }
                }
            }
            catch { }
        }

        // Yedek: ACPI Thermal Zone
        return GetAcpiThermalZoneTemp();
    }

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

    private static int? GetAcpiThermalZoneTemp()
    {
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher("SELECT Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation");
            foreach (var obj in searcher.Get())
            {
                if (obj["Temperature"] is uint kelvin and > 200 and < 450)
                {
                    return (int)Math.Round(kelvin - 273.15);
                }
            }
        }
        catch { }

        try
        {
            using var searcherWmi = new System.Management.ManagementObjectSearcher(@"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            foreach (var obj in searcherWmi.Get())
            {
                if (obj["CurrentTemperature"] is uint deciKelvin and > 2000 and < 4500)
                {
                    return (int)Math.Round((deciKelvin / 10.0) - 273.15);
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
