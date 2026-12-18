using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AsiLiKo.Core;

public sealed class GlobalSettings
{
    public List<string> EnabledModuleIds { get; set; } = ["battery-monitor", "system-monitor", "window-manager", "screen-capture", "ring", "color-picker"];
    public string Theme { get; set; } = "Dark";
    public string Language { get; set; } = "tr-TR";
    public bool StartWithWindows { get; set; } = false;
    /// <summary>Açılışta ana paneli göstermeden yalnızca sistem tepsisinde başlat.</summary>
    public bool StartMinimized { get; set; } = false;
    public bool AlwaysOnTop { get; set; } = false;
    public bool NotificationSoundEnabled { get; set; } = true;
    public bool ExcludeInRemoteDesktop { get; set; } = true;
    public bool FirstRun { get; set; } = true;

    /// <summary>Masaüstü/Başlat menüsü kısayolu bir kez sunuldu mu (eski kurulumlara bir kez eklenir).</summary>
    public bool ShortcutsOffered { get; set; } = false;
    public int UpdateCheckIntervalHours { get; set; } = 24;
    public DateTimeOffset LastUpdateCheck { get; set; } = DateTimeOffset.MinValue;
    public string LastSeenVersion { get; set; } = string.Empty;
}

/// <summary>
/// Global ve per-modül JSON ayarlarını AppData altında saklar.
/// </summary>
public sealed class SettingsManager
{
    private static readonly string AppDataDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AsiLiKo");

    /// <summary>Ayar ve günlük dosyalarının bulunduğu klasör (%APPDATA%\AsiLiKo).</summary>
    public static string DataDirectory => AppDataDir;

    private static readonly string GlobalPath = Path.Combine(AppDataDir, "settings.json");

    private static readonly JsonSerializerOptions JsOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public GlobalSettings Global { get; private set; } = new();

    public SettingsManager()
    {
        Directory.CreateDirectory(AppDataDir);
        Load();
    }

    /// <summary>
    /// Ana süreç ve Ring yardımcı süreci aynı dosyalara yazabildiği için
    /// tüm okuma/yazmalar süreçler arası bu kilitle sıralanır.
    /// </summary>
    private static readonly Mutex FileLock = new(false, "Local\\AsiLiKo_SettingsFileLock");

    private void Load()
    {
        var json = ReadFileLocked(GlobalPath);
        if (json is null) return;
        try
        {
            Global = JsonSerializer.Deserialize<GlobalSettings>(json, JsOptions) ?? new();

            // Eski "filee" id'sini "ring" olarak otomatik migrate et
            if (Global.EnabledModuleIds.Remove("filee"))
            {
                if (!Global.EnabledModuleIds.Contains("ring"))
                    Global.EnabledModuleIds.Add("ring");
                Save();
            }
        }
        catch { Global = new(); }
    }

    public void Save()
    {
        var json = JsonSerializer.Serialize(Global, JsOptions);
        WriteFileLocked(GlobalPath, json);
    }

    public T LoadModuleSettings<T>(string moduleId) where T : new()
    {
        var path = Path.Combine(AppDataDir, $"{moduleId}.json");
        var json = ReadFileLocked(path);
        if (json is null) return new T();
        try
        {
            return JsonSerializer.Deserialize<T>(json, JsOptions) ?? new T();
        }
        catch { return new T(); }
    }

    public void SaveModuleSettings<T>(string moduleId, T settings)
    {
        var path = Path.Combine(AppDataDir, $"{moduleId}.json");
        var json = JsonSerializer.Serialize(settings, JsOptions);
        WriteFileLocked(path, json);
    }

    private static string? ReadFileLocked(string path)
    {
        bool locked = AcquireLock();
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (IOException)
        {
            return null;
        }
        finally
        {
            if (locked) FileLock.ReleaseMutex();
        }
    }

    /// <summary>
    /// Önce geçici dosyaya yazar, sonra tek adımda asıl dosyanın yerine koyar.
    /// Böylece yazma yarıda kesilse bile ayar dosyası bozulmaz.
    /// </summary>
    private static void WriteFileLocked(string path, string content)
    {
        bool locked = AcquireLock();
        try
        {
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, content);
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            if (locked) FileLock.ReleaseMutex();
        }
    }

    private static bool AcquireLock()
    {
        try
        {
            return FileLock.WaitOne(TimeSpan.FromSeconds(3));
        }
        catch (AbandonedMutexException)
        {
            // Kilidi tutan süreç kapanmış; kilit artık bizde
            return true;
        }
    }

    /// <summary>
    /// "Windows ile başlat" açıksa ve kayıtlı exe yolu artık yoksa (uygulama taşınmış),
    /// kaydı bu exe'ye yönlendirir. Geçerli bir kayıt varsa dokunmaz; böylece
    /// geliştirme sırasında çalıştırılan Debug derlemesi asıl kaydı ezmez.
    /// </summary>
    public void RepairStartupPathIfMissing()
    {
        if (!Global.StartWithWindows) return;

        const string regKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(regKey, writable: false);
        var registered = (key?.GetValue("AsiLiKo") as string)?.Trim().Trim('"');
        var current = Environment.ProcessPath ?? string.Empty;
        bool registeredIsDevBuild = registered?.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase) == true;
        bool currentIsDevBuild = current.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase);

        // Kayıt geçerliyse dokunma; yalnızca kayıt bir geliştirme derlemesini gösteriyor
        // ve biz asıl (taşınabilir) exe'den çalışıyorsak düzelt.
        if (!string.IsNullOrEmpty(registered) && File.Exists(registered) &&
            !(registeredIsDevBuild && !currentIsDevBuild))
            return;

        SetStartupEnabled(true);
    }

    public void SetStartupEnabled(bool enabled)
    {
        const string regKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        const string valueName = "AsiLiKo";
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(regKey, writable: true)!;
        if (enabled)
        {
            var exePath = Environment.ProcessPath ?? string.Empty;
            if (!string.IsNullOrEmpty(exePath))
                key.SetValue(valueName, $"\"{exePath}\"");
        }
        else
        {
            key.DeleteValue(valueName, throwOnMissingValue: false);
        }
        Global.StartWithWindows = enabled;
        Save();
    }
}
