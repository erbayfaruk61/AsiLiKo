using System.Security.Cryptography;
using System.Text;
using AsiLiKo.Core;

namespace AsiLiKo.Module.Ring.Services;

/// <summary>
/// Kayıtlı arşiv şifreleri. Diskte yalnızca Windows kullanıcısına bağlı şifrelenmiş (DPAPI) hâlde durur.
/// Ana süreç ile Ring yardımcı süreci aynı listeyi gördüğü için her işlemde dosyadan okunur.
/// </summary>
public static class ArchivePasswords
{
    private const string FileId = "ring-passwords";

    private sealed class Data { public List<string> Items { get; set; } = []; }

    public static IReadOnlyList<string> Load() =>
        Read().Items.Select(Unprotect).OfType<string>().ToList();

    public static void Add(string password)
    {
        if (password.Length == 0 || Load().Contains(password)) return;
        var data = Read();
        data.Items.Add(Convert.ToBase64String(
            ProtectedData.Protect(Encoding.UTF8.GetBytes(password), null, DataProtectionScope.CurrentUser)));
        new SettingsManager().SaveModuleSettings(FileId, data);
    }

    public static void Remove(string password)
    {
        var data = Read();
        data.Items.RemoveAll(item => Unprotect(item) == password);
        new SettingsManager().SaveModuleSettings(FileId, data);
    }

    private static Data Read() => new SettingsManager().LoadModuleSettings<Data>(FileId);

    private static string? Unprotect(string item)
    {
        try
        {
            return Encoding.UTF8.GetString(
                ProtectedData.Unprotect(Convert.FromBase64String(item), null, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null; // başka kullanıcının ya da bozuk kayıt: kullanılmaz, silinmez
        }
    }
}
