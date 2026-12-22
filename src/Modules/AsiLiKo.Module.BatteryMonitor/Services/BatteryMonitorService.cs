using AsiLiKo.Module.BatteryMonitor.Constants;
using AsiLiKo.Module.BatteryMonitor.Models;
using AsiLiKo.Module.BatteryMonitor.Readers;

namespace AsiLiKo.Module.BatteryMonitor.Services;

/// <summary>
/// Tüm donanım okuyucularını çalıştırır, pil geçmişi ve düşük pil uyarılarını yönetir.
/// </summary>
public sealed class BatteryMonitorService : IDisposable
{
    private readonly BatteryMonitorSettings _settings;

    private readonly CorsairDeviceReader    _corsair    = new();
    private readonly SteelSeriesDeviceReader _steelSeries = new();
    private readonly LogitechDeviceReader   _logitech   = new();
    private readonly RazerDeviceReader      _razer      = new();
    private readonly HyperXDeviceReader     _hyperX     = new();
    private readonly PlayStationDeviceReader _playStation = new();
    private readonly XboxControllerReader   _xbox       = new();
    private readonly BluetoothDeviceReader  _bluetooth  = new();
    private readonly BleGattBatteryReader   _bleGatt    = new();
    private readonly GenericHidBatteryReader _genericHid = new();

    private readonly Dictionary<string, BatteryDeviceInfo> _trackedDevices = [];
    private readonly HashSet<string> _notifiedLowKeys      = [];
    private readonly HashSet<string> _notifiedCriticalKeys = [];
    private readonly HashSet<string> _notifiedFullKeys     = [];
    private readonly HashSet<string> _initialSeenDevices   = [];
    private readonly SemaphoreSlim _pollLock = new(1, 1);

    private CancellationTokenSource? _cts;
    private PeriodicTimer? _timer;

    public event Action<IReadOnlyList<BatteryDeviceInfo>>? DevicesUpdated;
    public event Action<BatteryDeviceInfo>? LowBatteryDetected;
    public event Action<BatteryDeviceInfo>? CriticalBatteryDetected;
    public event Action<BatteryDeviceInfo>? BatteryFullDetected;

    public bool IsRunning => _cts is not null;

    public IReadOnlyList<BatteryDeviceInfo> CurrentDevices =>
        _trackedDevices.Values
            .OrderByDescending(d => d.IsConnected)
            .ThenBy(d => d.Kind)
            .ThenBy(d => d.Name)
            .ToList();

    public BatteryMonitorService(BatteryMonitorSettings settings)
    {
        _settings = settings;
        LoadCachedDevices();
    }

    public void Start()
    {
        Stop();
        _cts   = new CancellationTokenSource();
        _timer = new PeriodicTimer(TimeSpan.FromSeconds(_settings.PollIntervalSeconds));
        _ = RunLoopAsync(_cts.Token);
    }

    public void RestartTimer()
    {
        if (_cts is null) return;
        Start();
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _timer?.Dispose();
        _timer = null;
    }

    public async Task RefreshNowAsync()
    {
        await PollAllAsync(CancellationToken.None);
    }

    // ─── private helpers ────────────────────────────────────────────────────

    private IEnumerable<IDeviceReader> GetActiveReaders()
    {
        var r = _settings.EnabledReaders;
        if (r.Corsair)     yield return _corsair;
        if (r.SteelSeries) yield return _steelSeries;
        if (r.Logitech)    yield return _logitech;
        if (r.Razer)       yield return _razer;
        if (r.HyperX)      yield return _hyperX;
        if (r.PlayStation) yield return _playStation;
        if (r.Xbox)        yield return _xbox;
        if (r.Bluetooth)   yield return _bluetooth;
        if (r.BleGatt)     yield return _bleGatt;
        if (r.GenericHid)  yield return _genericHid;
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        await PollAllAsync(ct);
        while (_timer is not null && await _timer.WaitForNextTickAsync(ct))
            await PollAllAsync(ct);
    }

