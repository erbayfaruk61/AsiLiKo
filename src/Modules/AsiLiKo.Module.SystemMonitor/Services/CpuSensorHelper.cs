using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Principal;
using System.Text.Json;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

namespace AsiLiKo.Module.SystemMonitor.Services;

/// <summary>
/// Gerçek CPU sıcaklığı için yönetici yetkili küçük yardımcı süreç.
///
/// CPU sıcaklığı yalnızca bir çekirdek sürücüsüyle (PawnIO) ve yönetici yetkisiyle okunabilir.
/// AsiLiKo normal yetkiyle çalıştığı için, kullanıcı bir kez onay verdiğinde "AsiLiKo Sensor"
/// adlı bir zamanlanmış görev oluşturulur. Görev oturum açılınca yönetici yetkisiyle
/// <c>AsiLiKo.exe --sensor-helper</c> çalıştırır; bu süreç yalnızca sensörleri okuyup sonucu
/// <see cref="DataPath"/> dosyasına yazar ve AsiLiKo kapanınca kendini kapatır.
/// </summary>
public static class CpuSensorHelper
{
    public const string TaskName = "AsiLiKo Sensor";
    private const string MainMutexName = "Local\\AsiLiKo_SingleInstance_App";
    private const string PawnIoSetupUrl = "https://github.com/namazso/PawnIO.Setup/releases/latest/download/PawnIO_setup.exe";

    public static string DataPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AsiLiKo", "sensors.json");

    public sealed record SensorData(int? Cpu, int? Gpu, string? CpuSensor, DateTime Utc);

    // ══ Durum ════════════════════════════════════════════════════════════════

    public static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>PawnIO sürücüsü kurulu mu (sürücü hizmeti kayıtlı mı)?</summary>
    public static bool IsPawnIoInstalled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
            return key is not null;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsTaskInstalled() => RunSchtasks($"/query /tn \"{TaskName}\"") == 0;

