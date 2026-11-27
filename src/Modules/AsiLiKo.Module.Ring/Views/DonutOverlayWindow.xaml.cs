using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using AsiLiKo.Contracts;
using AsiLiKo.Module.Ring.Models;
using AsiLiKo.Module.Ring.Services;

namespace AsiLiKo.Module.Ring.Views;

public partial class DonutOverlayWindow : Window
{
    private readonly ImageConvertService _converter = new();
    private readonly RingSettings _settings;
    private readonly INotificationService? _notifier;
    private Border? _highlightedSlot;

    // Win32 Sabitleri
    private const int GWL_EXSTYLE       = -20;
    private const int WS_EX_NOACTIVATE  = 0x08000000;
    private const int SW_SHOWNOACTIVATE = 4;

    private const int WM_DROPFILES      = 0x0233;
    private const int WM_COPYDATA       = 0x004A;
    private const int WM_COPYGLOBALDATA = 0x0049;
    private const uint MSGFLT_ALLOW     = 1;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(nint hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(nint hwnd, int index, int newStyle);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("shell32.dll", CharSet = CharSet.Auto)]
    private static extern void DragAcceptFiles(nint hwnd, bool fAccept);

    [DllImport("shell32.dll", CharSet = CharSet.Auto)]
    private static extern uint DragQueryFile(nint hDrop, uint iFile, [Out] StringBuilder? lpszFile, uint cch);

    [DllImport("shell32.dll")]
    private static extern bool DragQueryPoint(nint hDrop, out POINT lppt);

    [DllImport("shell32.dll")]
    private static extern void DragFinish(nint hDrop);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ChangeWindowMessageFilterEx(
        nint hWnd,
        uint message,
        uint action,
        nint pChangeFilterStruct);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    public DonutOverlayWindow(RingSettings settings, INotificationService? notifier = null)
    {
        _settings = settings;
        _notifier = notifier;
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        nint hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == nint.Zero) return;

