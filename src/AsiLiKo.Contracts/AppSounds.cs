using System.Media;

namespace AsiLiKo.Contracts;

/// <summary>Sesler klasöründeki dosya adlarıyla aynı.</summary>
public enum AppSound { Bilgi, Bitti, Uyari, Hata, Guncelleme, Ekran }

/// <summary>Uygulamanın kendi bildirim sesleri. Açık/kapalı kararı çağırana aittir.</summary>
public static class AppSounds
{
    private static readonly Dictionary<AppSound, SoundPlayer> Players = [];

    public static void Play(AppSound sound)
    {
        try
        {
            lock (Players)
            {
                if (!Players.TryGetValue(sound, out var player))
                {
                    var name = $"AsiLiKo.Contracts.Sesler.{sound.ToString().ToLowerInvariant()}.wav";
                    player = new SoundPlayer(typeof(AppSounds).Assembly.GetManifestResourceStream(name));
                    player.Load();
                    Players[sound] = player;
                }
                player.Play();
            }
        }
        catch (Exception ex)
        {
            // Ses aygıtı yoksa bildirim yine de gösterilmeli
            System.Diagnostics.Debug.WriteLine($"Ses çalınamadı ({sound}): {ex.Message}");
        }
    }
}
