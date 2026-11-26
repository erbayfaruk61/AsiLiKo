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
    private WinForms.NotifyIcon? _notifyIcon;
    private WinForms.ContextMenuStrip? _menu;

    public event Action? OpenRequested;
    public event Action? SettingsRequested;
    public event Action? ExitRequested;

    public void Initialize()
    {
        _menu = new WinForms.ContextMenuStrip();
        _menu.BackColor = Color.FromArgb(17, 17, 24);
        _menu.ForeColor = Color.FromArgb(238, 238, 245);
        _menu.Renderer = new DarkMenuRenderer();

        _menu.Items.Add("AsiLiKo'yu Aç", null, (_, _) => OpenRequested?.Invoke());
        _menu.Items.Add(new WinForms.ToolStripSeparator());
        _menu.Items.Add("Ayarlar", null, (_, _) => SettingsRequested?.Invoke());
        _menu.Items.Add(new WinForms.ToolStripSeparator());
        _menu.Items.Add("Çıkış", null, (_, _) => ExitRequested?.Invoke());

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = CreateIcon(),
            Text = "AsiLiKo",
            Visible = true,
            ContextMenuStrip = _menu
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left) OpenRequested?.Invoke();
        };
    }

    public void ShowNotification(string title, string message, WinForms.ToolTipIcon icon = WinForms.ToolTipIcon.Info, int durationMs = 4000)
    {
        _notifyIcon?.ShowBalloonTip(durationMs, title, message, icon);
    }

    private static System.Drawing.Icon CreateIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new SolidBrush(Color.FromArgb(94, 106, 210));
        g.FillEllipse(bgBrush, 2, 2, 28, 28);

        using var pen = new System.Drawing.Pen(Color.White, 2.5f);
        pen.StartCap = LineCap.Round;
        pen.EndCap = LineCap.Round;
        pen.LineJoin = LineJoin.Round;
        var points = new System.Drawing.PointF[] { new(18, 5), new(13, 16), new(17, 16), new(12, 27) };
        g.DrawLines(pen, points);

        return System.Drawing.Icon.FromHandle(bmp.GetHicon());
    }

    public void Dispose()
    {
        _notifyIcon?.Dispose();
        _menu?.Dispose();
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
