using System.Runtime.InteropServices;
using System.Windows.Interop;
using AsiLiKo.Contracts;

namespace AsiLiKo.Core;

/// <summary>
/// Windows RegisterHotKey API üzerinden global kısayolları yönetir.
/// </summary>
public sealed class HotkeyManager : IDisposable
{
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint hWnd, int id);

    private const int WmHotkey = 0x0312;
    private nint _hwnd;
    private HwndSource? _hwndSource;
    private readonly Dictionary<int, Action> _callbacks = new();
    private int _nextId = 9000;

    /// <summary>
    /// Duraklatıldığında global kısayolların tetiklenmesini engeller.
    /// </summary>
    public bool IsPaused { get; set; } = false;

    public void Attach(System.Windows.Window helperWindow)
    {
        var helper = new WindowInteropHelper(helperWindow);
        if (helper.Handle == nint.Zero)
        {
            helper.EnsureHandle();
        }

        _hwnd = helper.Handle;
        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);
    }

    public int Register(HotkeyDescriptor descriptor)
    {
        int id = _nextId++;
        uint mods = (uint)descriptor.Modifiers;
        uint vk = (uint)descriptor.Key;
        if (RegisterHotKey(_hwnd, id, mods, vk))
            _callbacks[id] = descriptor.OnPressed;
        return id;
    }

    public void Unregister(int id)
    {
        UnregisterHotKey(_hwnd, id);
        _callbacks.Remove(id);
    }

    public void RegisterAll(IEnumerable<HotkeyDescriptor> descriptors)
    {
        foreach (var d in descriptors) Register(d);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (IsPaused) return nint.Zero;
        if (msg == WmHotkey && _callbacks.TryGetValue((int)wParam, out var cb))
        {
            cb();
            handled = true;
        }
        return nint.Zero;
    }

    public void Dispose()
    {
        foreach (var id in _callbacks.Keys) UnregisterHotKey(_hwnd, id);
        _callbacks.Clear();
        _hwndSource?.RemoveHook(WndProc);
    }
}
