using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using AsiLiKo.Module.BatteryMonitor.Models;
using AsiLiKo.Module.BatteryMonitor.Views;

namespace AsiLiKo.Module.BatteryMonitor.Services;

/// <summary>
/// Görev çubuğunda simge alanının yanında duran minik pil widget'ını yönetir.
/// </summary>
public sealed class TaskbarWidgetManager : IDisposable
{
    private delegate bool EnumWindowsProc(nint hWnd, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hWnd);

    private readonly Dictionary<nint, TaskbarWidgetWindow> _widgets = new();
    private readonly DispatcherTimer _zOrderTimer;
    private bool _isEnabled;

    public event Action? LeftClicked;
    public event Action? RightClicked;

    public TaskbarWidgetManager()
    {
        _zOrderTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2.0)
        };
        _zOrderTimer.Tick += (_, _) =>
        {
            if (!_isEnabled) return;

            foreach (var (taskbarHwnd, widget) in _widgets)
            {
                bool hideForFullscreen = AsiLiKo.Contracts.FullscreenGuard.IsSessionLocked ||
                    AsiLiKo.Contracts.FullscreenGuard.IsRemoteExcluded() ||
                    AsiLiKo.Contracts.FullscreenGuard.IsFullscreenOnSameMonitor(taskbarHwnd);

                if (hideForFullscreen)
                {
                    if (widget.IsVisible) widget.Hide();
                    continue;
                }

                if (!widget.IsVisible)
                    widget.Show();

                widget.PositionForAssignedTaskbar();
                widget.EnsureTopmostZOrder();
            }
        };
        _zOrderTimer.Start();
    }

    public void Sync(IReadOnlyList<BatteryDeviceInfo> devices, BatteryMonitorSettings settings)
    {
        devices = devices.Where(d => !d.BatteryUnsupported).ToList(); // göstergede yalnızca pili okunanlar
        _isEnabled = settings.ShowTaskbarWidget;
        if (!settings.ShowTaskbarWidget)
        {
            HideAll();
            return;
        }

        var targets = FindTaskbars(settings.ShowOnAllMonitors);
        var targetSet = targets.Select(t => t.Hwnd).ToHashSet();

        foreach (var hwnd in _widgets.Keys.Where(k => !targetSet.Contains(k)).ToList())
        {
            _widgets[hwnd].Close();
            _widgets.Remove(hwnd);
        }

        foreach (var (hwnd, isPrimary) in targets)
        {
            if (!_widgets.TryGetValue(hwnd, out var widget))
            {
                widget = new TaskbarWidgetWindow();
                widget.LeftClicked += () => LeftClicked?.Invoke();
                widget.RightClicked += () => RightClicked?.Invoke();
                _widgets[hwnd] = widget;
            }

            widget.AssignTaskbar(hwnd, isPrimary);
            widget.UpdateDevices(devices, settings);

            bool hideForFullscreen = AsiLiKo.Contracts.FullscreenGuard.IsSessionLocked ||
                AsiLiKo.Contracts.FullscreenGuard.IsFullscreenOnSameMonitor(hwnd);

            if (hideForFullscreen)
            {
                if (widget.IsVisible) widget.Hide();
                continue;
            }

            if (!widget.IsVisible)
                widget.Show();
            widget.PositionForAssignedTaskbar();
            widget.EnsureTopmostZOrder();
        }
    }

    public void HideAll()
    {
        foreach (var widget in _widgets.Values)
            widget.Hide();
    }

    private static List<(nint Hwnd, bool IsPrimary)> FindTaskbars(bool includeSecondary)
    {
        var list = new List<(nint Hwnd, bool IsPrimary)>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            var sb = new StringBuilder(64);
            GetClassName(hwnd, sb, sb.Capacity);
            string cls = sb.ToString();

            if (cls == "Shell_TrayWnd")
                list.Add((hwnd, true));
            else if (includeSecondary && cls == "Shell_SecondaryTrayWnd")
                list.Add((hwnd, false));

            return true;
        }, 0);

        return list;
    }

    public void Dispose()
    {
        _zOrderTimer.Stop();
        foreach (var widget in _widgets.Values)
            widget.Close();
        _widgets.Clear();
    }
}