    /// <summary>Yardımcının yazdığı son veriyi okur; 8 saniyeden eskiyse null.</summary>
    public static SensorData? ReadFresh()
    {
        try
        {
            var info = new FileInfo(DataPath);
            if (!info.Exists || (DateTime.UtcNow - info.LastWriteTimeUtc).TotalSeconds > 8) return null;
            return JsonSerializer.Deserialize<SensorData>(File.ReadAllText(DataPath));
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Görev kuruluysa ve yardımcı çalışmıyorsa başlatır (yetki istemez).</summary>
    public static void EnsureRunning()
    {
        if (ReadFresh() is not null) return;
        if (IsTaskInstalled()) RunSchtasks($"/run /tn \"{TaskName}\"");
    }

    // ══ Kurulum (yönetici olarak: --sensor-setup / --sensor-remove) ══════════

    /// <summary>Kurulumu yönetici yetkisiyle başlatır (UAC onayı istenir). Bitince true döner.</summary>
    public static async Task<bool> RequestSetupAsync(bool remove = false)
    {
        string? exe = Environment.ProcessPath;
        if (exe is null) return false;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(exe, remove ? "--sensor-remove" : "--sensor-setup")
            {
                UseShellExecute = true,
                Verb = "runas"
            });
            if (process is null) return false;
            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch
        {
            return false; // kullanıcı UAC'yi reddetti
        }
    }

    /// <summary>Yönetici sürecinde çalışır: gerekirse PawnIO'yu kurar, görevi oluşturur ve başlatır.</summary>
    public static async Task<int> SetupAsync(Action<string> log)
    {
        if (!IsPawnIoInstalled())
        {
            string setup = Path.Combine(Path.GetTempPath(), "PawnIO_setup.exe");
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("AsiLiKo");
                await File.WriteAllBytesAsync(setup, await http.GetByteArrayAsync(PawnIoSetupUrl));
                log("PawnIO kurulumu başlatılıyor");
                using var p = Process.Start(new ProcessStartInfo(setup) { UseShellExecute = true });
                if (p is not null) await p.WaitForExitAsync();
            }
            catch (Exception ex)
            {
                log($"PawnIO indirilemedi/kurulamadı: {ex.Message}");
                return 2;
            }
            finally
            {
                try { File.Delete(setup); } catch { }
            }

            if (!IsPawnIoInstalled())
            {
                log("PawnIO kurulmadı (kurulum iptal edilmiş olabilir)");
                return 3;
            }
        }

        string? exe = Environment.ProcessPath;
        if (exe is null) return 4;

        string user = WindowsIdentity.GetCurrent().Name;
        string xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>AsiLiKo: CPU sıcaklığını okuyan yardımcı. AsiLiKo kapanınca kendini kapatır.</Description></RegistrationInfo>
              <Triggers>
                <LogonTrigger><Enabled>true</Enabled><UserId>{System.Security.SecurityElement.Escape(user)}</UserId><Delay>PT15S</Delay></LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{System.Security.SecurityElement.Escape(user)}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Priority>7</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec><Command>{System.Security.SecurityElement.Escape(exe)}</Command><Arguments>--sensor-helper</Arguments></Exec>
              </Actions>
            </Task>
            """;
        string xmlPath = Path.Combine(Path.GetTempPath(), "AsiLiKo_sensor_task.xml");
        await File.WriteAllTextAsync(xmlPath, xml, System.Text.Encoding.Unicode);
        int code = RunSchtasks($"/create /tn \"{TaskName}\" /xml \"{xmlPath}\" /f");
        try { File.Delete(xmlPath); } catch { }
        if (code != 0)
        {
            log($"Zamanlanmış görev oluşturulamadı (kod {code})");
            return 5;
        }

        RunSchtasks($"/run /tn \"{TaskName}\"");
        log("Sensör yardımcısı kuruldu ve başlatıldı");
        return 0;
    }

    public static int Remove(Action<string> log)
    {
        RunSchtasks($"/end /tn \"{TaskName}\"");
        int code = RunSchtasks($"/delete /tn \"{TaskName}\" /f");
        try { File.Delete(DataPath); } catch { }
        log($"Sensör yardımcısı kaldırıldı (kod {code})");
        return 0;
    }

    private static int RunSchtasks(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (p is null) return -1;
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit(15000);
            return p.ExitCode;
        }
        catch
        {
            return -1;
        }
    }

    // ══ Yardımcı döngüsü (yönetici olarak: --sensor-helper) ══════════════════

    public static void RunHelperLoop(Action<string> log)
    {
        var computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true };
        computer.Open();
        log($"Sensör yardımcısı başladı (yönetici: {IsElevated()}, PawnIO: {IsPawnIoInstalled()})");
        Directory.CreateDirectory(Path.GetDirectoryName(DataPath)!);

        DateTime lastMainSeen = DateTime.UtcNow;
        bool mainSeen = false;
        bool loggedSensors = false;
        try
        {
            while (true)
            {
                // AsiLiKo kapanınca hemen çık: yardımcı aynı exe'den çalıştığı için dosyayı kilitler ve
                // güncelleme/derleme exe'nin üzerine yazamaz (güncelleme 10 sn dener). Oturum açılışında
                // AsiLiKo'dan önce başlamış olabilir; onu ilk kez görene kadar 2 dakika bekle.
                if (Mutex.TryOpenExisting(MainMutexName, out var mutex)) { mutex.Dispose(); lastMainSeen = DateTime.UtcNow; mainSeen = true; }
                else if ((DateTime.UtcNow - lastMainSeen).TotalSeconds > (mainSeen ? 3 : 120)) break;

                var cpu = computer.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);
                cpu?.Update();
                var gpu = computer.Hardware.FirstOrDefault(h => h.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel);
                gpu?.Update();

                var (cpuTemp, cpuSensor) = cpu is null ? (null, null) : PickCpuTemperature(cpu);
                int? gpuTemp = null;
                var gpuCore = gpu?.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature && s.Name.Contains("Core", StringComparison.OrdinalIgnoreCase));
                if (gpuCore?.Value is float g and > 10 and < 125) gpuTemp = (int)Math.Round(g);

                if (!loggedSensors && cpu is not null && cpuTemp is not null)
                {
                    loggedSensors = true;
                    log($"CPU: {cpu.Name}; kullanılan sensör: {cpuSensor} = {cpuTemp} °C");
                }

                string tmp = DataPath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(new SensorData(cpuTemp, gpuTemp, cpuSensor, DateTime.UtcNow)));
                File.Move(tmp, DataPath, overwrite: true);

                for (int i = 0; i < 4 && !(mainSeen && !MainRunning()); i++) Thread.Sleep(500); // 2 sn, ama AsiLiKo kapanırsa hemen fark et
            }
        }
        catch (Exception ex)
        {
            log($"Sensör yardımcısı hatası: {ex.Message}");
        }
        finally
        {
            computer.Close();
            try { File.Delete(DataPath); } catch { }
        }
    }

    private static bool MainRunning()
    {
        if (!Mutex.TryOpenExisting(MainMutexName, out var m)) return false;
        m.Dispose();
        return true;
    }

    /// <summary>
    /// CPU'yu en iyi temsil eden sıcaklık: AMD'de "Core (Tctl/Tdie)", Intel'de "CPU Package";
    /// yoksa çekirdeklerin en yükseği, en son herhangi bir geçerli sıcaklık.
    /// </summary>
    public static (int? Value, string? Sensor) PickCpuTemperature(IHardware cpu)
    {
        var temps = cpu.Sensors
            .Where(s => s.SensorType == SensorType.Temperature && s.Value is > 5 and < 125
                        && !s.Name.Contains("Distance", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (temps.Count == 0) return (null, null);

        string[] preferred = ["Tctl/Tdie", "Tdie", "Tctl", "Package", "Core Max", "Core Average"];
        foreach (string name in preferred)
        {
            var s = temps.FirstOrDefault(t => t.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
            if (s is not null) return ((int)Math.Round(s.Value!.Value), s.Name);
        }

        var cores = temps.Where(t => t.Name.StartsWith("CPU Core", StringComparison.OrdinalIgnoreCase)).ToList();
        var pick = (cores.Count > 0 ? cores : temps).MaxBy(t => t.Value!.Value)!;
        return ((int)Math.Round(pick.Value!.Value), pick.Name);
    }
}