        // 1. WS_EX_NOACTIVATE ekle: Asla odağı çalmasın, Explorer'ın sürükleme oturumunu bozmasın!
        int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_NOACTIVATE);

        // 2. UIPI Güvenlik filtresini del
        ChangeWindowMessageFilterEx(hwnd, (uint)WM_DROPFILES, MSGFLT_ALLOW, nint.Zero);
        ChangeWindowMessageFilterEx(hwnd, (uint)WM_COPYDATA, MSGFLT_ALLOW, nint.Zero);
        ChangeWindowMessageFilterEx(hwnd, (uint)WM_COPYGLOBALDATA, MSGFLT_ALLOW, nint.Zero);

        // 3. Win32 seviyesinde dosya sürükle-bırak kabul et
        DragAcceptFiles(hwnd, true);

        // 4. Pencere mesaj döngüsüne kanca tak
        var source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(WndProc);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WM_DROPFILES)
        {
            handled = true;
            HandleWin32DropFiles(wParam);
        }
        return nint.Zero;
    }

    private void HandleWin32DropFiles(nint hDrop)
    {
        try
        {
            uint fileCount = DragQueryFile(hDrop, 0xFFFFFFFF, null, 0);
            if (fileCount == 0) return;

            var files = new List<string>((int)fileCount);
            var sb = new StringBuilder(512);

            for (uint i = 0; i < fileCount; i++)
            {
                sb.Clear();
                DragQueryFile(hDrop, i, sb, (uint)sb.Capacity);
                string path = sb.ToString();
                if (!string.IsNullOrEmpty(path))
                    files.Add(path);
            }

            // Fare bırakma koordinatını tespit et
            DragQueryPoint(hDrop, out POINT pt);

            var source = PresentationSource.FromVisual(this);
            double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

            var clientPos = new Point(pt.X / dpiX, pt.Y / dpiY);
            var targetSlot = FindHoveredSlot(clientPos) ?? _highlightedSlot;
            string targetFormat = targetSlot?.Tag?.ToString() ?? "PNG";

            Hide();
            ResetHighlight();

            ProcessDroppedFiles(files.ToArray(), targetFormat);
        }
        finally
        {
            DragFinish(hDrop);
        }
    }

    public void ShowAtCursor(Point? passedPoint = null)
    {
        // Anlık gerçek imleç pozisyonunu al
        GetCursorPos(out POINT cur);
        double screenX = passedPoint?.X ?? cur.X;
        double screenY = passedPoint?.Y ?? cur.Y;

        nint hwnd = new WindowInteropHelper(this).EnsureHandle();
        double dpiScale = 1.0;

        if (hwnd != nint.Zero)
        {
            uint dpi = GetDpiForWindow(hwnd);
            if (dpi > 0) dpiScale = dpi / 96.0;
        }
        else
        {
            var source = PresentationSource.FromVisual(this);
            dpiScale = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        }

        double logicalX = screenX / dpiScale;
        double logicalY = screenY / dpiScale;

        Left = logicalX - (Width / 2);
        Top = logicalY - (Height / 2);

        if (hwnd != nint.Zero)
        {
            // Odağı çalmadan göster (Explorer drag oturumunu kesmez)
            ShowWindow(hwnd, SW_SHOWNOACTIVATE);
        }
        else
        {
            Show();
        }
    }

    private void Window_DragEnter(object sender, DragEventArgs e) => HandleDrag(e);
    private void Window_DragOver(object sender, DragEventArgs e) => HandleDrag(e);

    private void HandleDrag(DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;

            var pos = e.GetPosition(this);
            UpdateHighlight(pos);
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
    }

    private void Window_DragLeave(object sender, DragEventArgs e) => ResetHighlight();

    private void UpdateHighlight(Point pos)
    {
        Border? hovered = FindHoveredSlot(pos);
        if (_highlightedSlot != hovered)
        {
            ResetHighlight();
            _highlightedSlot = hovered;
            if (_highlightedSlot is not null)
            {
                _highlightedSlot.Opacity = 1.0;
                _highlightedSlot.BorderThickness = new Thickness(2.5);
                string fmt = _highlightedSlot.Tag?.ToString() ?? "";
                CenterTitleText.Text = fmt;
                CenterSubtitleText.Text = "Formatına Dönüştür";
            }
            else
            {
                CenterTitleText.Text = "BURAYA BIRAK";
                CenterSubtitleText.Text = "Dönüştür";
            }
        }
    }

    private void ResetHighlight()
    {
        if (_highlightedSlot is not null)
        {
            _highlightedSlot.Opacity = 0.85;
            _highlightedSlot.BorderThickness = new Thickness(1.5);
            _highlightedSlot = null;
        }
    }

    private Border? FindHoveredSlot(Point pos)
    {
        Border[] slots = [SlotPng, SlotJpg, SlotWebp, SlotPdf, SlotIco, SlotBmp];
        foreach (var slot in slots)
        {
            var bounds = slot.TransformToAncestor(this).TransformBounds(new Rect(0, 0, slot.ActualWidth, slot.ActualHeight));
            if (bounds.Contains(pos))
                return slot;
        }
        return null;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            Hide();
            return;
        }

        string[]? files = e.Data.GetData(DataFormats.FileDrop) as string[];
        var targetSlot = _highlightedSlot ?? FindHoveredSlot(e.GetPosition(this));
        string targetFormat = targetSlot?.Tag?.ToString() ?? "PNG";

        Hide();
        ResetHighlight();

        if (files is null || files.Length == 0) return;
        ProcessDroppedFiles(files, targetFormat);
    }

    private async void ProcessDroppedFiles(string[] files, string targetFormat)
    {
        await Task.Run(() =>
        {
            try
            {
                string? targetDir = !_settings.SaveNextToOriginal && Directory.Exists(_settings.CustomSaveDirectory)
                    ? _settings.CustomSaveDirectory
                    : null;

                if (targetFormat == "PDF" && files.Length > 1)
                {
                    string pdf = _converter.ConvertImagesToSinglePdf(files, targetDir);
                    _notifier?.ShowInfo("AsiLiKo Ring", $"{files.Length} görsel tek bir PDF olarak kaydedildi:\n{Path.GetFileName(pdf)}");
                    return;
                }

                int convertedCount = 0;
                string lastFile = string.Empty;

                foreach (var file in files)
                {
                    if (_converter.IsSupported(file))
                    {
                        lastFile = _converter.ConvertSingle(file, targetFormat, _settings.Quality, targetDir);
                        convertedCount++;
                    }
                }

                if (convertedCount == 1)
                {
                    _notifier?.ShowInfo("AsiLiKo Ring", $"Dönüştürme tamamlandı ({targetFormat}):\n{Path.GetFileName(lastFile)}");
                }
                else if (convertedCount > 1)
                {
                    _notifier?.ShowInfo("AsiLiKo Ring", $"{convertedCount} dosya başarıyla {targetFormat} formatına dönüştürüldü.");
                }
            }
            catch (Exception ex)
            {
                _notifier?.ShowError("AsiLiKo Ring Hatası", $"Dönüştürme sırasında sorun oluştu: {ex.Message}");
            }
        });
    }
}
