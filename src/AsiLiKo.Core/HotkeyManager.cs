using System.Runtime.InteropServices;
using System.Windows.Interop;
using AsiLiKo.Contracts;

namespace AsiLiKo.Core;

/// <summary>
/// Windows RegisterHotKey API üzerinden global kısayolları yönetir.
/// Kısayollar sahip (modül) kimliğine göre gruplanır; böylece bir modül
/// durdurulduğunda ya da kısayolları değiştiğinde yalnızca onun kısayolları
/// kaldırılıp yeniden kaydedilebilir.
/// </summary>
public sealed class HotkeyManager : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(nint hWnd, int id);

    private const int WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;

    private nint _hwnd;
    private HwndSource? _hwndSource;
    private readonly Dictionary<int, Action> _callbacks = new();
    private readonly Dictionary<string, List<int>> _idsByOwner = new();
    private readonly Dictionary<string, List<HotkeyDescriptor>> _pendingByOwner = new();
    private int _nextId = 9000;
    private bool _disposed;

    /// <summary>
    /// Duraklatıldığında global kısayolların tetiklenmesini engeller.
    /// </summary>
    public bool IsPaused { get; set; } = false;

    /// <summary>Kısayol penceresine bağlanıldı mı?</summary>
    public bool IsAttached => _hwnd != nint.Zero;

    /// <summary>
    /// Bir kısayol kaydedilemediğinde (ör. başka bir uygulama aynı tuşu kullanıyorsa) tetiklenir.
    /// </summary>
    public event Action<HotkeyDescriptor>? RegistrationFailed;

    public void Attach(System.Windows.Window helperWindow)
    {
        if (IsAttached) return;

        var helper = new WindowInteropHelper(helperWindow);
        if (helper.Handle == nint.Zero)
        {
            helper.EnsureHandle();
        }

        _hwnd = helper.Handle;
        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);

        // Pencere bağlanmadan önce istenen kısayolları şimdi kaydet
        foreach (var (owner, descriptors) in _pendingByOwner.ToList())
        {
            RegisterFor(owner, descriptors);
        }
        _pendingByOwner.Clear();
    }

    /// <summary>
    /// Sahibine ait mevcut kısayolları kaldırır ve verilen kısayolları kaydeder.
    /// Pencere henüz bağlanmadıysa kayıt bağlanma anına ertelenir.
    /// </summary>
    public void RegisterFor(string ownerId, IEnumerable<HotkeyDescriptor> descriptors)
    {
        if (_disposed) return;

        UnregisterFor(ownerId);

        var list = descriptors.ToList();
        if (list.Count == 0) return;

        if (!IsAttached)
        {
            _pendingByOwner[ownerId] = list;
            return;
        }

        var ids = new List<int>(list.Count);
        foreach (var d in list)
        {
            if (d.Key == Key.None) continue;

            int id = _nextId++;
            uint mods = (uint)d.Modifiers | ModNoRepeat;
            if (RegisterHotKey(_hwnd, id, mods, (uint)d.Key))
            {
                _callbacks[id] = d.OnPressed;
                ids.Add(id);
            }
            else
            {
                RegistrationFailed?.Invoke(d);
            }
        }

        _idsByOwner[ownerId] = ids;
    }

    /// <summary>Sahibine ait tüm kısayolları kaldırır.</summary>
    public void UnregisterFor(string ownerId)
    {
        _pendingByOwner.Remove(ownerId);

        if (!_idsByOwner.Remove(ownerId, out var ids)) return;
        foreach (var id in ids)
        {
            if (IsAttached) UnregisterHotKey(_hwnd, id);
            _callbacks.Remove(id);
        }
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg != WmHotkey || IsPaused) return nint.Zero;

        if (_callbacks.TryGetValue((int)wParam, out var cb))
        {
            handled = true;
            try
            {
                cb();
            }
            catch
            {
                // Bir modülün kısayol hatası mesaj döngüsünü çökertmesin
            }
        }
        return nint.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        foreach (var owner in _idsByOwner.Keys.ToList())
            UnregisterFor(owner);

        _callbacks.Clear();
        _pendingByOwner.Clear();
        _hwndSource?.RemoveHook(WndProc);
    }
}
