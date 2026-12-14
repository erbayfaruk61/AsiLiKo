using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using AsiLiKo.Contracts;
using AsiLiKo.Module.Ring.Models;
using AsiLiKo.Module.Ring.Services;
using WpfPath = System.Windows.Shapes.Path;
using WpfColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;
using WpfBrushes = System.Windows.Media.Brushes;

namespace AsiLiKo.Module.Ring.Views;

public partial class DonutOverlayWindow : Window
{
    private readonly FileConvertService _converter = new();
    private readonly RingSettings _settings;
    private readonly INotificationService? _notifier;
    private RingFileCategory _currentCategory = RingFileCategory.Image;

    private sealed record DonutSlice(
        string Format,
        string Subtitle,
        WpfColor AccentColor,
        double StartAngleDeg,
        double EndAngleDeg,
        WpfPath PathVisual,
        StackPanel LabelPanel,
        Canvas Container,
        ScaleTransform Scale);

    private readonly List<DonutSlice> _slices = [];
    private DonutSlice? _highlightedSlice;

    private const double CenterX = 155.0;
    private const double CenterY = 155.0;
    private const double InnerRadius = 54.0;
    private const double OuterRadius = 138.0;
    private const double HoverOuterRadius = 146.0;

    // Win32 UIPI ve DragAcceptFiles
    private const int GWL_EXSTYLE       = -20;
    private const int WS_EX_NOACTIVATE  = 0x08000000;
    private const int WM_DROPFILES      = 0x0233;
    private const int WM_COPYDATA       = 0x004A;
    private const int WM_COPYGLOBALDATA = 0x0049;
    private const uint MSGFLT_ALLOW     = 1;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(nint hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(nint hwnd, int index, int newStyle);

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
    private static extern bool ChangeWindowMessageFilterEx(nint hWnd, uint message, uint action, nint pChangeFilterStruct);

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
        BuildDonutSlices();
    }

    private void BuildDonutSlices(IReadOnlyList<RingSliceOption>? customOptions = null)
    {
        SlicesCanvas.Children.Clear();
        _slices.Clear();
        _highlightedSlice = null;

        var items = customOptions ?? _converter.GetSliceOptions(null);

        double step = 360.0 / items.Count;
        double gap = 3.0;

        for (int i = 0; i < items.Count; i++)
        {
            // Üstten başlayarak (-90°) saat yönünde yerleştir
            double centerAngle = -90.0 + (i * step);
            double startDeg = centerAngle - (step / 2.0) + (gap / 2.0);
            double endDeg = centerAngle + (step / 2.0) - (gap / 2.0);

            var (fmt, sub, color) = items[i];

            var scaleTransform = new ScaleTransform(1.0, 1.0, CenterX, CenterY);
            var container = new Canvas
            {
                Width = 310,
                Height = 310,
                Opacity = 1.0,
                IsHitTestVisible = false,
                RenderTransform = scaleTransform
            };

            var path = new WpfPath
            {
                Data = CreateAnnularSectorGeometry(CenterX, CenterY, InnerRadius, OuterRadius, startDeg, endDeg),
                Fill = new SolidColorBrush(WpfColor.FromArgb(215, 22, 24, 34)),
                Stroke = new SolidColorBrush(WpfColor.FromArgb(140, color.R, color.G, color.B)),
                StrokeThickness = 1.5
            };

            container.Children.Add(path);

            // Etiket konumu (dilim ortası)
            double midRad = centerAngle * Math.PI / 180.0;
            double labelRadius = (InnerRadius + OuterRadius) / 2.0;
            double lx = CenterX + labelRadius * Math.Cos(midRad);
            double ly = CenterY + labelRadius * Math.Sin(midRad);

            var labelPanel = new StackPanel
            {
                IsHitTestVisible = false,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            labelPanel.Children.Add(new TextBlock
            {
                Text = fmt,
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(color),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            });
            labelPanel.Children.Add(new TextBlock
            {
                Text = sub,
                FontSize = 9,
                Foreground = new SolidColorBrush(WpfColor.FromRgb(0x94, 0xA3, 0xB8)),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            });

            labelPanel.Measure(new Size(100, 100));
            Canvas.SetLeft(labelPanel, lx - (labelPanel.DesiredSize.Width / 2));
            Canvas.SetTop(labelPanel, ly - (labelPanel.DesiredSize.Height / 2));
            container.Children.Add(labelPanel);

            SlicesCanvas.Children.Add(container);
            _slices.Add(new DonutSlice(fmt, sub, color, startDeg, endDeg, path, labelPanel, container, scaleTransform));
        }
    }

    private static PathGeometry CreateAnnularSectorGeometry(
        double cx, double cy, double rInner, double rOuter, double startAngleDeg, double endAngleDeg)
    {
        double startRad = startAngleDeg * Math.PI / 180.0;
        double endRad = endAngleDeg * Math.PI / 180.0;

        WpfPoint p1 = new(cx + rOuter * Math.Cos(startRad), cy + rOuter * Math.Sin(startRad));
        WpfPoint p2 = new(cx + rOuter * Math.Cos(endRad), cy + rOuter * Math.Sin(endRad));
        WpfPoint p3 = new(cx + rInner * Math.Cos(endRad), cy + rInner * Math.Sin(endRad));
        WpfPoint p4 = new(cx + rInner * Math.Cos(startRad), cy + rInner * Math.Sin(startRad));

        bool isLargeArc = (endAngleDeg - startAngleDeg) > 180.0;

        var figure = new PathFigure { StartPoint = p1, IsClosed = true };
        figure.Segments.Add(new ArcSegment(p2, new Size(rOuter, rOuter), 0, isLargeArc, SweepDirection.Clockwise, true));
        figure.Segments.Add(new LineSegment(p3, true));
        figure.Segments.Add(new ArcSegment(p4, new Size(rInner, rInner), 0, isLargeArc, SweepDirection.Counterclockwise, true));

        var geom = new PathGeometry();
        geom.Figures.Add(figure);
        return geom;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        nint hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == nint.Zero) return;

        int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_NOACTIVATE);

