namespace AsiLiKo.Contracts;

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
    X = 88, Y = 89, Z = 90
}
