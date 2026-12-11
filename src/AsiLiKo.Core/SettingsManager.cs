using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AsiLiKo.Core;

public sealed class GlobalSettings
{
    public List<string> EnabledModuleIds { get; set; } = ["battery-monitor", "system-monitor", "window-manager", "screen-capture", "ring"];
    public string Theme { get; set; } = "Dark";
    public string Language { get; set; } = "tr-TR";
    public bool StartWithWindows { get; set; } = false;
    public bool AlwaysOnTop { get; set; } = false;
    public bool NotificationSoundEnabled { get; set; } = true;
    public bool ExcludeInRemoteDesktop { get; set; } = true;
    public bool FirstRun { get; set; } = true;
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

    private void Load()
    {
        if (!File.Exists(GlobalPath)) return;
        try
        {
            var json = File.ReadAllText(GlobalPath);
            Global = JsonSerializer.Deserialize<GlobalSettings>(json, JsOptions) ?? new();

            // Eski "filee" id'sini "ring" olarak otomatik migrate et
            if (Global.EnabledModuleIds.Contains("filee"))
            {
                Global.EnabledModuleIds.Remove("filee");
                if (!Global.EnabledModuleIds.Contains("ring"))
                {
                    Global.EnabledModuleIds.Add("ring");
                }
                Save();
            }
            else if (!Global.EnabledModuleIds.Contains("ring"))
            {
                Global.EnabledModuleIds.Add("ring");
                Save();
            }
        }
        catch { Global = new(); }
    }

    public void Save()
    {
        var json = JsonSerializer.Serialize(Global, JsOptions);
        File.WriteAllText(GlobalPath, json);
    }

    public T LoadModuleSettings<T>(string moduleId) where T : new()
    {
        var path = Path.Combine(AppDataDir, $"{moduleId}.json");
        if (!File.Exists(path)) return new T();
        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<T>(json, JsOptions) ?? new T();
        }
        catch { return new T(); }
    }

    public void SaveModuleSettings<T>(string moduleId, T settings)
    {
        var path = Path.Combine(AppDataDir, $"{moduleId}.json");
        var json = JsonSerializer.Serialize(settings, JsOptions);
        File.WriteAllText(path, json);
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
