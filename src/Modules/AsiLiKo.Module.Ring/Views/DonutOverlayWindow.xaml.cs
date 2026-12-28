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

namespace AsiLiKo.Module.Ring.Views;

/// <summary>
/// Sürüklenen dosyalar için imleçte açılan halka. Görünüm Filee'nin "donut" menüsünden esinlenmiştir:
/// aralıklı, köşeleri yuvarlatılmış dilimler; üzerine gelinen dilim dışa doğru çıkar ve vurgu rengini alır.
/// Tab veya fare tekerleği arka yüzdeki araçlara geçer. Bırakınca halka ilerleme göstergesine dönüşür.
/// </summary>
public partial class DonutOverlayWindow : Window
{
    private readonly FileConvertService _converter = new();
    private readonly RingSettings _settings;
    private readonly INotificationService? _notifier;

    private sealed class SliceVisual
    {
        public required RingSliceOption Option { get; init; }
        public required double MidAngle { get; init; }        // radyan, saat 12'den saat yönünde
        public required WpfPath Border { get; init; }
        public required WpfPath Body { get; init; }
        public required TextBlock Label { get; init; }
        public required TextBlock Subtitle { get; init; }
        public required Canvas Container { get; init; }
        public required TranslateTransform Offset { get; init; }
    }

    private readonly List<SliceVisual> _slices = [];
    private SliceVisual? _highlighted;
    private RingSliceSet _set;
    private bool _showingBack;
    private string[] _currentFiles = [];
    private string _filesKey = "";
    private bool _busy;
    private CancellationTokenSource? _cancel; // süren dönüştürme

    // Geometri (pencere 340×340)
    private const double C = 170.0;
    private const double InnerRadius = 60.0;
    private const double OuterRadius = 148.0;
    private const double Gap = 6.0;
    private const double Corner = 9.0;
    private const double PopOut = 7.0;
    private const double ProgressRadius = 43.0;

    // Renkler (tema sözlüğünden okunur)
    private Brush _sliceFill = Brushes.Black, _sliceBorder = Brushes.Gray, _plateFill = Brushes.Black;
    private Brush _text0 = Brushes.White, _text1 = Brushes.Gray, _accent = Brushes.SlateBlue;
    private Brush _success = Brushes.SeaGreen, _error = Brushes.IndianRed, _centerFill = Brushes.Black;

    // ── Win32: yönetici modunda da sürükle-bırak çalışsın (UIPI) ─────────────
    private const int GWL_EXSTYLE       = -20;
    private const int WS_EX_NOACTIVATE  = 0x08000000;
    private const int WM_DROPFILES      = 0x0233;
    private const int WM_COPYDATA       = 0x004A;
    private const int WM_COPYGLOBALDATA = 0x0049;
    private const uint MSGFLT_ALLOW     = 1;

