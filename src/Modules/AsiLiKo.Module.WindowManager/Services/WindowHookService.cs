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
    private bool _isMoving;
    private bool _isResizing;

    private nint _targetHwnd = nint.Zero;
    private POINT _startCursor;
    private RECT _startWindowRect;
    private ResizeDirection _resizeDir = ResizeDirection.BottomRight;

    private readonly Dictionary<nint, byte> _windowOpacities = [];

    private enum ResizeDirection
    {
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight
    }

    public event Action<nint, bool>? AlwaysOnTopToggled;
    public event Action<nint, byte>? OpacityChanged;

    public WindowHookService(WindowManagerSettings settings)
    {
        _settings = settings;
    }

    public void Start()
    {
        if (_mouseHook != nint.Zero || _keyboardHook != nint.Zero) return;

        _mouseProc = MouseHookCallback;
        _keyboardProc = KeyboardHookCallback;

        using var process = Process.GetCurrentProcess();
        using var module = process.MainModule;
        nint hMod = NativeMethods.GetModuleHandle(module?.ModuleName);

        _mouseHook = NativeMethods.SetWindowsHookEx(
            WindowManagerConstants.WhMouseLl,
            _mouseProc,
            hMod,
            0);

        _keyboardHook = NativeMethods.SetWindowsHookEx(
            WindowManagerConstants.WhKeyboardLl,
            _keyboardProc,
            hMod,
            0);
    }

    public void Stop()
    {
        if (_mouseHook != nint.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_mouseHook);
            _mouseHook = nint.Zero;
        }

        if (_keyboardHook != nint.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = nint.Zero;
        }

        _isModifierDown = false;
        _isMoving = false;
        _isResizing = false;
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
                    _isMoving = false;
                    _isResizing = false;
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

            if (modifierActive)
            {
                // 1. Sol Tık: Taşıma Başlat
                if (_settings.EnableMove && msg == WindowManagerConstants.WmLButtonDown)
                {
                    if (TryCaptureTargetWindow(mouse.pt))
                    {
                        _isMoving = true;
                        _isResizing = false;
                        _startCursor = mouse.pt;
                        NativeMethods.GetWindowRect(_targetHwnd, out _startWindowRect);
                        return (nint)1; // Olayı yut (pencerenin içine tıklama gitmesin)
                    }
                }

                // 2. Sağ Tık: Boyutlandırma Başlat
                if (_settings.EnableResize && msg == WindowManagerConstants.WmRButtonDown)
                {
                    if (TryCaptureTargetWindow(mouse.pt))
                    {
                        _isResizing = true;
                        _isMoving = false;
                        _startCursor = mouse.pt;
                        NativeMethods.GetWindowRect(_targetHwnd, out _startWindowRect);
                        _resizeDir = DetermineResizeDirection(_startWindowRect, mouse.pt);
                        return (nint)1;
                    }
                }

                // 3. Orta Tık: Always on Top veya aksiyon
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

            // Fare Bırakma Olayları
            if (msg == WindowManagerConstants.WmLButtonUp && _isMoving)
            {
                _isMoving = false;
                _targetHwnd = nint.Zero;
                return (nint)1;
            }

            if (msg == WindowManagerConstants.WmRButtonUp && _isResizing)
            {
                _isResizing = false;
                _targetHwnd = nint.Zero;
                return (nint)1;
            }

            // Fare Hareketi
            if (msg == WindowManagerConstants.WmMouseMove)
            {
                if (_isMoving && _targetHwnd != nint.Zero && NativeMethods.IsWindow(_targetHwnd))
                {
                    int dx = mouse.pt.X - _startCursor.X;
                    int dy = mouse.pt.Y - _startCursor.Y;
                    NativeMethods.SetWindowPos(
                        _targetHwnd,
                        nint.Zero,
                        _startWindowRect.Left + dx,
                        _startWindowRect.Top + dy,
                        0,
                        0,
                        WindowManagerConstants.SwpNoSize | WindowManagerConstants.SwpNoZOrder | WindowManagerConstants.SwpNoActivate | WindowManagerConstants.SwpAsyncWindowPos);
                    return (nint)1;
                }

                if (_isResizing && _targetHwnd != nint.Zero && NativeMethods.IsWindow(_targetHwnd))
                {
                    ApplyResize(mouse.pt);
                    return (nint)1;
                }
            }
        }

        return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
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

        // Eğer pencere Tam Ekran / Ekranı Kapla (Maximized) durumundaysa önce Restore et
        if (NativeMethods.IsZoomed(_targetHwnd))
        {
            NativeMethods.ShowWindow(_targetHwnd, WindowManagerConstants.SwRestore);
        }

        NativeMethods.SetForegroundWindow(_targetHwnd);
        return true;
    }

    private static ResizeDirection DetermineResizeDirection(RECT rect, POINT pt)
    {
        int midX = rect.Left + (rect.Width / 2);
        int midY = rect.Top + (rect.Height / 2);

        bool isLeft = pt.X < midX;
        bool isTop = pt.Y < midY;

        return (isLeft, isTop) switch
        {
            (true, true)   => ResizeDirection.TopLeft,
            (false, true)  => ResizeDirection.TopRight,
            (true, false)  => ResizeDirection.BottomLeft,
            (false, false) => ResizeDirection.BottomRight
        };
    }

    private void ApplyResize(POINT currentPt)
    {
        int dx = currentPt.X - _startCursor.X;
        int dy = currentPt.Y - _startCursor.Y;

        int newLeft = _startWindowRect.Left;
        int newTop = _startWindowRect.Top;
        int newWidth = _startWindowRect.Width;
        int newHeight = _startWindowRect.Height;

        const int minSize = 100;

        switch (_resizeDir)
        {
            case ResizeDirection.BottomRight:
                newWidth = Math.Max(minSize, _startWindowRect.Width + dx);
                newHeight = Math.Max(minSize, _startWindowRect.Height + dy);
                break;

            case ResizeDirection.BottomLeft:
                int potentialW = _startWindowRect.Width - dx;
                if (potentialW >= minSize)
                {
                    newLeft = _startWindowRect.Left + dx;
                    newWidth = potentialW;
                }
                newHeight = Math.Max(minSize, _startWindowRect.Height + dy);
                break;

            case ResizeDirection.TopRight:
                newWidth = Math.Max(minSize, _startWindowRect.Width + dx);
                int potentialH = _startWindowRect.Height - dy;
                if (potentialH >= minSize)
                {
                    newTop = _startWindowRect.Top + dy;
                    newHeight = potentialH;
                }
                break;

            case ResizeDirection.TopLeft:
                int pW = _startWindowRect.Width - dx;
                int pH = _startWindowRect.Height - dy;
                if (pW >= minSize)
                {
                    newLeft = _startWindowRect.Left + dx;
                    newWidth = pW;
                }
                if (pH >= minSize)
                {
                    newTop = _startWindowRect.Top + dy;
                    newHeight = pH;
                }
                break;
        }

        NativeMethods.SetWindowPos(
            _targetHwnd,
            nint.Zero,
            newLeft,
            newTop,
            newWidth,
            newHeight,
            WindowManagerConstants.SwpNoZOrder | WindowManagerConstants.SwpNoActivate | WindowManagerConstants.SwpAsyncWindowPos);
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
