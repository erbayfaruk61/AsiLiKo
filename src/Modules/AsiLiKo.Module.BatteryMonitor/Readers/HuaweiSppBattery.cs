using System.IO;
using System.Net;
using System.Net.Sockets;

namespace AsiLiKo.Module.BatteryMonitor.Readers;

/// <summary>
/// Huawei/Honor kulaklıkların pilini, AI Life uygulamasının kullandığı Bluetooth seri kanalından (RFCOMM) okur.
/// Windows bu kulaklıkların pilini yalnızca "eller serbest" bağlantısı açıkken görür; bu kanal her zaman yanıt verir.
///
/// Paket: 'Z' + uzunluk(2, büyük uçlu, gövde+1) + 0x00 + gövde + CRC16-XMODEM(2).
/// Gövde: komut(2) + parametreler (tür, uzunluk, değer). Pil: komut 01 08; yanıtta 1=genel, 2=sol/sağ/kutu, 3=şarj.
/// Protokol bilgisi OpenFreebuds projesinin belgelediği davranıştan alınmıştır (kod kopyalanmadı).
/// </summary>
internal static class HuaweiSppBattery
{
    public sealed record Result(int Global, int? Left, int? Right, int? Case, bool Charging);

    // kısayol: kanal numaraları model listesinden değil denemeyle bulunuyor (5i: 16, yeni modeller: 1); yeni bir model yanıt vermezse listeye ekle
    private static readonly int[] Channels = [16, 1];
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(2);
    private static readonly Dictionary<ulong, (DateTime At, Result? Value)> Cache = [];

