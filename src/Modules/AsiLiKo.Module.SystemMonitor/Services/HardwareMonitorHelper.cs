using System;
using System.Runtime.InteropServices;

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

    [DllImport("nvml.dll", EntryPoint = "nvmlShutdown")]
    private static extern int NvmlShutdown();

    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
    private static extern int NvmlDeviceGetHandleByIndex(uint index, out nint device);

    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetTemperature")]
    private static extern int NvmlDeviceGetTemperature(nint device, int sensorType, out uint temp);

    private static bool _nvmlInitialized;
    private static bool _nvmlUnavailable;
    private static nint _nvmlDevice = nint.Zero;

    public static int? GetGpuTemperature()
    {
        if (_nvmlUnavailable) return null;

        try
        {
            if (!_nvmlInitialized)
            {
                int initRes = NvmlInit();
                if (initRes != 0)
                {
                    _nvmlUnavailable = true;
                    return null;
                }

                if (NvmlDeviceGetHandleByIndex(0, out _nvmlDevice) != 0 || _nvmlDevice == nint.Zero)
                {
                    _nvmlUnavailable = true;
                    return null;
                }

                _nvmlInitialized = true;
            }

            // sensorType = 0 (NVML_TEMPERATURE_GPU)
            if (NvmlDeviceGetTemperature(_nvmlDevice, 0, out uint temp) == 0 && temp is > 0 and < 150)
            {
                return (int)temp;
            }
        }
        catch
        {
            _nvmlUnavailable = true;
        }

        return null;
    }

    // ─── CPU / System Thermal Zone Temperature ──────────────────────────────
    public static int? GetCpuTemperature()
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
}
