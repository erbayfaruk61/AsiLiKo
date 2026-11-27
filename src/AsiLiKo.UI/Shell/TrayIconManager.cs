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
        if (_pauseItem is not null)
        {
            _pauseItem.Text = isPaused ? "Programı Sürdür" : "Programı Duraklat";
        }
        if (_notifyIcon is not null)
        {
            _notifyIcon.Text = isPaused ? "AsiLiKo (Duraklatıldı)" : "AsiLiKo";
            _notifyIcon.Icon = isPaused ? (_pausedIcon ?? _activeIcon) : _activeIcon;
        }
    }

    public void ShowNotification(string title, string message, WinForms.ToolTipIcon icon = WinForms.ToolTipIcon.None, int durationMs = 4000)
    {
        _notifyIcon?.ShowBalloonTip(durationMs, title, message, icon);
    }

    private static System.Drawing.Icon LoadIcon(string fileName)
    {
        try
        {
            var uri = new Uri($"pack://application:,,,/AsiLiKo;component/Assets/{fileName}");
            var streamInfo = System.Windows.Application.GetResourceStream(uri);
            if (streamInfo?.Stream is not null)
            {
                return new System.Drawing.Icon(streamInfo.Stream, 32, 32);
            }
        }
        catch { }

        try
        {
            string localIco = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", fileName);
            if (System.IO.File.Exists(localIco))
            {
                return new System.Drawing.Icon(localIco, 32, 32);
            }
        }
        catch { }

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