    public static bool IsHuawei(string name) =>
        name.StartsWith("HUAWEI", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("HONOR", StringComparison.OrdinalIgnoreCase);

    /// <summary>Pil bilgisini okur; her kulaklığa en fazla 2 dakikada bir bağlanır.</summary>
    public static async Task<Result?> ReadAsync(ulong address, CancellationToken ct)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(address, out var c) && DateTime.UtcNow - c.At < CacheDuration) return c.Value;
        }

        Result? result = null;
        var log = new System.Text.StringBuilder($"{DateTime.Now:HH:mm:ss} {address:X12}\n");
        foreach (int channel in Channels)
        {
            result = await TryChannelAsync(address, channel, ct, log);
            if (result is not null) break;
        }
        WriteLog(log.ToString());

        lock (Cache) Cache[address] = (DateTime.UtcNow, result);
        return result;
    }

    // Son denemenin özeti: %APPDATA%\AsiLiKo\huawei-spp.log (her denemede üzerine yazılır)
    private static void WriteLog(string text)
    {
        try
        {
            File.WriteAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AsiLiKo", "huawei-spp.log"), text);
        }
        catch { }
    }

    private static async Task<Result?> TryChannelAsync(ulong address, int channel, CancellationToken ct, System.Text.StringBuilder log)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            using var socket = new Socket(BluetoothEndPoint.Family, SocketType.Stream, (ProtocolType)3 /* BTHPROTO_RFCOMM */);
            // ConnectAsync (ConnectEx) önce bağlama ister ve Bluetooth soketinde "geçersiz değişken" verir; düz Connect kullan.
            // Zaman aşımında soketi kapatmak bekleyen Connect'i sonlandırır.
            using (timeout.Token.Register(socket.Dispose))
                await Task.Run(() => socket.Connect(new BluetoothEndPoint(address, channel)), timeout.Token);
            await socket.SendAsync(BuildBatteryRequest(), SocketFlags.None, timeout.Token);

            var buffer = new byte[2048];
            int length = 0;
            while (length < buffer.Length)
            {
                int n = await socket.ReceiveAsync(buffer.AsMemory(length), SocketFlags.None, timeout.Token);
                if (n == 0) break;
                length += n;
                if (TryParseBattery(buffer.AsSpan(0, length)) is { } result)
                {
                    log.AppendLine($"kanal {channel}: {result}\nham: {Convert.ToHexString(buffer, 0, Math.Min(length, 128))}");
                    return result;
                }
            }
            log.AppendLine($"kanal {channel}: bağlandı, pil yanıtı yok ({length} bayt): {Convert.ToHexString(buffer, 0, Math.Min(length, 64))}");
        }
        catch (Exception ex)
        {
            // Kanal yok, kulaklık meşgul veya zaman aşımı
            log.AppendLine($"kanal {channel}: {ex.GetType().Name}: {ex.Message}");
        }
        return null;
    }

    internal static byte[] BuildBatteryRequest()
    {
        byte[] body = [0x01, 0x08, 1, 0, 2, 0, 3, 0];
        var packet = new List<byte> { 0x5A, (byte)((body.Length + 1) >> 8), (byte)(body.Length + 1), 0x00 };
        packet.AddRange(body);
        ushort crc = Crc16Xmodem(packet.ToArray());
        packet.Add((byte)(crc >> 8));
        packet.Add((byte)crc);
        return [.. packet];
    }

    /// <summary>Gelen veride pil yanıtını (01 08) veya pil bildirimini (01 27) arar.</summary>
    internal static Result? TryParseBattery(ReadOnlySpan<byte> data)
    {
        for (int i = 0; i + 6 <= data.Length; i++)
        {
            if (data[i] != 0x5A || data[i + 3] != 0x00) continue;
            int len = (data[i + 1] << 8) | data[i + 2];
            int total = 3 + len + 2;
            if (len < 3 || i + total > data.Length) continue;

            var packet = data.Slice(i, total);
            ushort crc = (ushort)((packet[^2] << 8) | packet[^1]);
            if (Crc16Xmodem(packet[..^2]) != crc) continue;
            if (packet[4] != 0x01 || (packet[5] != 0x08 && packet[5] != 0x27)) continue;

            int? global = null, left = null, right = null, caseLevel = null;
            bool charging = false;
            for (int p = 6; p + 2 <= 3 + len;)
            {
                byte type = packet[p], plen = packet[p + 1];
                if (p + 2 + plen > 3 + len) break;
                var value = packet.Slice(p + 2, plen);
                if (type == 1 && plen == 1) global = value[0];
                else if (type == 2 && plen == 3) { left = value[0]; right = value[1]; caseLevel = value[2]; }
                else if (type == 3) charging = value.IndexOf((byte)1) >= 0;
                p += 2 + plen;
            }

            if (global is null && left is null) continue;
            int overall = global ?? Math.Max(left ?? 0, right ?? 0);
            if (BatteryValue.Percent(overall) is not int checkedOverall) continue;
            return new Result(checkedOverall, Valid(left), Valid(right), Valid(caseLevel), charging);
        }
        return null;
    }

    // 0, o parçanın bildirilmediği anlamına geliyor (ör. kulaklık kutuda değilken kutu)
    private static int? Valid(int? v) => v is > 0 and <= 100 ? v : null;

    private static ushort Crc16Xmodem(ReadOnlySpan<byte> data)
    {
        ushort crc = 0;
        foreach (byte b in data)
        {
            crc ^= (ushort)(b << 8);
            for (int k = 0; k < 8; k++)
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return crc;
    }

    /// <summary>Windows SOCKADDR_BTH (paketlenmiş, 30 bayt): aile, adres, servis GUID'i, kanal.</summary>
    private sealed class BluetoothEndPoint(ulong address, int channel) : EndPoint
    {
        public const AddressFamily Family = (AddressFamily)32; // AF_BTH

        public override AddressFamily AddressFamily => Family;

        public override SocketAddress Serialize()
        {
            var sa = new SocketAddress(Family, 30);
            for (int i = 0; i < 8; i++) sa[2 + i] = (byte)(address >> (8 * i));
            // 10..25: servis GUID'i boş (kanal numarası kullanılıyor)
            for (int i = 0; i < 4; i++) sa[26 + i] = (byte)(channel >> (8 * i));
            return sa;
        }
    }
}
