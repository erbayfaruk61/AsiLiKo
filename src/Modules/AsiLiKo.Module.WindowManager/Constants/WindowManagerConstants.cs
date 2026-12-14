namespace AsiLiKo.Module.WindowManager.Constants;

/// <summary>
/// WindowManager modülü kimlikleri, varsayılan değerleri ve Win32 API sabitleri.
/// </summary>
public static class WindowManagerConstants
{
    public const string ModuleId = "window-manager";
    public const string SettingsFileName = "window-manager.json";

    // Win32 Hook Tipleri
    public const int WhMouseLl = 14;
    public const int WhKeyboardLl = 13;

    // Fare Mesajları
    public const int WmLButtonDown = 0x0201;
    public const int WmLButtonUp   = 0x0202;
    public const int WmMouseMove   = 0x0200;
    public const int WmRButtonDown = 0x0204;
    public const int WmRButtonUp   = 0x0205;
    public const int WmMButtonDown = 0x0207;
    public const int WmMouseWheel  = 0x020A;

    // Klavye Mesajları
    public const int WmKeyDown    = 0x0100;
    public const int WmKeyUp      = 0x0101;
    public const int WmSysKeyDown = 0x0104;
    public const int WmSysKeyUp   = 0x0105;

    // Sanal Tuş Kodları (Virtual Keys)
    public const int VkMenu    = 0x12; // Alt
    public const int VkLMenu   = 0xA4;
    public const int VkRMenu   = 0xA5;
    public const int VkLWin    = 0x5B; // Win
    public const int VkRWin    = 0x5C;
    public const int VkControl = 0x11; // Ctrl
    public const int VkShift   = 0x10; // Shift

    // Pencere Stilleri (Extended Styles)
    public const int GwlStyle       = -16;
    public const int GwlExStyle     = -20;
    public const int WsExLayered    = 0x00080000;
    public const int WsExTopmost    = 0x00000008;
    public const int WsMaximize     = 0x01000000;
    public const int LwaAlpha       = 0x00000002;

    // Win32 Standart Sistem ve NC Mesajları
    public const int WmSysCommand     = 0x0112;
    public const int WmNcLButtonDown  = 0x00A1;
    public const int HtCaption        = 2;

    // Sistem Taşıma ve Boyutlandırma Komutları (SC_MOVE / SC_SIZE)
    public const int ScMove           = 0xF010;
    public const int ScMoveDrag       = 0xF012; // SC_MOVE | 2
    public const int ScSize           = 0xF000;
    public const int ScSizeLeft       = 0xF001;
    public const int ScSizeRight      = 0xF002;
    public const int ScSizeTop        = 0xF003;
    public const int ScSizeTopLeft    = 0xF004;
    public const int ScSizeTopRight   = 0xF005;
    public const int ScSizeBottom     = 0xF006;
    public const int ScSizeBottomLeft = 0xF007;
    public const int ScSizeBottomRight= 0xF008;

    // ShowWindow Commands
    public const int SwRestore        = 9;

    // SetWindowPos Bayrakları
    public const uint SwpNoSize     = 0x0001;
    public const uint SwpNoMove     = 0x0002;
    public const uint SwpNoZOrder   = 0x0004;
    public const uint SwpNoActivate = 0x0010;
    public const uint SwpShowWindow = 0x0040;
    public const uint SwpAsyncWindowPos = 0x4000;

    // Özel Pencere Handle Değerleri
    public static readonly nint HwndTopmost   = -1;
    public static readonly nint HwndNotTopmost = -2;

    // Şeffaflık Adımları (0-255)
    public const byte MinOpacity = 30;
    public const byte MaxOpacity = 255;
    public const byte OpacityStep = 15;
}

public enum ModifierKeyChoice
{
    Alt,
    Win,
    Ctrl
}

public enum MiddleClickAction
{
    ToggleAlwaysOnTop,
    ToggleMinimize,
    CloseWindow,
    None
}
