using System.IO;

namespace AsiLiKo.UI.Services;

/// <summary>Masaüstü ve Başlat menüsü kısayollarını oluşturur.</summary>
public static class ShortcutHelper
{
    private const string ShortcutName = "AsiLiKo.lnk";

    public static string DesktopShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName);

    public static string StartMenuShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ShortcutName);

    public static bool DesktopShortcutExists => File.Exists(DesktopShortcutPath);

    public static void CreateDesktopShortcut() => Create(DesktopShortcutPath);
    public static void CreateStartMenuShortcut() => Create(StartMenuShortcutPath);

    /// <summary>Kısayolu çalışan exe'ye yönlendirerek oluşturur (varsa günceller).</summary>
    private static void Create(string shortcutPath)
    {
        string exe = Environment.ProcessPath
                     ?? throw new InvalidOperationException("Uygulamanın yolu bulunamadı.");

        Directory.CreateDirectory(Path.GetDirectoryName(shortcutPath)!);

        var shellType = Type.GetTypeFromProgID("WScript.Shell")
                        ?? throw new InvalidOperationException("Windows kısayol servisi bulunamadı.");
        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            dynamic link = shell.CreateShortcut(shortcutPath);
            try
            {
                link.TargetPath = exe;
                link.WorkingDirectory = Path.GetDirectoryName(exe);
                link.IconLocation = exe + ",0";
                link.Description = "AsiLiKo — Modüler masaüstü araçları";
                link.Save();
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link);
            }
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }

    /// <summary>
    /// Var olan kısayollar eski bir exe yolunu gösteriyorsa (uygulama taşındıysa) günceller.
    /// </summary>
    public static void RepairExistingShortcuts()
    {
        foreach (var path in new[] { DesktopShortcutPath, StartMenuShortcutPath })
        {
            if (!File.Exists(path)) continue;
            try { Create(path); } catch { /* yok say */ }
        }
    }
}
