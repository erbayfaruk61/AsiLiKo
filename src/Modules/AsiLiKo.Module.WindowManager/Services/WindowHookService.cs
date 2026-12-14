using System.Diagnostics;
using System.Runtime.InteropServices;
using AsiLiKo.Module.WindowManager.Constants;
using AsiLiKo.Module.WindowManager.Models;

namespace AsiLiKo.Module.WindowManager.Services;

/// <summary>
/// Win32 Low-Level Fare ve Klavye kancalarını yöneten, pencere taşıma, boyutlandırma,
/// şeffaflık ve Always on Top işlemlerini gerçekleştiren servis.
/// </summary>
public sealed class WindowHookService : IDisposable
{
    private readonly WindowManagerSettings _settings;

    private nint _mouseHook = nint.Zero;
    private nint _keyboardHook = nint.Zero;
    private HookProc? _mouseProc;
    private HookProc? _keyboardProc;

    private bool _isModifierDown;
    private nint _targetHwnd = nint.Zero;
    private readonly Dictionary<nint, byte> _windowOpacities = [];

    public event Action<nint, bool>? AlwaysOnTopToggled;
    public event Action<nint, byte>? OpacityChanged;

    public WindowHookService(WindowManagerSettings settings)
    {
        _settings = settings;
    }

    private Thread? _hookThread;
    private uint _hookThreadId;

    /// <summary>
    /// Kancalar kendi iş parçacığında ve kendi mesaj döngüsünde çalışır. Düşük seviyeli fare/klavye
    /// kancası arayüz iş parçacığında olursa, arayüz meşgulken sistem genelinde imleç takılır.
    /// </summary>
    public void Start()
    {
        if (_hookThread is not null) return;

        using var ready = new ManualResetEventSlim(false);
        _hookThread = new Thread(() => HookThreadMain(ready))
        {
            IsBackground = true,
            Name = "AsiLiKo.WindowManager.Hooks",
            Priority = ThreadPriority.AboveNormal
        };
        _hookThread.Start();
        ready.Wait(TimeSpan.FromSeconds(3));
    }

    private void HookThreadMain(ManualResetEventSlim ready)
    {
        _hookThreadId = NativeMethods.GetCurrentThreadId();
        _mouseProc = MouseHookCallback;
        _keyboardProc = KeyboardHookCallback;

        using (var process = Process.GetCurrentProcess())
        using (var module = process.MainModule)
        {
            nint hMod = NativeMethods.GetModuleHandle(module?.ModuleName);
            _mouseHook = NativeMethods.SetWindowsHookEx(WindowManagerConstants.WhMouseLl, _mouseProc, hMod, 0);
            _keyboardHook = NativeMethods.SetWindowsHookEx(WindowManagerConstants.WhKeyboardLl, _keyboardProc, hMod, 0);
        }
        ready.Set();

        // Kanca geri çağrıları bu döngü sayesinde bu iş parçacığında çalışır
        while (NativeMethods.GetMessage(out _, nint.Zero, 0, 0) > 0)
        {
        }

        if (_mouseHook != nint.Zero) { NativeMethods.UnhookWindowsHookEx(_mouseHook); _mouseHook = nint.Zero; }
        if (_keyboardHook != nint.Zero) { NativeMethods.UnhookWindowsHookEx(_keyboardHook); _keyboardHook = nint.Zero; }
    }

    public void Stop()
    {
        if (_hookThread is not null)
        {
            NativeMethods.PostThreadMessage(_hookThreadId, NativeMethods.WmQuit, nint.Zero, nint.Zero);
            _hookThread.Join(TimeSpan.FromSeconds(2));
            _hookThread = null;
        }

        _isModifierDown = false;
        _targetHwnd = nint.Zero;
    }

    // ─── Klavye Kancası ────────────────────────────────────────────────────────

    private nint KeyboardHookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            var kbd = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            int vk = (int)kbd.vkCode;
            int msg = (int)wParam;