    [DllImport("user32.dll")] private static extern int GetWindowLong(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(nint hwnd, int index, int newStyle);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetCursorPos(out POINT lpPoint);
    [DllImport("shell32.dll", CharSet = CharSet.Auto)] private static extern void DragAcceptFiles(nint hwnd, bool fAccept);
    [DllImport("shell32.dll", CharSet = CharSet.Auto)] private static extern uint DragQueryFile(nint hDrop, uint iFile, [Out] StringBuilder? lpszFile, uint cch);
    [DllImport("shell32.dll")] private static extern bool DragQueryPoint(nint hDrop, out POINT lppt);
    [DllImport("shell32.dll")] private static extern void DragFinish(nint hDrop);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool ChangeWindowMessageFilterEx(nint hWnd, uint message, uint action, nint pChangeFilterStruct);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    public DonutOverlayWindow(RingSettings settings, INotificationService? notifier = null)
    {
        _settings = settings;
        _notifier = notifier;
        InitializeComponent();
        LoadThemeBrushes();
        _set = _converter.GetSliceOptions(null);
        BuildSlices();
        ResetCenter();
    }

    /// <summary>Ring meşgulken (dönüştürme sürerken) yeni bir halka açılmaz.</summary>
    public bool IsBusy => _busy;

    /// <summary>Arka yüzü olan bir dosya türü sürükleniyorsa true.</summary>
    public bool CanFlip => !_busy && IsVisible && _set.Back.Count > 0;

    // ══ Görünüm ══════════════════════════════════════════════════════════════

    private void LoadThemeBrushes()
    {
        Brush Get(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;

        _text0 = Get("BrushText0", Brushes.White);
        _text1 = Get("BrushText1", Brushes.Gray);
        _accent = Get("BrushAccent", new SolidColorBrush(WpfColor.FromRgb(0x5E, 0x6A, 0xD2)));
        _success = Get("BrushSuccess", new SolidColorBrush(WpfColor.FromRgb(0x10, 0xB9, 0x81)));
        _error = Get("BrushError", new SolidColorBrush(WpfColor.FromRgb(0xEF, 0x44, 0x44)));
        _sliceBorder = Get("BrushBorder2", Brushes.Gray);
        _sliceFill = WithAlpha(Get("BrushBg2", Brushes.Black), 0xF2);
        _centerFill = WithAlpha(Get("BrushBg1", Brushes.Black), 0xF7);
        _plateFill = WithAlpha(Get("BrushBg0", Brushes.Black), 0x8C);

        Plate.Fill = _plateFill;
        CenterCircle.Background = _centerFill;
        CenterCircle.BorderBrush = _sliceBorder;
        CenterTitleText.Foreground = _text0;
        CenterSubtitleText.Foreground = _text1;
        CenterIconText.Foreground = _accent;
        ProgressTrack.Stroke = _sliceBorder;
        ProgressArc.Stroke = _accent;
        ProgressText.Foreground = _text0;
    }

    private static Brush WithAlpha(Brush brush, byte alpha)
    {
        if (brush is not SolidColorBrush solid) return brush;
        var c = solid.Color;
        var b = new SolidColorBrush(WpfColor.FromArgb(alpha, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    private IReadOnlyList<RingSliceOption> CurrentOptions => _showingBack && _set.Back.Count > 0 ? _set.Back : _set.Front;

    private void BuildSlices()
    {
        SlicesCanvas.Children.Clear();
        _slices.Clear();
        _highlighted = null;

        var items = CurrentOptions;
        int count = items.Count;
        if (count == 0) return;
        double span = 2 * Math.PI / count;

        for (int i = 0; i < count; i++)
        {
            double mid = i * span;
            var offset = new TranslateTransform();
            var container = new Canvas { Width = 340, Height = 340, RenderTransform = offset };

            // Köşeleri yuvarlatılmış dilim: Corner kadar içe çekilmiş dilimi, 2×Corner kalınlığında yuvarlak
            // birleşimli çizgiyle çizmek köşeleri tam Corner yarıçapında yuvarlar. Alttaki biraz daha kalın
            // katman 1 px'lik kenarlığı oluşturur.
            var geometry = InsetWedge(mid, span);
            var border = new WpfPath
            {
                Data = geometry, Fill = _sliceBorder, Stroke = _sliceBorder,
                StrokeThickness = Corner * 2 + 2, StrokeLineJoin = PenLineJoin.Round
            };
            var body = new WpfPath
            {
                Data = geometry, Fill = _sliceFill, Stroke = _sliceFill,
                StrokeThickness = Corner * 2, StrokeLineJoin = PenLineJoin.Round
            };
            container.Children.Add(border);
            container.Children.Add(body);

            var label = new TextBlock
            {
                Text = items[i].Label, FontSize = items[i].Label.Length > 7 ? 12 : 13.5,
                FontWeight = FontWeights.SemiBold, Foreground = _text0,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            };
            var subtitle = new TextBlock
            {
                Text = items[i].Subtitle, FontSize = 9.5, Foreground = _text1,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            };
            var panel = new StackPanel { Children = { label, subtitle } };
            panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var labelPoint = PointAt((InnerRadius + OuterRadius) / 2 + 2, mid);
            Canvas.SetLeft(panel, labelPoint.X - panel.DesiredSize.Width / 2);
            Canvas.SetTop(panel, labelPoint.Y - panel.DesiredSize.Height / 2);
            container.Children.Add(panel);

            SlicesCanvas.Children.Add(container);
            _slices.Add(new SliceVisual
            {
                Option = items[i], MidAngle = mid, Border = border, Body = body,
                Label = label, Subtitle = subtitle, Container = container, Offset = offset
            });
        }

        UpdateDots();
    }

    /// <summary>Corner kadar içe çekilmiş, kenarları komşusuna paralel (sabit aralıklı) halka dilimi.</summary>
    private static Geometry InsetWedge(double mid, double span)
    {
        double rIn = InnerRadius + Corner;
        double rOut = OuterRadius - Corner;
        double side = Gap / 2 + Corner;   // dilim kenarının, dilimler arası çizgiye uzaklığı

        double outerHalf = Math.Max(0.002, span / 2 - Math.Asin(Math.Min(1, side / rOut)));
        double innerHalf = Math.Max(0.002, span / 2 - Math.Asin(Math.Min(1, side / rIn)));

        var figure = new PathFigure { StartPoint = PointAt(rOut, mid - outerHalf), IsClosed = true };
        figure.Segments.Add(new ArcSegment(PointAt(rOut, mid + outerHalf), new Size(rOut, rOut), 0,
            outerHalf * 2 > Math.PI, SweepDirection.Clockwise, true));
        figure.Segments.Add(new LineSegment(PointAt(rIn, mid + innerHalf), true));
        figure.Segments.Add(new ArcSegment(PointAt(rIn, mid - innerHalf), new Size(rIn, rIn), 0,
            innerHalf * 2 > Math.PI, SweepDirection.Counterclockwise, true));

        var geometry = new PathGeometry { Figures = { figure } };
        geometry.Freeze();
        return geometry;
    }

    /// <summary>Saat 12'den saat yönünde ölçülen açıdaki nokta.</summary>
    private static WpfPoint PointAt(double radius, double angle) =>
        new(C + radius * Math.Sin(angle), C - radius * Math.Cos(angle));

    private void UpdateDots()
    {
        bool hasBack = _set.Back.Count > 0;
        PageDots.Visibility = hasBack ? Visibility.Visible : Visibility.Collapsed;
        DotFront.Fill = _showingBack ? _sliceBorder : _accent;
        DotBack.Fill = _showingBack ? _accent : _sliceBorder;
    }

    private void ResetCenter()
    {
        CenterIconText.Text = CategoryGlyph(_set.Category);
        CenterIconText.Foreground = _accent;
        if (_currentFiles.Length == 1)
        {
            CenterTitleText.Text = System.IO.Path.GetFileNameWithoutExtension(_currentFiles[0]);
            CenterSubtitleText.Text = _set.Back.Count > 0 ? (_showingBack ? "Tab · ön yüz" : "Tab · diğer araçlar") : FileConvertService.CategoryLabel(_set.Category);
        }
        else if (_currentFiles.Length > 1)
        {
            CenterTitleText.Text = $"{_currentFiles.Length} {FileConvertService.CategoryLabel(_set.Category)}";
            CenterSubtitleText.Text = _set.Back.Count > 0 ? (_showingBack ? "Tab · ön yüz" : "Tab · diğer araçlar") : "Bir biçime bırakın";
        }
        else
        {
            CenterTitleText.Text = "Bırakın";
            CenterSubtitleText.Text = "Dönüştür";
        }
    }

    private static string CategoryGlyph(RingFileCategory category) => category switch
    {
        RingFileCategory.Image => "",
        RingFileCategory.Video => "",
        RingFileCategory.Audio => "",
        RingFileCategory.Pdf => "",
        RingFileCategory.Document => "",
        RingFileCategory.Archive => "",
        _ => ""
    };

    // ══ Gösterme / gizleme ═══════════════════════════════════════════════════

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        nint hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == nint.Zero) return;

        SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_NOACTIVATE);

        ChangeWindowMessageFilterEx(hwnd, WM_DROPFILES, MSGFLT_ALLOW, nint.Zero);
        ChangeWindowMessageFilterEx(hwnd, WM_COPYDATA, MSGFLT_ALLOW, nint.Zero);
        ChangeWindowMessageFilterEx(hwnd, WM_COPYGLOBALDATA, MSGFLT_ALLOW, nint.Zero);

        DragAcceptFiles(hwnd, true);
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
    }

    public void ShowAtCursor(WpfPoint? passedPoint = null)
    {
        if (_busy) return;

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

        // Tema değişmiş olabilir
        LoadThemeBrushes();
        _showingBack = false;
        _currentFiles = [];
        _filesKey = "";
        _set = _converter.GetSliceOptions(null);
        BuildSlices();
        ResetView();
        Show();
        PlayEntrance();
    }

    private void ResetView()
    {
        _highlighted = null;
        ProgressHost.Visibility = Visibility.Collapsed;
        ResultBadge.Visibility = Visibility.Collapsed;
        CenterContent.Visibility = Visibility.Visible;
        SlicesCanvas.Visibility = Visibility.Visible;
        Plate.Visibility = Visibility.Visible;
        CenterCircle.BorderBrush = _sliceBorder;
        Root.Opacity = 1;
        ResetCenter();
    }

    private void PlayEntrance()
    {
        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };
        var duration = TimeSpan.FromMilliseconds(170);
        Animate(FlipScale, ScaleTransform.ScaleXProperty, 0.78, 1, duration, ease);
        Animate(FlipScale, ScaleTransform.ScaleYProperty, 0.78, 1, duration, ease);
        Animate(PlateScale, ScaleTransform.ScaleXProperty, 0.8, 1, duration, ease);
        Animate(PlateScale, ScaleTransform.ScaleYProperty, 0.8, 1, duration, ease);
        Animate(Root, OpacityProperty, 0, 1, TimeSpan.FromMilliseconds(120), null);
    }

    public void HideWithAnimation(Action? onCompleted = null)
    {
        if (_busy) return;
        if (!IsVisible)
        {
            onCompleted?.Invoke();
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var duration = TimeSpan.FromMilliseconds(110);
        Animate(FlipScale, ScaleTransform.ScaleXProperty, 1, 0.8, duration, ease);
        Animate(FlipScale, ScaleTransform.ScaleYProperty, 1, 0.8, duration, ease);
        Animate(Root, OpacityProperty, 1, 0, duration, ease, () =>
        {
            Hide();
            FlipScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            FlipScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            Root.BeginAnimation(OpacityProperty, null);
            onCompleted?.Invoke();
        });
    }

    private static void Animate(Animatable target, DependencyProperty property, double from, double to, TimeSpan duration,
        IEasingFunction? ease, Action? completed = null)
    {
        var anim = new DoubleAnimation(from, to, duration) { EasingFunction = ease };
        if (completed is not null) anim.Completed += (_, _) => completed();
        target.BeginAnimation(property, anim);
    }

    private static void Animate(UIElement target, DependencyProperty property, double from, double to, TimeSpan duration,
        IEasingFunction? ease, Action? completed = null)
    {
        var anim = new DoubleAnimation(from, to, duration) { EasingFunction = ease };
        if (completed is not null) anim.Completed += (_, _) => completed();
        target.BeginAnimation(property, anim);
    }

    // ══ Ön / arka yüz ════════════════════════════════════════════════════════

    /// <summary>Halkayı çevirir (Tab veya fare tekerleği).</summary>
    public void Flip()
    {
        if (!CanFlip) return;

        var half = TimeSpan.FromMilliseconds(85);
        var easeIn = new QuadraticEase { EasingMode = EasingMode.EaseIn };
        var easeOut = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        Animate(FlipScale, ScaleTransform.ScaleXProperty, 1, 0, half, easeIn, () =>
        {
            _showingBack = !_showingBack;
            BuildSlices();
            ResetCenter();
            Animate(FlipScale, ScaleTransform.ScaleXProperty, 0, 1, half, easeOut);
        });
    }

    // ══ Vurgulama ════════════════════════════════════════════════════════════

    private void UpdateHighlight(WpfPoint pos)
    {
        var hovered = FindSlice(pos);
        if (ReferenceEquals(hovered, _highlighted)) return;

        if (_highlighted is not null) SetSliceState(_highlighted, false);
        _highlighted = hovered;

        if (_highlighted is null)
        {
            CenterCircle.BorderBrush = _sliceBorder;
            ResetCenter();
            return;
        }

        SetSliceState(_highlighted, true);
        CenterCircle.BorderBrush = _accent;
        CenterIconText.Text = ""; // ileri ok
        CenterTitleText.Text = _highlighted.Option.Label;
        CenterSubtitleText.Text = _highlighted.Option.Subtitle;
    }

    private void SetSliceState(SliceVisual slice, bool active)
    {
        var duration = TimeSpan.FromMilliseconds(90);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        double dx = active ? PopOut * Math.Sin(slice.MidAngle) : 0;
        double dy = active ? -PopOut * Math.Cos(slice.MidAngle) : 0;
        slice.Offset.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(dx, duration) { EasingFunction = ease });
        slice.Offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, duration) { EasingFunction = ease });

