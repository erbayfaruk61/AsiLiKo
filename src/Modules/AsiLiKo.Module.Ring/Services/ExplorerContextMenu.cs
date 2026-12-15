using Microsoft.Win32;

namespace AsiLiKo.Module.Ring.Services;

/// <summary>
/// Dosya Gezgini'nde PDF'e sağ tıklayınca "AsiLiKo" alt menüsü (yalnızca bu kullanıcı için, yönetici gerekmez).
/// Windows 11'de "Diğer seçenekleri göster" altında görünür.
/// </summary>
public static class ExplorerContextMenu
{
    private const string RootKey = @"Software\Classes\SystemFileAssociations\.pdf\shell\AsiLiKo";

    private static readonly (string Id, string Text, string Args)[] Commands =
    [
        ("1edit", "Sayfa düzenleyicide aç", "--pdf-editor \"%1\""),
        ("2jpg",  "JPG'ye çevir (her sayfa)", "--convert PDF_JPG \"%1\""),
        ("3split", "Sayfalara ayır", "--convert PDF_SPLIT \"%1\""),
    ];

    /// <summary>Menüyü bu exe yoluyla kaydeder (exe taşındıysa yolu günceller).</summary>
    public static void Register(string exePath)
    {
        try
        {
            using var root = Registry.CurrentUser.CreateSubKey(RootKey);
            root.SetValue("MUIVerb", "AsiLiKo");
            root.SetValue("Icon", $"\"{exePath}\",0");
            root.SetValue("SubCommands", "");
            foreach (var (id, text, args) in Commands)
            {
                using var cmd = root.CreateSubKey($@"shell\{id}");
                cmd.SetValue("MUIVerb", text);
                using var command = cmd.CreateSubKey("command");
                command.SetValue("", $"\"{exePath}\" {args}");
            }
        }
        catch
        {
            // Kayıt defterine yazılamazsa menü yalnızca görünmez
        }
    }

    public static void Unregister()
    {
        try { Registry.CurrentUser.DeleteSubKeyTree(RootKey, throwOnMissingSubKey: false); }
        catch { }
    }
}
