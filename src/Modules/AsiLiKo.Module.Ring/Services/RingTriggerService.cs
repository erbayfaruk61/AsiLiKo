using System.Windows;
using SharpHook;
using SharpHook.Data;
using AsiLiKo.Contracts;
using AsiLiKo.Module.Ring.Models;
using AsiLiKo.Module.Ring.Views;

namespace AsiLiKo.Module.Ring.Services;

public sealed class RingTriggerService : IDisposable
{
    private readonly RingSettings _settings;
    private readonly INotificationService? _notifier;
    private SimpleGlobalHook? _hook;
    private DonutOverlayWindow? _overlayWindow;
    private bool _isTriggerKeyDown;
    private bool _isDragging;
    private volatile bool _overlayVisibleOrRequested;
    private System.Drawing.Point _dragStartPos;

    public RingTriggerService(RingSettings settings, INotificationService? notifier = null)
    {
        _settings = settings;
        _notifier = notifier;
    }

    public void Start()
    {
        if (_hook is not null) return;

        Application.Current?.Dispatcher.Invoke(() =>
        {
            _overlayWindow = new DonutOverlayWindow(_settings, _notifier);
        });

        _hook = new SimpleGlobalHook();
        _hook.KeyPressed += Hook_KeyPressed;
        _hook.KeyReleased += Hook_KeyReleased;
        _hook.MouseDragged += Hook_MouseDragged;
        _hook.MouseReleased += Hook_MouseReleased;
        _hook.MouseWheel += Hook_MouseWheel;

        _hook.RunAsync();
    }

    public void Stop()
    {
        if (_hook is not null)
        {
            _hook.KeyPressed -= Hook_KeyPressed;
            _hook.KeyReleased -= Hook_KeyReleased;
            _hook.MouseDragged -= Hook_MouseDragged;
            _hook.MouseReleased -= Hook_MouseReleased;
            _hook.MouseWheel -= Hook_MouseWheel;
            _hook.Dispose();
            _hook = null;
        }

        Application.Current?.Dispatcher.Invoke(() =>
        {
            _overlayWindow?.Close();
            _overlayWindow = null;
        });

        _isTriggerKeyDown = false;
        _isDragging = false;
    }

    private void Hook_KeyPressed(object? sender, KeyboardHookEventArgs e)
    {
        if (!_settings.IsEnabled) return;

        // Halka açıkken Tab: arka yüzdeki araçlara geç (tuş, sürüklenen pencereye iletilmez)
        if (e.Data.KeyCode == KeyCode.VcTab && _overlayVisibleOrRequested && _isDragging)
        {
            e.SuppressEvent = true;
            RequestFlip();
            return;
        }

        if (IsTriggerKey(e.Data.KeyCode))
        {
            _isTriggerKeyDown = true;
            // Ring SADECE bir nesne/dosya fare ile tutulup sürüklenirken açılsın!
            // Boşta yazı yazarken veya normal Shift tuşuna basıldığında açılmasını engelliyoruz.
            if (_isDragging && IsLeftMouseButtonDown())
            {
                ShowOverlayAtCursor();
            }
        }
    }

    private void Hook_KeyReleased(object? sender, KeyboardHookEventArgs e)
    {
        if (IsTriggerKey(e.Data.KeyCode))
        {
            _isTriggerKeyDown = false;
            // Tuş bırakıldığında menüyü KAPATMIYORUZ!
            // Kullanıcı tuşu basılı tutmak zorunda değil; nesneyi bırakana veya iptal edene kadar açık kalır.
        }
    }

    private void Hook_MouseDragged(object? sender, MouseHookEventArgs e)
    {
        if (!_settings.IsEnabled) return;

        if (!_isDragging)
        {
            _isDragging = true;
            _dragStartPos = new System.Drawing.Point(e.Data.X, e.Data.Y);
        }

        if (_overlayVisibleOrRequested) return;

        // Mesafe eşiği: en az 10 piksel hareket etmişse ve tetikleme tuşuna basılmışsa menüyü aç
        int dx = Math.Abs(e.Data.X - _dragStartPos.X);
        int dy = Math.Abs(e.Data.Y - _dragStartPos.Y);

        if (_isTriggerKeyDown && (dx > 10 || dy > 10))
        {
            ShowOverlayAtCursor(new Point(e.Data.X, e.Data.Y));
        }
    }

