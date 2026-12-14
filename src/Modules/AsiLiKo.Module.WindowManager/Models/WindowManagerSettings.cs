using AsiLiKo.Module.WindowManager.Constants;

namespace AsiLiKo.Module.WindowManager.Models;

/// <summary>
/// WindowManager modülünün ayarlarını temsil eder.
/// </summary>
public sealed class WindowManagerSettings
{
    public bool IsEnabled { get; set; } = true;

    /// <summary>Pencere manipülasyonu için tetikleyici tuş (Varsayılan Alt)</summary>
    public ModifierKeyChoice ModifierKey { get; set; } = ModifierKeyChoice.Alt;

    /// <summary>Alt + Sol Tık ile pencere boyutlandırma aktif mi?</summary>
    public bool EnableResize { get; set; } = true;

    /// <summary>Alt + Fare Tekerleği ile şeffaflık ayarı aktif mi?</summary>
    public bool EnableOpacityScroll { get; set; } = false;

    /// <summary>Alt + Orta Tık aksiyonu</summary>
    public MiddleClickAction MiddleClickAction { get; set; } = MiddleClickAction.None;

    /// <summary>Always on Top kısayolu aktif mi?</summary>
    public bool EnableAlwaysOnTopHotkey { get; set; } = true;

    /// <summary>Şeffaflık değişim adımı (Varsayılan 15 / 255)</summary>
    public byte OpacityStep { get; set; } = WindowManagerConstants.OpacityStep;

    /// <summary>En düşük izin verilen opaklık değeri (Varsayılan 30)</summary>
    public byte MinOpacity { get; set; } = WindowManagerConstants.MinOpacity;

    /// <summary>Pencere yöneticisinin çalışmayacağı process adları (virgülle ayrılmış .exe listesi)</summary>
    public string ExcludedProcesses { get; set; } = string.Empty;

    /// <summary>Pencere yöneticisinin çalışmayacağı pencere kalıpları (virgülle ayrılmış Başlık|Sınıf listesi)</summary>
    public string ExcludedWindows { get; set; } = "Program Manager|Progman,*|MultitaskingViewFrame,*|Shell_TrayWnd,*|Shell_SecondaryTrayWnd";
}