    private async Task PollAllAsync(CancellationToken ct)
    {
        if (!await _pollLock.WaitAsync(0, ct)) return;
        try
        {
            var tasks   = GetActiveReaders().Select(r => SafeReadAsync(r, ct));
            var batches = await Task.WhenAll(tasks);

            var liveByKey  = new Dictionary<string, BatteryDeviceInfo>();
            var bleByName  = new Dictionary<string, BatteryDeviceInfo>(StringComparer.OrdinalIgnoreCase);

            foreach (var batch in batches)
            {
                foreach (var item in batch)
                {
                    if (item.SourceReader == _bleGatt.Name)
                        bleByName[item.Name] = item;
                    liveByKey[item.Key] = item;
                }
            }

            // Bluetooth + BLE GATT tekilleştirme
            foreach (var btDevice in liveByKey.Values.Where(d => d.SourceReader == _bluetooth.Name).ToList())
            {
                if (bleByName.TryGetValue(btDevice.Name, out var bleMatch))
                {
                    // Windows pil bilgisini vermiyor ama GATT ile okunabildiyse GATT kaydı kalsın
                    if (btDevice.BatteryUnsupported && bleMatch.Percent.HasValue)
                    {
                        liveByKey.Remove(btDevice.Key);
                        continue;
                    }
                    if (bleMatch.SubBatteries.Count > 0 && btDevice.SubBatteries.Count == 0)
                        btDevice.SubBatteries.AddRange(bleMatch.SubBatteries);
                    liveByKey.Remove(bleMatch.Key);
                }
            }

            // Standart HID okuyucusu, Bluetooth okuyucularının zaten bulduğu bir cihazı tekrar eklemesin
            var namesWithBattery = liveByKey.Values
                .Where(d => d.SourceReader != _genericHid.Name && d.Percent.HasValue)
                .Select(d => d.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var hidNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var hidDevice in liveByKey.Values.Where(d => d.SourceReader == _genericHid.Name).ToList())
            {
                if (namesWithBattery.Contains(hidDevice.Name))
                    liveByKey.Remove(hidDevice.Key);
                else
                    hidNames.Add(hidDevice.Name);
            }
            // HID üzerinden pili okunabilen cihazın "pil göndermiyor" kaydını kaldır
            foreach (var unsupported in liveByKey.Values.Where(d => d.BatteryUnsupported && hidNames.Contains(d.Name)).ToList())
                liveByKey.Remove(unsupported.Key);

            var now = DateTime.Now;

            // Eski/çevrimdışı önbellekte kalmış aynı isimli kopya cihazları temizle (uyku modu tekilleştirme)
            foreach (var (liveKey, liveDev) in liveByKey)
            {
                foreach (var staleKey in _trackedDevices
                             .Where(kv => kv.Key != liveKey &&
                                          !liveByKey.ContainsKey(kv.Key) &&
                                          string.Equals(kv.Value.Name, liveDev.Name, StringComparison.OrdinalIgnoreCase))
                             .Select(kv => kv.Key)
                             .ToList())
                {
                    _trackedDevices.Remove(staleKey);
                    _settings.CachedDevices.Remove(staleKey);
                }
            }
            foreach (var (key, live) in liveByKey)
            {
                int? prevPercent = null;
                if (_trackedDevices.TryGetValue(key, out var existing))
                {
                    prevPercent = existing.Percent;
                    existing.Percent    = live.Percent;
                    existing.IsCharging = live.IsCharging;
                    existing.IsConnected = live.IsConnected;
                    existing.Millivolts = live.Millivolts;
                    existing.LastUpdated = now;
                    if (live.Percent == 100) existing.LastFullyCharged = now;
                    existing.SourceReader = live.SourceReader;
                    existing.ConnectionVia = live.ConnectionVia;
                    existing.BatteryUnsupported = live.BatteryUnsupported;
                    existing.SubBatteries.Clear();
                    existing.SubBatteries.AddRange(live.SubBatteries);
                    AppendHistory(existing, now);
                }
                else
                {
                    live.LastUpdated = now;
                    AppendHistory(live, now);
                    _trackedDevices[key] = live;
                }

                var current = _trackedDevices[key];

                // Pil göndermeyen cihazlar yalnızca bilgi amaçlı listelenir: önbellek ve bildirim yok
                if (current.BatteryUnsupported) continue;

                // Önbellek güncelle
                _settings.CachedDevices[key] = new CachedDeviceState
                {
                    Name        = current.Name,
                    Kind        = current.Kind,
                    ConnectionVia = current.ConnectionVia,
                    Percent     = current.Percent,
                    LastUpdated = current.LastUpdated,
                    LastFullyCharged = current.LastFullyCharged
                };

                // Bildirim mantığı: Gözü kapalı veya takibi bırakılmış cihazlar için bildirim gönderme
                int threshold = _settings.GetEffectiveLowThreshold(key);
                int criticalThreshold = _settings.CriticalBatteryThreshold;
                bool isSuppressed = _settings.HiddenDeviceKeys.Contains(key) || _settings.UntrackedDeviceKeys.Contains(key);

                if (_settings.EnableLowBatteryNotifications && !isSuppressed &&
                    current.IsConnected && !current.IsCharging && current.Percent.HasValue)
                {
                    int pct = current.Percent.Value;
                    if (pct <= criticalThreshold)
                    {
                        _notifiedLowKeys.Add(key);
                        if (_notifiedCriticalKeys.Add(key))
                            CriticalBatteryDetected?.Invoke(current);
                    }
                    else if (pct <= threshold)
                    {
                        if (_notifiedLowKeys.Add(key))
                            LowBatteryDetected?.Invoke(current);
                    }
                }

                if (current.IsCharging || (current.Percent.HasValue && current.Percent.Value > threshold + 5))
                    _notifiedLowKeys.Remove(key);
                if (current.IsCharging || (current.Percent.HasValue && current.Percent.Value > criticalThreshold + 5))
                    _notifiedCriticalKeys.Remove(key);

                // Pil %100 bildirimi: Sadece şarjdayken veya pil %99'dan %100'e yeni geçtiğinde bildir.
                // Uygulama açılışında zaten %100 olan cihazları açılışta asla bildirme.
                bool isInitialPollForDevice = _initialSeenDevices.Add(key);

                if (_settings.NotifyBatteryFull && !isSuppressed && current.IsConnected && current.Percent == 100)
                {
                    if (isInitialPollForDevice)
                    {
                        // Açılışta veya ilk tespit edildiğinde zaten %100 ise listeye ekle ama bildirim basma
                        _notifiedFullKeys.Add(key);
                    }
                    else if (prevPercent.HasValue && prevPercent.Value < 100)
                    {
                        // Gerçekten %99 veya altından %100'e yükselmişse bildir
                        if (_notifiedFullKeys.Add(key))
                        {
                            BatteryFullDetected?.Invoke(current);
                        }
                    }
                    else
                    {
                        _notifiedFullKeys.Add(key);
                    }
                }
                else if (current.Percent.HasValue && current.Percent.Value < 98)
                {
                    _notifiedFullKeys.Remove(key);
                }
            }

            // Bağlantısı kesilen cihazlar
            foreach (var key in _trackedDevices.Keys.ToList())
            {
                if (liveByKey.ContainsKey(key)) continue;
                if (_settings.RememberLastCharge)
                {
                    _trackedDevices[key].IsConnected = false;
                    _trackedDevices[key].IsCharging  = false;
                }
                else
                {
                    _trackedDevices.Remove(key);
                }
            }

            DevicesUpdated?.Invoke(CurrentDevices);
        }
        catch (OperationCanceledException) { /* durdurma sırasında beklenen */ }
        finally { _pollLock.Release(); }
    }

    private static async Task<IReadOnlyList<BatteryDeviceInfo>> SafeReadAsync(
        IDeviceReader reader, CancellationToken ct)
    {
        try   { return await reader.ReadAsync(ct); }
        catch { return [];                          }
    }

    private static void AppendHistory(BatteryDeviceInfo device, DateTime timestamp)
    {
        if (!device.Percent.HasValue) return;
        device.History.Add(new BatteryHistoryPoint(timestamp, device.Percent.Value, device.IsCharging));
        if (device.History.Count > BatteryMonitorConstants.MaxHistoryPoints)
            device.History.RemoveAt(0);
    }

    private void LoadCachedDevices()
    {
        if (!_settings.RememberLastCharge) return;
        foreach (var (key, cached) in _settings.CachedDevices)
        {
            _trackedDevices[key] = new BatteryDeviceInfo
            {
                Key          = key,
                Name         = cached.Name,
                Kind         = cached.Kind,
                ConnectionVia = cached.ConnectionVia,
                Percent      = cached.Percent,
                IsConnected  = false,
                LastUpdated  = cached.LastUpdated,
                LastFullyCharged = cached.LastFullyCharged
            };
        }
    }

    public void Dispose()
    {
        Stop();
        _pollLock.Dispose();
    }
}
