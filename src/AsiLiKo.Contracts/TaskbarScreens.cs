using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace AsiLiKo.Contracts;

/// <summary>
/// Görev çubuğu olan ekranları bulur ve widget'ın gösterileceği ekran seçimini yönetir
/// (Sistem İzleyici ve Pil widget'ları ortak kullanır).
/// </summary>
public static class TaskbarScreens
{
    /// <param name="DeviceName">Ekranın kalıcı kimliği (monitör arayüz yolu). Uzak masaüstü/ekran değişiminde "\\.\DISPLAYn" numaraları yer değiştirebildiği için seçim buna göre tutulur.</param>
    /// <param name="GdiName">Eski ayarlarla uyum için "\\.\DISPLAYn" adı.</param>
    public sealed record Item(string DeviceName, nint TaskbarHwnd, bool IsPrimary, string Label, string GdiName = "");

    private delegate bool EnumWindowsProc(nint hWnd, nint lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hWnd);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint hwnd, uint dwFlags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(nint hMonitor, ref MonitorInfoEx lpmi);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string? lpDevice, uint iDevNum, ref DisplayDevice lpDisplayDevice, uint dwFlags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    private const uint EddGetDeviceInterfaceName = 1;

    /// <summary>Ekran adından ("\\.\DISPLAYn") kalıcı monitör kimliğini üretir; bulunamazsa adın kendisi.</summary>
    private static string StableId(string gdiName)
    {
        try
        {
            var dd = new DisplayDevice { cb = Marshal.SizeOf<DisplayDevice>() };
            if (EnumDisplayDevices(gdiName, 0, ref dd, EddGetDeviceInterfaceName) && !string.IsNullOrWhiteSpace(dd.DeviceID))
                return dd.DeviceID;
        }
        catch { }
        return gdiName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int cbSize;
        public Rect rcMonitor;
        public Rect rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    private const uint MonitorDefaultToNearest = 2;
    private const uint MonitorInfoPrimary = 1;

    /// <summary>Görünür her görev çubuğu için bir öğe (soldan sağa sıralı, ekran başına bir).</summary>
    public static List<Item> All()
    {
        var bars = new List<(nint Hwnd, MonitorInfoEx Info)>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            var sb = new StringBuilder(64);
            GetClassName(hwnd, sb, sb.Capacity);
            if (sb.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
            {
                var info = new MonitorInfoEx { cbSize = Marshal.SizeOf<MonitorInfoEx>() };
                if (GetMonitorInfo(MonitorFromWindow(hwnd, MonitorDefaultToNearest), ref info))
                    bars.Add((hwnd, info));
            }
            return true;
        }, 0);

        return bars
            .GroupBy(b => b.Info.szDevice, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .OrderBy(b => b.Info.rcMonitor.Left).ThenBy(b => b.Info.rcMonitor.Top)
            .Select((b, i) =>
            {
                bool primary = (b.Info.dwFlags & MonitorInfoPrimary) != 0;
                var r = b.Info.rcMonitor;
                return new Item(StableId(b.Info.szDevice), b.Hwnd, primary,
                    $"Ekran {i + 1}{(primary ? " (ana)" : "")} — {r.Right - r.Left}×{r.Bottom - r.Top}", b.Info.szDevice);
            }).ToList();
    }

    /// <summary>
    /// Widget kapalıysa hiçbiri. Seçim boşsa (varsayılan/eski ayar) "tüm monitörler" açıksa hepsi, değilse yalnızca ana ekran.
    /// </summary>
    public static bool IsSelected(Item item, bool enabled, IReadOnlyCollection<string> screens, bool allMonitors) =>
        enabled && (screens.Count > 0
            ? screens.Contains(item.DeviceName, StringComparer.OrdinalIgnoreCase) ||
              (item.GdiName.Length > 0 && screens.Contains(item.GdiName, StringComparer.OrdinalIgnoreCase))
            : allMonitors || item.IsPrimary);

    /// <summary>
    /// Widget'ın gösterileceği görev çubukları. Seçili ekranların hiçbiri bulunamazsa (ekran kapandı, numarası
    /// değişti) widget kaybolmasın diye ana ekran kullanılır.
    /// </summary>
    public static List<Item> Selected(IReadOnlyCollection<string> screens, bool allMonitors)
    {
        var all = All();
        var selected = all.Where(t => IsSelected(t, true, screens, allMonitors)).ToList();
        return selected.Count > 0 ? selected : all.Where(t => t.IsPrimary).ToList();
    }

    /// <summary>Panele ekran başına bir onay kutusu koyar; değişince işaretli ekran listesini bildirir (boş = kapalı).</summary>
    public static void FillChecks(System.Windows.Controls.Panel panel, bool enabled, IReadOnlyCollection<string> screens, bool allMonitors,
        Action<List<string>> onChanged)
    {
        panel.Children.Clear();
        foreach (var item in All())
        {
            var check = new System.Windows.Controls.CheckBox
            {
                Content = item.Label,
                Tag = item.DeviceName,
                IsChecked = IsSelected(item, enabled, screens, allMonitors),
                Margin = new Thickness(0, 0, 0, 6)
            };
            check.Click += (_, _) => onChanged(panel.Children.OfType<System.Windows.Controls.CheckBox>()
                .Where(c => c.IsChecked == true).Select(c => (string)c.Tag).ToList());
            panel.Children.Add(check);
        }
    }
}
