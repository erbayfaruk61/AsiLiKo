using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AsiLiKo.Module.BatteryMonitor.Readers;

/// <summary>Bir HID koleksiyonunda bulunan pil alanı (rapor türü, kimliği ve değer aralığı).</summary>
public sealed record HidBatteryField(
    int ReportType,     // 0 = Input, 2 = Feature
    byte ReportId,
    ushort UsagePage,
    ushort Usage,
    ushort LinkCollection,
    int LogicalMin,
    int LogicalMax);

/// <summary>Taranan tek bir HID koleksiyonu (tanılama ekranı ve standart okuyucu için).</summary>
public sealed record HidScanEntry(
    string DevicePath,
    ushort VendorId,
    ushort ProductId,
    ushort UsagePage,
    ushort Usage,
    string ProductName,
    string Manufacturer,
    string Transport,
    IReadOnlyList<HidBatteryField> BatteryFields,
    int FeatureReportLength,
    int InputReportLength);

/// <summary>
/// Markadan bağımsız HID pil raporlarını bulur ve okur. Standart HID tanımında pil seviyesi şu
/// alanlardan biriyle bildirilir:
///   • Generic Device Controls (0x06) / Battery Strength (0x20)
///   • Battery System (0x85) / RemainingCapacity (0x66) veya AbsoluteStateOfCharge (0x65)
/// Değer, alanın mantıksal aralığına göre yüzdeye çevrilir.
/// </summary>
public static class HidBatteryScanner
{
    public const ushort UsagePageGenericDeviceControls = 0x06;
    public const ushort UsageBatteryStrength = 0x20;
    public const ushort UsagePageBatterySystem = 0x85;
    public const ushort UsageRemainingCapacity = 0x66;
    public const ushort UsageAbsoluteStateOfCharge = 0x65;
    public const ushort UsageCharging = 0x44;

    private const int HidpInput = 0;
    private const int HidpFeature = 2;
    private const int HidpStatusSuccess = 0x00110000;
    private const int ValueCapsSize = 72; // HIDP_VALUE_CAPS