        ChangeWindowMessageFilterEx(hwnd, (uint)WM_DROPFILES, MSGFLT_ALLOW, nint.Zero);
        ChangeWindowMessageFilterEx(hwnd, (uint)WM_COPYDATA, MSGFLT_ALLOW, nint.Zero);
        ChangeWindowMessageFilterEx(hwnd, (uint)WM_COPYGLOBALDATA, MSGFLT_ALLOW, nint.Zero);

        DragAcceptFiles(hwnd, true);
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
                if (!string.IsNullOrEmpty(path)) files.Add(path);
            }

            DragQueryPoint(hDrop, out POINT pt);

            nint hwnd = new WindowInteropHelper(this).Handle;
            double dpiScale = hwnd != nint.Zero ? GetDpiForWindow(hwnd) / 96.0 : 1.0;
            if (dpiScale <= 0) dpiScale = 1.0;

            var clientPos = new WpfPoint(pt.X / dpiScale, pt.Y / dpiScale);
            var targetSlice = FindHoveredSlice(clientPos) ?? _highlightedSlice;
            string targetFormat = targetSlice?.Format ?? "PNG";

            // Eğer ortaya (merkez daire) veya geçerli dilim dışına bırakıldıysa işlemi iptal et ve animasyonla kapan
            if (targetSlice is null)
            {
                HideWithAnimation();
                return;
            }

            HideWithAnimation(() =>
            {
                ProcessDroppedFiles(files.ToArray(), targetFormat);
            });
        }
        finally
        {
            DragFinish(hDrop);
        }
    }

    public void ShowAtCursor(WpfPoint? passedPoint = null)
    {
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

        Left = (screenX / dpiScale) - (Width / 2);
        Top = (screenY / dpiScale) - (Height / 2);

        ResetHighlight();
        Show();
        PlayEntranceAnimation();
    }

    private void PlayEntranceAnimation()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(140);

        for (int i = 0; i < _slices.Count; i++)
        {
            var slice = _slices[i];
            slice.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            slice.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            slice.Container.BeginAnimation(OpacityProperty, null);

            var animScale = new DoubleAnimation(0.72, 1.0, duration)
            {
                EasingFunction = ease,
                FillBehavior = FillBehavior.Stop
            };
            var animFade = new DoubleAnimation(0.0, 1.0, duration)
            {
                EasingFunction = ease,
                FillBehavior = FillBehavior.Stop
            };

            slice.Container.Opacity = 1.0;
            slice.Scale.ScaleX = 1.0;
            slice.Scale.ScaleY = 1.0;

            slice.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, animScale);
            slice.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, animScale);
            slice.Container.BeginAnimation(OpacityProperty, animFade);
        }
    }

    public void HideWithAnimation(Action? onCompleted = null)
    {
        if (!IsVisible)
        {
            onCompleted?.Invoke();
            return;
        }

        PlayExitAnimation(() =>
        {
            Hide();
            ResetHighlight();
            onCompleted?.Invoke();
        });
    }

    private void PlayExitAnimation(Action onCompleted)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var duration = TimeSpan.FromMilliseconds(110);
        int totalSlices = _slices.Count;
        if (totalSlices == 0)
        {
            onCompleted();
            return;
        }

        bool fired = false;
        for (int i = 0; i < totalSlices; i++)
        {
            var slice = _slices[i];
            var animScale = new DoubleAnimation(1.0, 0.65, duration)
            {
                EasingFunction = ease,
                FillBehavior = FillBehavior.Stop
            };
            var animFade = new DoubleAnimation(1.0, 0.0, duration)
            {
                EasingFunction = ease,
                FillBehavior = FillBehavior.Stop
            };

            if (i == 0)
            {
                animFade.Completed += (_, _) =>
                {
                    if (fired) return;
                    fired = true;
                    onCompleted();
                };
            }

            slice.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, animScale);
            slice.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, animScale);
            slice.Container.BeginAnimation(OpacityProperty, animFade);
        }
    }

    private void Window_DragEnter(object sender, DragEventArgs e) => HandleDrag(e);
    private void Window_DragOver(object sender, DragEventArgs e) => HandleDrag(e);
    private void Window_DragLeave(object sender, DragEventArgs e) => ResetHighlight();

    private void HandleDrag(DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            {
                var cat = _converter.DetectCategory(files);
                if (cat != _currentCategory)
                {
                    _currentCategory = cat;
                    BuildDonutSlices(_converter.GetSliceOptions(files));
                }
            }

            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
            UpdateHighlight(e.GetPosition(this));
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
    }

    private void UpdateHighlight(WpfPoint pos)
    {
        var hovered = FindHoveredSlice(pos);
        if (_highlightedSlice != hovered)
        {
            ResetHighlight();
            _highlightedSlice = hovered;
            if (_highlightedSlice is not null)
            {
                var c = _highlightedSlice.AccentColor;
                _highlightedSlice.PathVisual.Data = CreateAnnularSectorGeometry(
                    CenterX, CenterY, InnerRadius, HoverOuterRadius, _highlightedSlice.StartAngleDeg, _highlightedSlice.EndAngleDeg);
                _highlightedSlice.PathVisual.Fill = new SolidColorBrush(WpfColor.FromArgb(245, (byte)(c.R * 0.28), (byte)(c.G * 0.28), (byte)(c.B * 0.28)));
                _highlightedSlice.PathVisual.Stroke = new SolidColorBrush(c);
                _highlightedSlice.PathVisual.StrokeThickness = 2.5;

                CenterCircle.BorderBrush = new SolidColorBrush(c);
                CenterIconText.Foreground = new SolidColorBrush(c);
                CenterTitleText.Text = _highlightedSlice.Format;
                CenterSubtitleText.Text = "Bırak & Dönüştür";
            }
        }
    }

    private void ResetHighlight()
    {
        if (_highlightedSlice is not null)
        {
            var c = _highlightedSlice.AccentColor;
            _highlightedSlice.PathVisual.Data = CreateAnnularSectorGeometry(
                CenterX, CenterY, InnerRadius, OuterRadius, _highlightedSlice.StartAngleDeg, _highlightedSlice.EndAngleDeg);
            _highlightedSlice.PathVisual.Fill = new SolidColorBrush(WpfColor.FromArgb(215, 22, 24, 34));
            _highlightedSlice.PathVisual.Stroke = new SolidColorBrush(WpfColor.FromArgb(140, c.R, c.G, c.B));
            _highlightedSlice.PathVisual.StrokeThickness = 1.5;
            _highlightedSlice = null;
        }

        CenterCircle.BorderBrush = new SolidColorBrush(WpfColor.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        CenterIconText.Foreground = new SolidColorBrush(WpfColor.FromRgb(0x38, 0xBD, 0xF8));
        CenterTitleText.Text = "BURAYA BIRAK";
        CenterSubtitleText.Text = "Dönüştür";
    }

    private DonutSlice? FindHoveredSlice(WpfPoint pos)
    {
        double dx = pos.X - CenterX;
        double dy = pos.Y - CenterY;
        double dist = Math.Sqrt(dx * dx + dy * dy);

        // Merkez dairenin içindeyse iptal/nötr bölge
        if (dist < InnerRadius - 4) return null;

        double angleDeg = Math.Atan2(dy, dx) * 180.0 / Math.PI; // -180 .. +180

        foreach (var slice in _slices)
        {
            if (IsAngleBetween(angleDeg, slice.StartAngleDeg - 2.0, slice.EndAngleDeg + 2.0))
                return slice;
        }
        return null;
    }

    private static bool IsAngleBetween(double angle, double start, double end)
    {
        // Açıları [-180, 180) veya [0, 360) normalize et
        double a = ((angle % 360) + 360) % 360;
        double s = ((start % 360) + 360) % 360;
        double e = ((end % 360) + 360) % 360;

        if (s <= e) return a >= s && a <= e;
        return a >= s || a <= e;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            HideWithAnimation();
            return;
        }

        string[]? files = e.Data.GetData(DataFormats.FileDrop) as string[];
        var targetSlice = _highlightedSlice ?? FindHoveredSlice(e.GetPosition(this));

        // Eğer merkeze veya dilim dışına bırakıldıysa işlemi iptal et ve animasyonla kapan
        if (targetSlice is null || files is null || files.Length == 0)
        {
            HideWithAnimation();
            return;
        }

        HideWithAnimation(() =>
        {
            ProcessDroppedFiles(files, targetSlice.Format);
        });
    }

    private async void ProcessDroppedFiles(string[] files, string targetFormat)
    {
        if (files.Length > 1)
        {
            _notifier?.ShowInfo("AsiLiKo Ring", $"{files.Length} dosya {targetFormat} formatına dönüştürülüyor...", 2500);
        }

        await Task.Run(() =>
        {
            try
            {
                string? targetDir = !_settings.SaveNextToOriginal && Directory.Exists(_settings.CustomSaveDirectory)
                    ? _settings.CustomSaveDirectory
                    : null;

                var outputs = _converter.ConvertFiles(files, targetFormat, _settings.Quality, targetDir);

                if (outputs.Count == 1)
                {
                    string outPath = outputs[0];
                    _notifier?.ShowClickableInfo(
                        "AsiLiKo Ring",
                        $"Dönüştürme tamamlandı ({targetFormat}):\n{System.IO.Path.GetFileName(outPath)} (Açmak için tıklayın)",
                        () => OpenInExplorer(outPath));
                }
                else if (outputs.Count > 1)
                {
                    string firstOut = outputs[0];
                    _notifier?.ShowClickableInfo(
                        "AsiLiKo Ring",
                        $"{outputs.Count} dosya başarıyla {targetFormat} formatına dönüştürüldü. (Klasörü açmak için tıklayın)",
                        () => OpenInExplorer(firstOut));
                }
            }
            catch (Exception ex)
            {
                _notifier?.ShowError("AsiLiKo Ring Hatası", $"Dönüştürme sırasında sorun oluştu: {ex.Message}");
            }
        });
    }

    private static void OpenInExplorer(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"");
            }
            else if (Directory.Exists(path))
            {
                System.Diagnostics.Process.Start("explorer.exe", $"\"{path}\"");
            }
        }
        catch { }
    }
}
