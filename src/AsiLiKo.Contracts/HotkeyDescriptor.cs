namespace AsiLiKo.Contracts;

/// <summary>Kullanıcıya gösterilen bir kısayol satırı (ör. "Ctrl + PrintScreen" → "Bölge yakala").</summary>
public sealed record ShortcutInfo(string Keys, string Description);

/// <summary>Kısayolları okunabilir metne çevirir.</summary>
public static class HotkeyText
{
    public static string Format(ModifierKeys modifiers, Key key)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Win)) parts.Add("Win");

        string keyName = key switch
        {
            >= Key.D0 and <= Key.D9 => ((int)key - (int)Key.D0).ToString(),
            >= Key.NumPad0 and <= Key.NumPad9 => $"Num {(int)key - (int)Key.NumPad0}",
            Key.Scroll => "Scroll Lock",
            _ => key.ToString()
        };
        parts.Add(keyName);
        return string.Join(" + ", parts);
    }
}

/// <summary>
/// Bir modülün talep ettiği global kısayol tanımı.
/// </summary>
public sealed record HotkeyDescriptor(
    string Id,
    string Description,
    ModifierKeys Modifiers,
    Key Key,
    Action OnPressed);

[Flags]
public enum ModifierKeys
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Win = 8
}

public enum Key
{
    None = 0,
    F1 = 112, F2 = 113, F3 = 114, F4 = 115,
    F5 = 116, F6 = 117, F7 = 118, F8 = 119,
    F9 = 120, F10 = 121, F11 = 122, F12 = 123,
    PrintScreen = 44,
    Space = 32,
    S = 83, C = 67, E = 69, R = 82, T = 84,
    D = 68, F = 70, G = 71, H = 72, J = 74,
    K = 75, L = 76, M = 77, N = 78, O = 79,
    P = 80, Q = 81, U = 85, V = 86, W = 87,
    X = 88, Y = 89, Z = 90,

    // Eksik harfler (ayarlardan seçilen A/B/I kısayolları önceden sessizce varsayılana dönüyordu)
    A = 65, B = 66, I = 73,

    // Rakamlar (WPF adlarıyla: D0..D9) ve sayısal tuş takımı
    D0 = 48, D1 = 49, D2 = 50, D3 = 51, D4 = 52,
    D5 = 53, D6 = 54, D7 = 55, D8 = 56, D9 = 57,
    NumPad0 = 96, NumPad1 = 97, NumPad2 = 98, NumPad3 = 99, NumPad4 = 100,
    NumPad5 = 101, NumPad6 = 102, NumPad7 = 103, NumPad8 = 104, NumPad9 = 105,

    // Diğer yaygın tuşlar
    Pause = 19, Insert = 45, Delete = 46, Home = 36, End = 35,
    Scroll = 145,
    F13 = 124, F14 = 125, F15 = 126, F16 = 127, F17 = 128, F18 = 129,
    F19 = 130, F20 = 131, F21 = 132, F22 = 133, F23 = 134, F24 = 135
}