    private const int DigcfPresent = 0x02;
    private const int DigcfDeviceInterface = 0x10;
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint FileShareReadWrite = 0x03;
    private const uint OpenExisting = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDeviceInterfaceData
    {
        public int cbSize;
        public Guid InterfaceClassGuid;
        public int Flags;
        public nint Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HiddAttributes
    {
        public int Size;
        public ushort VendorID;
        public ushort ProductID;
        public ushort VersionNumber;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HidpCaps
    {
        public ushort Usage;
        public ushort UsagePage;
        public ushort InputReportByteLength;
        public ushort OutputReportByteLength;
        public ushort FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes;
        public ushort NumberInputButtonCaps;
        public ushort NumberInputValueCaps;
        public ushort NumberInputDataIndices;
        public ushort NumberOutputButtonCaps;
        public ushort NumberOutputValueCaps;
        public ushort NumberOutputDataIndices;
        public ushort NumberFeatureButtonCaps;
        public ushort NumberFeatureValueCaps;
        public ushort NumberFeatureDataIndices;
    }

    [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid hidGuid);
    [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_GetAttributes(SafeFileHandle h, ref HiddAttributes a);
    [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_GetPreparsedData(SafeFileHandle h, out nint p);
    [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_FreePreparsedData(nint p);
    [DllImport("hid.dll", SetLastError = true)] private static extern int HidP_GetCaps(nint p, out HidpCaps caps);
    [DllImport("hid.dll", SetLastError = true)] private static extern int HidP_GetValueCaps(int reportType, byte[] valueCaps, ref ushort length, nint p);
    [DllImport("hid.dll", SetLastError = true)] private static extern int HidP_GetUsageValue(int reportType, ushort usagePage, ushort linkCollection, ushort usage, out uint value, nint p, byte[] report, uint reportLength);
    [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buffer, int length);
    [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_GetInputReport(SafeFileHandle h, byte[] buffer, int length);
    [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool HidD_GetProductString(SafeFileHandle h, StringBuilder b, int len);
    [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool HidD_GetManufacturerString(SafeFileHandle h, StringBuilder b, int len);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint SetupDiGetClassDevs(ref Guid classGuid, string? enumerator, nint hwndParent, int flags);
    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(nint set, nint data, ref Guid guid, int index, ref SpDeviceInterfaceData iface);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(nint set, ref SpDeviceInterfaceData iface, nint detail, int size, out int required, nint data);
    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(nint set);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CancelIoEx(SafeFileHandle h, nint overlapped);

    /// <summary>
    /// Koleksiyon bilgileri (VID/PID, adı, pil alanları) cihaz takılı kaldıkça değişmez; her taramada
    /// cihazlara yeniden sormamak için yol bazında saklanır. Okunamayanlar null olarak tutulur.
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, HidScanEntry?> ProbeCache = new();

    /// <summary>Yanıt vermeyen koleksiyonlar: bir süre tekrar sorgulanmaz (her taramada takılmasın).</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> Unresponsive = new();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint sec, uint disposition, uint flags, nint template);

    /// <summary>Sistemdeki tüm HID koleksiyonlarını, varsa pil alanlarıyla birlikte listeler.</summary>
    public static IReadOnlyList<HidScanEntry> ScanAll()
    {
        var paths = new List<string>();
        HidD_GetHidGuid(out var hidGuid);
        var set = SetupDiGetClassDevs(ref hidGuid, null, nint.Zero, DigcfPresent | DigcfDeviceInterface);
        if (set == nint.Zero || set == new nint(-1)) return [];

        try
        {
            var iface = new SpDeviceInterfaceData { cbSize = Marshal.SizeOf<SpDeviceInterfaceData>() };
            for (int i = 0; SetupDiEnumDeviceInterfaces(set, nint.Zero, ref hidGuid, i, ref iface); i++)
            {
                string? path = GetInterfacePath(set, ref iface);
                if (!string.IsNullOrEmpty(path)) paths.Add(path);
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }

        var results = new System.Collections.Concurrent.ConcurrentBag<HidScanEntry>();

        // Önbellekte olmayan koleksiyonları paralel sorgula: yanıt vermeyen birkaç cihaz taramayı uzatmasın
        Parallel.ForEach(paths, new ParallelOptions { MaxDegreeOfParallelism = 8 }, path =>
        {
            if (ProbeCache.TryGetValue(path, out var cached))
            {
                if (cached is not null) results.Add(cached);
                return;
            }
            if (Unresponsive.TryGetValue(path, out var until) && until > DateTime.UtcNow) return;

            // Erişim hakkı istemeden açmak klavye/fare gibi sistemin kilitlediği koleksiyonlarda da çalışır
            using var handle = CreateFile(path, 0, FileShareReadWrite, nint.Zero, OpenExisting, 0, nint.Zero);
            if (handle.IsInvalid) return;

            // Ürün adı gibi istekler cihaza gider ve yanıt vermeyen cihazda asılı kalabilir
            var probe = Task.Factory.StartNew(() => Probe(path, handle), TaskCreationOptions.LongRunning);
            bool done;
            try { done = probe.Wait(500); }
            catch { ProbeCache[path] = null; return; }

            if (done)
            {
                ProbeCache[path] = probe.Result;
                if (probe.Result is { } entry) results.Add(entry);
            }
            else
            {
                CancelIoEx(handle, nint.Zero);
                Unresponsive[path] = DateTime.UtcNow.AddMinutes(30);
            }
        });

        return results.ToList();
    }

    private static HidScanEntry? Probe(string path, SafeFileHandle handle)
    {
        var attrs = new HiddAttributes { Size = Marshal.SizeOf<HiddAttributes>() };
        if (!HidD_GetAttributes(handle, ref attrs)) return null;
        if (!HidD_GetPreparsedData(handle, out nint preparsed)) return null;

        try
        {
            if (HidP_GetCaps(preparsed, out var caps) != HidpStatusSuccess) return null;

            var fields = new List<HidBatteryField>();
            fields.AddRange(FindBatteryFields(preparsed, HidpFeature, caps.NumberFeatureValueCaps));
            fields.AddRange(FindBatteryFields(preparsed, HidpInput, caps.NumberInputValueCaps));

            return new HidScanEntry(
                path,
                attrs.VendorID,
                attrs.ProductID,
                caps.UsagePage,
                caps.Usage,
                ReadString(handle, HidD_GetProductString),
                ReadString(handle, HidD_GetManufacturerString),
                GetTransport(path),
                fields,
                caps.FeatureReportByteLength,
                caps.InputReportByteLength);
        }
        finally
        {
            HidD_FreePreparsedData(preparsed);
        }
    }

    /// <summary>
    /// Koleksiyonun pil alanını okuyup 0-100 yüzdeye çevirir. Okunamazsa null.
    /// Önce özellik (feature) raporu, sonra giriş raporu istenir.
    /// </summary>
    public static int? TryReadPercent(HidScanEntry entry, int timeoutMs = 700)
    {
        if (entry.BatteryFields.Count == 0) return null;
        if (Unresponsive.TryGetValue(entry.DevicePath, out var until) && until > DateTime.UtcNow) return null;

        // HID rapor istekleri senkron çalışır ve bazı cihazlar hiç yanıt vermez.
        // İsteği ayrı iş parçacığında yapıp süre aşılırsa iptal ediyoruz ki tarama asılı kalmasın.
        using var handle = OpenForQuery(entry.DevicePath);
        if (handle is null) return null;

        var task = Task.Factory.StartNew(() => ReadPercentCore(entry, handle), TaskCreationOptions.LongRunning);
        try
        {
            if (task.Wait(timeoutMs)) return task.Result;
        }
        catch
        {
            return null;
        }

        CancelIoEx(handle, nint.Zero);
        task.Wait(300);
        Unresponsive[entry.DevicePath] = DateTime.UtcNow.AddMinutes(30);
        return null;
    }

    private static int? ReadPercentCore(HidScanEntry entry, SafeFileHandle handle)
    {
        if (!HidD_GetPreparsedData(handle, out nint preparsed)) return null;

        try
        {
            foreach (var field in entry.BatteryFields.OrderByDescending(f => f.ReportType == HidpFeature))
            {
                int length = field.ReportType == HidpFeature ? entry.FeatureReportLength : entry.InputReportLength;
                if (length <= 0) continue;

                var buffer = new byte[length];
                buffer[0] = field.ReportId;
                bool ok = field.ReportType == HidpFeature
                    ? HidD_GetFeature(handle, buffer, length)
                    : HidD_GetInputReport(handle, buffer, length);
                if (!ok) continue;

                if (HidP_GetUsageValue(field.ReportType, field.UsagePage, field.LinkCollection, field.Usage,
                        out uint raw, preparsed, buffer, (uint)length) != HidpStatusSuccess)
                    continue;

                int? percent = ToPercent(field, raw);
                if (percent.HasValue) return percent;
            }
        }
        finally
        {
            HidD_FreePreparsedData(preparsed);
        }
        return null;
    }

    private static int? ToPercent(HidBatteryField field, uint raw)
    {
        long value = raw;
        long min = field.LogicalMin;
        long max = field.LogicalMax;

        // Mantıksal aralık tanımlı değilse değeri doğrudan yüzde kabul et
        if (max <= min)
            return value is >= 0 and <= 100 ? (int)value : null;

        if (value < min || value > max) return null;
        return (int)Math.Round((value - min) * 100.0 / (max - min));
    }

    private static IEnumerable<HidBatteryField> FindBatteryFields(nint preparsed, int reportType, ushort count)
    {
        if (count == 0) yield break;

        var buffer = new byte[count * ValueCapsSize];
        ushort length = count;
        if (HidP_GetValueCaps(reportType, buffer, ref length, preparsed) != HidpStatusSuccess) yield break;

        for (int i = 0; i < length; i++)
        {
            int o = i * ValueCapsSize;
            ushort usagePage = BitConverter.ToUInt16(buffer, o);
            byte reportId = buffer[o + 2];
            ushort linkCollection = BitConverter.ToUInt16(buffer, o + 6);
            bool isRange = buffer[o + 12] != 0;
            int logicalMin = BitConverter.ToInt32(buffer, o + 40);
            int logicalMax = BitConverter.ToInt32(buffer, o + 44);
            ushort usageMin = BitConverter.ToUInt16(buffer, o + 56);
            ushort usageMax = isRange ? BitConverter.ToUInt16(buffer, o + 58) : usageMin;

            foreach (ushort usage in BatteryUsagesFor(usagePage))
            {
                if (usage >= usageMin && usage <= usageMax)
                    yield return new HidBatteryField(reportType, reportId, usagePage, usage, linkCollection, logicalMin, logicalMax);
            }
        }
    }

    private static ushort[] BatteryUsagesFor(ushort usagePage) => usagePage switch
    {
        UsagePageGenericDeviceControls => [UsageBatteryStrength],
        UsagePageBatterySystem => [UsageRemainingCapacity, UsageAbsoluteStateOfCharge],
        _ => []
    };

    private static SafeFileHandle? OpenForQuery(string path)
    {
        // Okuma/yazma ile açmayı dene; sistemin kilitlediği koleksiyonlarda erişimsiz aç (HID IOCTL'leri yine çalışır)
        var h = CreateFile(path, GenericRead | GenericWrite, FileShareReadWrite, nint.Zero, OpenExisting, 0, nint.Zero);
        if (!h.IsInvalid) return h;
        h.Dispose();
        h = CreateFile(path, 0, FileShareReadWrite, nint.Zero, OpenExisting, 0, nint.Zero);
        if (!h.IsInvalid) return h;
        h.Dispose();
        return null;
    }

    private static string? GetInterfacePath(nint set, ref SpDeviceInterfaceData iface)
    {
        SetupDiGetDeviceInterfaceDetail(set, ref iface, nint.Zero, 0, out int required, nint.Zero);
        if (required <= 0) return null;

        nint detail = Marshal.AllocHGlobal(required);
        try
        {
            Marshal.WriteInt32(detail, nint.Size == 8 ? 8 : 6);
            return SetupDiGetDeviceInterfaceDetail(set, ref iface, detail, required, out _, nint.Zero)
                ? Marshal.PtrToStringUni(detail + 4)
                : null;
        }
        finally
        {
            Marshal.FreeHGlobal(detail);
        }
    }

    private delegate bool StringGetter(SafeFileHandle h, StringBuilder b, int len);

    private static string ReadString(SafeFileHandle handle, StringGetter getter)
    {
        var sb = new StringBuilder(256);
        return getter(handle, sb, sb.Capacity * 2) ? sb.ToString().Trim() : string.Empty;
    }

    /// <summary>Aygıt yolundan bağlantı türünü çıkarır (USB, Bluetooth, Bluetooth LE).</summary>
    public static string GetTransport(string path)
    {
        string p = path.ToLowerInvariant();
        if (p.Contains("{00001812-0000-1000-8000-00805f9b34fb}") || p.Contains("bthledevice")) return "Bluetooth LE";
        if (p.Contains("{00001124-0000-1000-8000-00805f9b34fb}") || p.Contains("bthenum")) return "Bluetooth";
        if (p.Contains("usb#") || p.Contains("hid#vid_")) return "USB";
        return "Diğer";
    }

    /// <summary>Aynı fiziksel aygıtın koleksiyonlarını gruplamak için yolun ortak kısmı.</summary>
    public static string GetDeviceGroupKey(HidScanEntry e)
    {
        // \\?\hid#vid_xxxx&pid_yyyy&mi_00&col02#7&abc&0&0001#{guid} → vid/pid + örnek kimliğinin başı
        string p = e.DevicePath.ToLowerInvariant();
        int hash = p.IndexOf('#', p.IndexOf("hid#", StringComparison.Ordinal) + 4);
        string instance = hash > 0 && p.IndexOf('#', hash + 1) > hash
            ? p[(hash + 1)..p.IndexOf('#', hash + 1)]
            : string.Empty;
        int amp = instance.LastIndexOf('&');
        if (amp > 0) instance = instance[..amp]; // koleksiyon sırasını at
        return $"{e.VendorId:X4}:{e.ProductId:X4}:{instance}";
    }
}