            if (IsTargetModifier(vk))
            {
                bool isDown = msg is WindowManagerConstants.WmKeyDown or WindowManagerConstants.WmSysKeyDown;
                bool isUp = msg is WindowManagerConstants.WmKeyUp or WindowManagerConstants.WmSysKeyUp;

                if (isDown) _isModifierDown = true;
                else if (isUp)
                {
                    _isModifierDown = false;
                    _targetHwnd = nint.Zero;
                }
            }
        }

        return NativeMethods.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private bool IsTargetModifier(int vk) => _settings.ModifierKey switch
    {
        ModifierKeyChoice.Alt  => vk is WindowManagerConstants.VkMenu or WindowManagerConstants.VkLMenu or WindowManagerConstants.VkRMenu,
        ModifierKeyChoice.Win  => vk is WindowManagerConstants.VkLWin or WindowManagerConstants.VkRWin,
        ModifierKeyChoice.Ctrl => vk is WindowManagerConstants.VkControl,
        _                      => false
    };

    private bool CheckModifierState()
    {
        if (_isModifierDown) return true;
        int vk = _settings.ModifierKey switch
        {
            ModifierKeyChoice.Alt  => WindowManagerConstants.VkMenu,
            ModifierKeyChoice.Win  => WindowManagerConstants.VkLWin,
            ModifierKeyChoice.Ctrl => WindowManagerConstants.VkControl,
            _                      => WindowManagerConstants.VkMenu
        };
        return (NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0;
    }

    // ─── Fare Kancası ──────────────────────────────────────────────────────────

    private nint MouseHookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            var mouse = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            int msg = (int)wParam;
            bool modifierActive = CheckModifierState();

            if (modifierActive && !AsiLiKo.Contracts.FullscreenGuard.IsRemoteExcluded())
            {
                // 1. Sol Tık: Boyutlandırma Başlat (AltSnap SC_SIZE)
                if (_settings.EnableResize && msg == WindowManagerConstants.WmLButtonDown)
                {
                    if (TryCaptureTargetWindow(mouse.pt))
                    {
                        NativeMethods.GetWindowRect(_targetHwnd, out var rect);
                        int scSizeCmd = DetermineScSizeCommand(rect, mouse.pt);

                        NativeMethods.ReleaseCapture();
                        nint lParamCoord = (nint)((mouse.pt.Y << 16) | (mouse.pt.X & 0xFFFF));
                        NativeMethods.PostMessage(
                            _targetHwnd,
                            WindowManagerConstants.WmSysCommand,
                            (nint)scSizeCmd,
                            lParamCoord);

                        return (nint)1;
                    }
                }

                // 2. Orta Tık: Always on Top veya aksiyon
                if (msg == WindowManagerConstants.WmMButtonDown)
                {
                    if (TryCaptureTargetWindow(mouse.pt))
                    {
                        ExecuteMiddleClickAction(_targetHwnd);
                        return (nint)1;
                    }
                }

                // 4. Fare Tekerleği: Şeffaflık
                if (_settings.EnableOpacityScroll && msg == WindowManagerConstants.WmMouseWheel)
                {
                    int delta = (short)((mouse.mouseData >> 16) & 0xFFFF);
                    if (TryCaptureTargetWindow(mouse.pt))
                    {
                        AdjustWindowOpacity(_targetHwnd, delta > 0);
                        return (nint)1;
                    }
                }
            }
        }

        return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private static int DetermineScSizeCommand(RECT rect, POINT pt)
    {
        int midX = rect.Left + (rect.Width / 2);
        int midY = rect.Top + (rect.Height / 2);

        bool isLeft = pt.X < midX;
        bool isTop = pt.Y < midY;

        return (isLeft, isTop) switch
        {
            (true, true)   => WindowManagerConstants.ScSizeTopLeft,
            (false, true)  => WindowManagerConstants.ScSizeTopRight,
            (true, false)  => WindowManagerConstants.ScSizeBottomLeft,
            (false, false) => WindowManagerConstants.ScSizeBottomRight
        };
    }

    private bool IsWindowExcluded(nint hwnd)
    {
        var (procExe, title, cls) = GetWindowIdentity(hwnd);

        if (!string.IsNullOrWhiteSpace(_settings.ExcludedProcesses) && !string.IsNullOrEmpty(procExe))
        {
            foreach (string raw in _settings.ExcludedProcesses.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string pattern = raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || raw.Contains('*') ? raw : $"{raw}.exe";
                if (MatchesWildcard(procExe, pattern))
                    return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(_settings.ExcludedWindows))
        {
            string combined = $"{title}|{cls}";
            foreach (string raw in _settings.ExcludedWindows.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (raw.Contains('|'))
                {
                    if (MatchesWildcard(combined, raw))
                        return true;
                }
                else if (MatchesWildcard(cls, raw) || MatchesWildcard(title, raw))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static (string ProcessExe, string Title, string ClassName) GetWindowIdentity(nint hwnd)
    {
        string procExe = string.Empty;
        try
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid != 0)
            {
                using var proc = Process.GetProcessById((int)pid);
                procExe = $"{proc.ProcessName}.exe";
            }
        }
        catch { }

        var clsSb = new System.Text.StringBuilder(256);
        NativeMethods.GetClassName(hwnd, clsSb, clsSb.Capacity);

        var titleSb = new System.Text.StringBuilder(512);
        NativeMethods.GetWindowText(hwnd, titleSb, titleSb.Capacity);

        return (procExe, titleSb.ToString(), clsSb.ToString());
    }

    private static bool MatchesWildcard(string input, string pattern)
    {
        if (string.IsNullOrEmpty(pattern)) return false;
        if (pattern == "*") return true;

        string regexPattern = "^" + System.Text.RegularExpressions.Regex.Escape(pattern)
            .Replace("\\*", ".*")
            .Replace("\\?", ".") + "$";
        return System.Text.RegularExpressions.Regex.IsMatch(input, regexPattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    // ─── Yardımcı Metotlar ─────────────────────────────────────────────────────

    private bool TryCaptureTargetWindow(POINT pt)
    {
        nint rawHwnd = NativeMethods.WindowFromPoint(pt);
        if (rawHwnd == nint.Zero) return false;

        nint rootHwnd = NativeMethods.GetAncestor(rawHwnd, NativeMethods.GaRoot);
        _targetHwnd = rootHwnd != nint.Zero ? rootHwnd : rawHwnd;

        if (!NativeMethods.IsWindow(_targetHwnd)) return false;

        // Masaüstü veya Görev Çubuğunu hareket ettirmeyi engelle
        nint shellHwnd = NativeMethods.GetShellWindow();
        if (_targetHwnd == shellHwnd) return false;

        if (IsWindowExcluded(_targetHwnd))
        {
            _targetHwnd = nint.Zero;
            return false;
        }

        // Eğer pencere Tam Ekran / Ekranı Kapla (Maximized) durumundaysa önce Restore et
        if (NativeMethods.IsZoomed(_targetHwnd))
        {
            NativeMethods.ShowWindow(_targetHwnd, WindowManagerConstants.SwRestore);
        }

        NativeMethods.SetForegroundWindow(_targetHwnd);
        return true;
    }

    private void ExecuteMiddleClickAction(nint hwnd)
    {
        if (_settings.MiddleClickAction == MiddleClickAction.ToggleAlwaysOnTop)
            ToggleAlwaysOnTop(hwnd);
    }

    public void ToggleAlwaysOnTop(nint hwnd)
    {
        if (!NativeMethods.IsWindow(hwnd)) return;

        nint exStyle = NativeMethods.GetWindowLongPtr(hwnd, WindowManagerConstants.GwlExStyle);
        bool isTopmost = ((long)exStyle & WindowManagerConstants.WsExTopmost) != 0;

        nint targetPos = isTopmost ? WindowManagerConstants.HwndNotTopmost : WindowManagerConstants.HwndTopmost;
        NativeMethods.SetWindowPos(
            hwnd,
            targetPos,
            0,
            0,
            0,
            0,
            WindowManagerConstants.SwpNoMove | WindowManagerConstants.SwpNoSize | WindowManagerConstants.SwpShowWindow);

        AlwaysOnTopToggled?.Invoke(hwnd, !isTopmost);
    }

    public void AdjustWindowOpacity(nint hwnd, bool increase)
    {
        if (!NativeMethods.IsWindow(hwnd)) return;

        nint exStyle = NativeMethods.GetWindowLongPtr(hwnd, WindowManagerConstants.GwlExStyle);
        bool hasLayered = ((long)exStyle & WindowManagerConstants.WsExLayered) != 0;

        if (!hasLayered)
        {
            NativeMethods.SetWindowLongPtr(
                hwnd,
                WindowManagerConstants.GwlExStyle,
                exStyle | (nint)WindowManagerConstants.WsExLayered);
        }

        byte currentOpacity = WindowManagerConstants.MaxOpacity;
        if (_windowOpacities.TryGetValue(hwnd, out byte cached))
            currentOpacity = cached;
        else if (hasLayered && NativeMethods.GetLayeredWindowAttributes(hwnd, out _, out byte alpha, out uint flags))
        {
            if ((flags & WindowManagerConstants.LwaAlpha) != 0)
                currentOpacity = alpha;
        }

        int step = _settings.OpacityStep;
        int nextOpacity = increase ? currentOpacity + step : currentOpacity - step;
        byte clamped = (byte)Math.Clamp(nextOpacity, (int)_settings.MinOpacity, (int)WindowManagerConstants.MaxOpacity);

        NativeMethods.SetLayeredWindowAttributes(hwnd, 0, clamped, WindowManagerConstants.LwaAlpha);
        _windowOpacities[hwnd] = clamped;
        OpacityChanged?.Invoke(hwnd, clamped);
    }

    public void Dispose()
    {
        Stop();
    }
}