        slice.Body.Fill = slice.Body.Stroke = active ? _accent : _sliceFill;
        slice.Border.Fill = slice.Border.Stroke = active ? _accent : _sliceBorder;
        slice.Label.Foreground = active ? Brushes.White : _text0;
        slice.Subtitle.Foreground = active ? new SolidColorBrush(WpfColor.FromArgb(0xD8, 0xFF, 0xFF, 0xFF)) : _text1;
    }

    private SliceVisual? FindSlice(WpfPoint pos)
    {
        double dx = pos.X - C, dy = pos.Y - C;
        double distance = Math.Sqrt(dx * dx + dy * dy);

        // Merkez boşluk = iptal; dışarısı biraz toleranslı
        if (distance < InnerRadius - 2 || distance > OuterRadius + 30 || _slices.Count == 0) return null;

        double angle = Math.Atan2(dx, -dy);
        if (angle < 0) angle += 2 * Math.PI;
        double span = 2 * Math.PI / _slices.Count;
        int index = (int)Math.Floor((angle + span / 2) / span) % _slices.Count;
        return _slices[index];
    }

    // ══ Sürükle-bırak ════════════════════════════════════════════════════════

    private void Window_DragEnter(object sender, DragEventArgs e) => HandleDrag(e);
    private void Window_DragOver(object sender, DragEventArgs e) => HandleDrag(e);

    private void Window_DragLeave(object sender, DragEventArgs e)
    {
        if (_highlighted is not null) SetSliceState(_highlighted, false);
        _highlighted = null;
        CenterCircle.BorderBrush = _sliceBorder;
        ResetCenter();
    }

    private void HandleDrag(DragEventArgs e)
    {
        if (_busy || !e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.None;
            return;
        }

        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            UpdateFiles(files);

        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
        UpdateHighlight(e.GetPosition(this));
    }

    private void UpdateFiles(string[] files)
    {
        string key = string.Join("|", files);
        if (key == _filesKey) return;

        _filesKey = key;
        _currentFiles = files;
        _set = _converter.GetSliceOptions(files);
        if (_set.Back.Count == 0) _showingBack = false;
        BuildSlices();
        ResetCenter();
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
            var sb = new StringBuilder(1024);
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

            UpdateFiles([.. files]);
            var target = FindSlice(new WpfPoint(pt.X / dpiScale, pt.Y / dpiScale)) ?? _highlighted;
            OnDropped([.. files], target);
        }
        finally
        {
            DragFinish(hDrop);
        }
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        string[]? files = e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;
        var target = _highlighted ?? FindSlice(e.GetPosition(this));
        OnDropped(files, target);
    }

    private void OnDropped(string[]? files, SliceVisual? target)
    {
        if (_busy) return;

        // Merkeze veya dışarı bırakıldıysa iptal
        if (target is null || files is null || files.Length == 0)
        {
            HideWithAnimation();
            return;
        }

        string action = target.Option.Action;
        string label = target.Option.Label;

        if (action is FileConvertService.ActionPdfEdit or FileConvertService.ActionPdfPick)
        {
            HideWithAnimation(() => OpenPdfWindow(files, action));
            return;
        }

        if (action == FileConvertService.ActionVideoEdit)
        {
            HideWithAnimation(() => OpenVideoWindows(files));
            return;
        }

        _ = RunConversionAsync(files, action, label);
    }

    private void OpenVideoWindows(string[] files)
    {
        try
        {
            foreach (var file in files)
                WindowActivation.ShowInFront(new VideoEditorWindow(file, _settings, _notifier));
        }
        catch (Exception ex)
        {
            _notifier?.ShowError("AsiLiKo Ring", ex.Message);
        }
    }

    private void OpenPdfWindow(string[] files, string action)
    {
        var pdfs = files.Where(FileConvertService.IsPdf).ToList();
        if (pdfs.Count == 0) return;

        try
        {
            Window window = action == FileConvertService.ActionPdfPick && pdfs.Count == 1
                ? new PdfPagePickerWindow(pdfs[0], _settings, _notifier)
                : new PdfPageEditorWindow(pdfs, _settings, _notifier);
            WindowActivation.ShowInFront(window);
        }
        catch (Exception ex)
        {
            _notifier?.ShowError("AsiLiKo Ring", ex.Message);
        }
    }

    // ══ Dönüştürme ve ilerleme halkası ═══════════════════════════════════════

    private async Task RunConversionAsync(string[] files, string action, string label)
    {
        _busy = true;
        double shown = 0;
        bool indeterminate = true;
        EnterProgressMode();
        using var cancel = _cancel = new CancellationTokenSource();
        CancelButton.Content = "✕ İptal";
        CancelButton.IsEnabled = true;
        CancelButton.Visibility = Visibility.Visible;

        var progress = new Progress<double>(value =>
        {
            if (value < 0) // yüzde bilinmiyor: sayı yerine dönen halka
            {
                if (!indeterminate)
                {
                    indeterminate = true;
                    ShowSpinner();
                }
                return;
            }
            if (value <= shown) return;
            shown = Math.Min(1, value);
            if (indeterminate)
            {
                indeterminate = false;
                ProgressSpin.BeginAnimation(RotateTransform.AngleProperty, null);
                ProgressSpin.Angle = 0;
            }
            SetProgress(shown);
        });

        List<string> outputs = [];
        Exception? error = null;
        try
        {
            string? targetDir = !_settings.SaveNextToOriginal && Directory.Exists(_settings.CustomSaveDirectory)
                ? _settings.CustomSaveDirectory
                : null;
            var options = new RingConvertOptions(_settings.Quality, _settings.PdfDpi, targetDir, PasswordPromptWindow.Ask,
                ArchivePasswords.Load, PasswordPromptWindow.OfferToSave,
                name => Dispatcher.BeginInvoke(() => EngineText.Text = name), cancel.Token);
            outputs = await _converter.ConvertAsync(files, action, options, progress);
        }
        catch (Exception ex)
        {
            error = ex;
        }

        _cancel = null;
        CancelButton.Visibility = Visibility.Collapsed;

        if (error is OperationCanceledException) // İptal ya da şifre penceresinde vazgeçildi: sessizce kapan
        {
            ProgressSpin.BeginAnimation(RotateTransform.AngleProperty, null);
            PlateScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            PlateScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _busy = false;
            HideWithAnimation(ResetView);
            return;
        }

        await ShowResultAsync(error is null);
        _busy = false;
        Hide();
        ResetView();

        if (error is not null)
        {
            _notifier?.ShowError("AsiLiKo Ring", $"{label}: {error.Message}");
            return;
        }

        NotifyDone(outputs, label);
    }

    private void CancelConversion_Click(object sender, RoutedEventArgs e)
    {
        CancelButton.IsEnabled = false;
        CancelButton.Content = "İptal ediliyor…";
        _cancel?.Cancel();
    }

    private void EnterProgressMode()
    {
        if (_highlighted is not null) SetSliceState(_highlighted, false);
        _highlighted = null;

        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var duration = TimeSpan.FromMilliseconds(140);
        Animate(FlipScale, ScaleTransform.ScaleXProperty, 1, 0.6, duration, ease);
        Animate(FlipScale, ScaleTransform.ScaleYProperty, 1, 0.6, duration, ease);
        Animate(PlateScale, ScaleTransform.ScaleXProperty, 1, 0.42, duration, ease);
        Animate(PlateScale, ScaleTransform.ScaleYProperty, 1, 0.42, duration, ease);
        Animate(SlicesCanvas, OpacityProperty, 1, 0, duration, ease, () =>
        {
            SlicesCanvas.Visibility = Visibility.Hidden;
            SlicesCanvas.BeginAnimation(OpacityProperty, null);
            SlicesCanvas.Opacity = 1;
        });

        CenterContent.Visibility = Visibility.Collapsed;
        CenterCircle.BorderBrush = _sliceBorder;
        EngineText.Text = "";
        ProgressHost.Visibility = Visibility.Visible;
        ShowSpinner();
    }

    private void ShowSpinner()
    {
        ProgressText.Text = "";
        SetArc(0.22);
        ProgressSpin.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(900)) { RepeatBehavior = RepeatBehavior.Forever });
    }

    private void SetProgress(double value)
    {
        ProgressText.Text = $"%{(int)Math.Round(value * 100)}";
        SetArc(value);
    }

    /// <summary>İlerleme yayını çizer (0..1, saat 12'den başlar).</summary>
    private void SetArc(double fraction)
    {
        fraction = Math.Clamp(fraction, 0, 0.9999);
        const double c = 56; // Path 112×112, merkez 56
        var start = new WpfPoint(c, c - ProgressRadius);
        double angle = fraction * 2 * Math.PI;
        var end = new WpfPoint(c + ProgressRadius * Math.Sin(angle), c - ProgressRadius * Math.Cos(angle));
        var figure = new PathFigure { StartPoint = start };
        figure.Segments.Add(new ArcSegment(end, new Size(ProgressRadius, ProgressRadius), 0, angle > Math.PI, SweepDirection.Clockwise, true));
        ProgressArc.Data = new PathGeometry { Figures = { figure } };
    }

    private async Task ShowResultAsync(bool success)
    {
        ProgressSpin.BeginAnimation(RotateTransform.AngleProperty, null);
        ProgressSpin.Angle = 0;
        if (success)
        {
            SetProgress(1);
            await Task.Delay(140);
        }

        ProgressHost.Visibility = Visibility.Collapsed;
        ResultBadge.Background = success ? _success : _error;
        ResultGlyph.Text = success ? "" : "";
        ResultBadge.Visibility = Visibility.Visible;
        var pop = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 };
        Animate(ResultScale, ScaleTransform.ScaleXProperty, 0.5, 1, TimeSpan.FromMilliseconds(220), pop);
        Animate(ResultScale, ScaleTransform.ScaleYProperty, 0.5, 1, TimeSpan.FromMilliseconds(220), pop);

        await Task.Delay(success ? 650 : 900);

        var tcs = new TaskCompletionSource();
        Animate(Root, OpacityProperty, 1, 0, TimeSpan.FromMilliseconds(220), null, () => tcs.TrySetResult());
        await tcs.Task;
        Root.BeginAnimation(OpacityProperty, null);
        FlipScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        FlipScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        PlateScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        PlateScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
    }

    private void NotifyDone(List<string> outputs, string label)
    {
        if (outputs.Count == 0) return;
        string first = outputs[0];
        string message = outputs.Count == 1
            ? Directory.Exists(first)
                ? $"{label}: {System.IO.Path.GetFileName(first)} klasörü hazır. Açmak için tıklayın."
                : $"{label}: {System.IO.Path.GetFileName(first)} hazır. Göstermek için tıklayın."
            : $"{label}: {outputs.Count} dosya hazır. Klasörü açmak için tıklayın.";
        _notifier?.ShowDone("AsiLiKo Ring", message, () => OpenInExplorer(first));
    }

    // ══ README görselleri için önizleme ═════════════════════════════════════

    /// <summary>Halkayı ekran dışında belirli bir durumda gösterir (yalnızca --readme-shots).</summary>
    internal void PreparePreview(string[] files, bool back, int? highlightIndex, double? progress)
    {
        LoadThemeBrushes();
        _showingBack = false;
        _filesKey = "";
        UpdateFiles(files);
        if (back && _set.Back.Count > 0)
        {
            _showingBack = true;
            BuildSlices();
        }
        ResetView();
        Left = -4000;
        Top = -4000;
        Show();

        if (highlightIndex is int index && index < _slices.Count)
            UpdateHighlight(PointAt((InnerRadius + OuterRadius) / 2, _slices[index].MidAngle));

        if (progress is double value)
        {
            CenterContent.Visibility = Visibility.Collapsed;
            SlicesCanvas.Visibility = Visibility.Hidden;
            PlateScale.ScaleX = PlateScale.ScaleY = 0.42;
            ProgressHost.Visibility = Visibility.Visible;
            SetProgress(value);
        }
    }

    /// <summary>Halkanın saydam arka planlı görüntüsü.</summary>
    internal System.Windows.Media.Imaging.BitmapSource Snapshot(double scale = 2)
    {
        Root.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)(Width * scale), (int)(Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(Root);
        bitmap.Freeze();
        return bitmap;
    }

    internal static void OpenInExplorer(string path)
    {
        try
        {
            if (File.Exists(path))
                System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"");
            else if (Directory.Exists(path))
                System.Diagnostics.Process.Start("explorer.exe", $"\"{path}\"");
        }
        catch { }
    }
}