    private void Hook_MouseReleased(object? sender, MouseHookEventArgs e)
    {
        _isDragging = false;
        // Fare bırakıldığında (drop ister dilime, ister merkeze/dışarıya yapılsın)
        // Eğer ring açıksa ve drop olayı yakalanmadıysa 200ms sonra yumuşakça küçülerek kapansın
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            Task.Delay(200).ContinueWith(_ =>
            {
                Application.Current?.Dispatcher.Invoke(HideOverlay);
            });
        });
    }

    private DateTime _lastWheelFlip = DateTime.MinValue;

    private void Hook_MouseWheel(object? sender, MouseWheelHookEventArgs e)
    {
        if (!_overlayVisibleOrRequested || !_isDragging) return;

        // Halka açıkken tekerlek sayfayı kaydırmasın, halkayı çevirsin
        e.SuppressEvent = true;
        if ((DateTime.UtcNow - _lastWheelFlip).TotalMilliseconds < 250) return;
        _lastWheelFlip = DateTime.UtcNow;
        RequestFlip();
    }

    private void RequestFlip()
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (_overlayWindow is { CanFlip: true }) _overlayWindow.Flip();
        });
    }

    private void ShowOverlayAtCursor(Point? pos = null)
    {
        if (_overlayVisibleOrRequested) return;
        if (FullscreenGuard.IsSessionLocked || FullscreenGuard.IsRemoteExcluded() || FullscreenGuard.IsForegroundAppFullscreen()) return;
        // Kendi pencerelerimizde Shift+sürükleme kırpma oranını korur; halka araya girmesin
        if (IsOwnWindowInForeground()) return;
        if (IsForegroundProcessExcluded()) return;
        _overlayVisibleOrRequested = true;

        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (_overlayWindow is null || _overlayWindow.IsVisible || _overlayWindow.IsBusy) return;
            _overlayWindow.ShowAtCursor(pos);
        });
    }

    private void HideOverlay()
    {
        _overlayVisibleOrRequested = false;
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (_overlayWindow is not null && _overlayWindow.IsVisible)
            {
                _overlayWindow.HideWithAnimation();
            }
        });
    }

    private const int VK_LBUTTON = 0x01;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private static bool IsLeftMouseButtonDown()
    {
        return (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    private static Point GetCurrentCursorPosition()
    {
        if (GetCursorPos(out var pt))
        {
            return new Point(pt.X, pt.Y);
        }
        return new Point(0, 0);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

    private static bool IsOwnWindowInForeground()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
        return pid == Environment.ProcessId;
    }

    private bool IsForegroundProcessExcluded()
    {
        if (string.IsNullOrWhiteSpace(_settings.ExcludedProcesses)) return false;

        try
        {
            nint fg = GetForegroundWindow();
            if (fg == nint.Zero) return false;

            GetWindowThreadProcessId(fg, out uint pid);
            if (pid == 0) return false;

            using var proc = System.Diagnostics.Process.GetProcessById((int)pid);
            string procExe = $"{proc.ProcessName}.exe";

            foreach (string raw in _settings.ExcludedProcesses.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string pattern = raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || raw.Contains('*') ? raw : $"{raw}.exe";
                string regex = "^" + System.Text.RegularExpressions.Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
                if (System.Text.RegularExpressions.Regex.IsMatch(procExe, regex, System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    return true;
            }
        }
        catch { }

        return false;
    }

    private bool IsTriggerKey(KeyCode code)
    {
        string key = _settings.TriggerKey?.ToUpperInvariant() ?? "CTRL";
        return key switch
        {
            "ALT" => code is KeyCode.VcLeftAlt or KeyCode.VcRightAlt,
            "SHIFT" => code is KeyCode.VcLeftShift or KeyCode.VcRightShift,
            _ => code is KeyCode.VcLeftControl or KeyCode.VcRightControl,
        };
    }

    public void Dispose()
    {
        Stop();
    }
}
