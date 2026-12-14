namespace AsiLiKo.Module.ScreenCapture.Constants;

public static class ScreenCaptureConstants
{
    public const string ModuleId = "screen-capture";
    public const string SettingsFileName = "screen-capture.json";

    // Kısayol Tanımlayıcıları
    public const string HotkeyRegion = "screencapture.region";
    public const string HotkeyFullScreen = "screencapture.fullscreen";
    public const string HotkeyActiveWindow = "screencapture.activewindow";
    public const string HotkeyOcr = "screencapture.ocr";

    // Varsayılan Tuş Kombinasyonları (Görsel referansına birebir)
    public const string DefaultRegionHotkey = "Ctrl + Print Screen";
    public const string DefaultFullScreenHotkey = "Print Screen";
    public const string DefaultActiveWindowHotkey = "Alt + Print Screen";
    public const string DefaultOcrHotkey = "Shift + Print Screen";

    // Bildirim ve Ses
    public const string NotificationTitle = "Ekran Görüntüsü";
    public const string CopiedToClipboardMsg = "Ekran görüntüsü panoya kopyalandı.";
}
