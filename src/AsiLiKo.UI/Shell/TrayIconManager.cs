using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using WinForms = System.Windows.Forms;

namespace AsiLiKo.UI.Shell;

/// <summary>
/// Sistem tepsisi ikonunu ve sağ tık menüsünü WinForms NotifyIcon üzerinden yönetir.
/// Namespace çakışmalarını önlemek için tam nitelendirme kullanılır.
/// </summary>
public sealed class TrayIconManager : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(nint hIcon);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hWnd);

    private void SetForegroundWindow()
    {
        if (_menu != null && _menu.Handle != nint.Zero)
        {
            SetForegroundWindow(_menu.Handle);
        }
    }

    private WinForms.NotifyIcon? _notifyIcon;
    private WinForms.ContextMenuStrip? _menu;
    private WinForms.ToolStripMenuItem? _openOrHideItem;
    private WinForms.ToolStripMenuItem? _alwaysOnTopItem;
    private WinForms.ToolStripMenuItem? _pauseItem;
    private System.Drawing.Icon? _activeIcon;
    private System.Drawing.Icon? _pausedIcon;
    private System.Drawing.Icon? _updateIcon;
    private bool _isPaused;
    private string? _updateVersion;

    public event Action? OpenRequested;
    public event Action? OpenScreenshotsFolderRequested;
    public event Action? SettingsRequested;
    public event Action? ExitRequested;
    public event Action<bool>? AlwaysOnTopToggled;
    public event Action? PauseToggled;
    public event Action? TopmostRefreshRequested;

    public void Initialize()
    {
        _menu = new WinForms.ContextMenuStrip();
        _menu.ShowImageMargin = false;
        _menu.BackColor = Color.FromArgb(17, 17, 24);
        _menu.ForeColor = Color.FromArgb(238, 238, 245);
        _menu.Renderer = new DarkMenuRenderer();

        _openOrHideItem = new WinForms.ToolStripMenuItem("AsiLiKo'yu Aç", null, (_, _) => OpenRequested?.Invoke());
        _menu.Items.Add(_openOrHideItem);
        _menu.Items.Add(new WinForms.ToolStripSeparator());
        _menu.Items.Add("Ekran Görüntüleri Klasörü", null, (_, _) => OpenScreenshotsFolderRequested?.Invoke());
        _menu.Items.Add(new WinForms.ToolStripSeparator());

        _alwaysOnTopItem = new WinForms.ToolStripMenuItem("Her Zaman Üstte")
        {
            CheckOnClick = true
        };
        _alwaysOnTopItem.Click += (_, _) =>
        {
            if (_alwaysOnTopItem is not null)
                AlwaysOnTopToggled?.Invoke(_alwaysOnTopItem.Checked);
        };
        _menu.Items.Add(_alwaysOnTopItem);

        _pauseItem = new WinForms.ToolStripMenuItem("Programı Duraklat");
        _pauseItem.Click += (_, _) => PauseToggled?.Invoke();
        _menu.Items.Add(_pauseItem);

        _menu.Items.Add(new WinForms.ToolStripSeparator());
        _menu.Items.Add("Ayarlar", null, (_, _) => SettingsRequested?.Invoke());
        _menu.Items.Add(new WinForms.ToolStripSeparator());
        _menu.Items.Add("Çıkış", null, (_, _) => ExitRequested?.Invoke());

        _activeIcon = LoadIcon("app.ico");
        _pausedIcon = LoadIcon("app_paused.ico");

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _activeIcon,
            Text = "AsiLiKo",
            Visible = true,
            ContextMenuStrip = _menu
        };

        _menu.Opened += (_, _) => TopmostRefreshRequested?.Invoke();
        _menu.Closed += (_, _) => TopmostRefreshRequested?.Invoke();

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left)
            {
                OpenRequested?.Invoke();
            }
            else if (e.Button == WinForms.MouseButtons.Right)
            {
                // Sağ tık menüsünün diğer pencerelerin arkasında kalmasını önlemek için foreground pencere yap
                SetForegroundWindow();
            }
        };

        Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    private static void OnSessionSwitch(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        if (e.Reason is Microsoft.Win32.SessionSwitchReason.SessionLock)
            AsiLiKo.Contracts.FullscreenGuard.IsSessionLocked = true;
        else if (e.Reason is Microsoft.Win32.SessionSwitchReason.SessionUnlock)
            AsiLiKo.Contracts.FullscreenGuard.IsSessionLocked = false;
    }

    public void SetAlwaysOnTopState(bool isAlwaysOnTop)
    {
        if (_alwaysOnTopItem is not null)
        {
            _alwaysOnTopItem.Checked = isAlwaysOnTop;
        }
    }

    public void SetWindowVisibleState(bool isVisible)
    {
        if (_openOrHideItem is not null)
        {
            _openOrHideItem.Text = isVisible ? "AsiLiKo'yu Gizle" : "AsiLiKo'yu Aç";
        }
    }

    public void SetPauseState(bool isPaused)
    {
        _isPaused = isPaused;
        if (_pauseItem is not null)
        {
            _pauseItem.Text = isPaused ? "Programı Sürdür" : "Programı Duraklat";
        }
        RefreshIconState();
    }

    /// <summary>Yeni sürüm varken tepsi simgesine küçük bir nokta ve açıklama ekler.</summary>
    public void SetUpdateAvailable(string? version)
    {
        _updateVersion = version;
        if (version is not null && _updateIcon is null && _activeIcon is not null)
            _updateIcon = CreateBadgedIcon(_activeIcon);
        RefreshIconState();
    }

    private void RefreshIconState()
    {
        if (_notifyIcon is null) return;

        if (_isPaused)
        {
            _notifyIcon.Text = "AsiLiKo (Duraklatıldı)";
            _notifyIcon.Icon = _pausedIcon ?? _activeIcon;
        }
        else if (_updateVersion is not null)
        {
            // NotifyIcon metni en fazla 63 karakter olabilir
            string text = $"AsiLiKo — Yeni sürüm: {_updateVersion}";
            _notifyIcon.Text = text.Length > 63 ? text[..63] : text;
            _notifyIcon.Icon = _updateIcon ?? _activeIcon;
        }
        else
        {
            _notifyIcon.Text = "AsiLiKo";
            _notifyIcon.Icon = _activeIcon;
        }
    }

    /// <summary>Simgenin sağ alt köşesine güncelleme noktası çizer.</summary>
    private static System.Drawing.Icon CreateBadgedIcon(System.Drawing.Icon baseIcon)
    {
        int size = Math.Max(16, baseIcon.Width);
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            g.DrawIcon(baseIcon, new Rectangle(0, 0, size, size));

            float d = size * 0.42f;
            float x = size - d - 0.5f, y = size - d - 0.5f;
            using var ring = new SolidBrush(Color.FromArgb(17, 17, 24));
            g.FillEllipse(ring, x - size * 0.06f, y - size * 0.06f, d + size * 0.12f, d + size * 0.12f);
            using var dot = new SolidBrush(Color.FromArgb(52, 211, 153));
            g.FillEllipse(dot, x, y, d, d);
        }

        nint hIcon = bmp.GetHicon();
        try
        {
            using var tempIcon = System.Drawing.Icon.FromHandle(hIcon);
            return (System.Drawing.Icon)tempIcon.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    public void ShowNotification(string title, string message, WinForms.ToolTipIcon icon = WinForms.ToolTipIcon.None, int durationMs = 4000)
    {
        _notifyIcon?.ShowBalloonTip(durationMs, title, message, icon);
    }

    private static System.Drawing.Icon LoadIcon(string fileName)
    {
        var loaded = AppIconHelper.TryLoadDrawingIcon(fileName);
        if (loaded is not null)
            return loaded;

        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new SolidBrush(fileName.Contains("pause") ? Color.FromArgb(120, 120, 130) : Color.FromArgb(94, 106, 210));
        g.FillEllipse(bgBrush, 2, 2, 28, 28);

        nint hIcon = bmp.GetHicon();
        try
        {
            using var tempIcon = System.Drawing.Icon.FromHandle(hIcon);
            return (System.Drawing.Icon)tempIcon.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    public void Dispose()
    {
        Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
        }
        _menu?.Dispose();
        _activeIcon?.Dispose();
        _pausedIcon?.Dispose();
    }

    private sealed class DarkMenuRenderer : WinForms.ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderMenuItemBackground(WinForms.ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected)
            {
                using var br = new SolidBrush(Color.FromArgb(31, 31, 40));
                e.Graphics.FillRectangle(br, e.Item.ContentRectangle);
            }
        }
    }

    private sealed class DarkColorTable : WinForms.ProfessionalColorTable
    {
        public override Color MenuBorder => Color.FromArgb(37, 37, 48);
        public override Color ToolStripDropDownBackground => Color.FromArgb(17, 17, 24);
        public override Color SeparatorDark => Color.FromArgb(37, 37, 48);
        public override Color SeparatorLight => Color.FromArgb(37, 37, 48);
    }
}
