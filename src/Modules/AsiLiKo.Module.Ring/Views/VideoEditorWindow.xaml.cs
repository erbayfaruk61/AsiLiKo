using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AsiLiKo.Contracts;
using AsiLiKo.Module.Ring.Models;
using AsiLiKo.Module.Ring.Services;
using Canvas = System.Windows.Controls.Canvas;
using Key = System.Windows.Input.Key;
using Point = System.Windows.Point;
using TextBox = System.Windows.Controls.TextBox;

namespace AsiLiKo.Module.Ring.Views;

/// <summary>Videodan parça alma, kenar kırpma, küçültme ve boyuta sığdırma penceresi.</summary>
public partial class VideoEditorWindow : Window
{
    private readonly string _path;
    private readonly RingSettings _settings;
    private readonly INotificationService? _notifier;
    private readonly VideoEditService _editor;
    private readonly List<VideoSegment> _segments = [];
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly DispatcherTimer _frameDelay = new() { Interval = TimeSpan.FromMilliseconds(200) };

    // Parça renkleri, çubukta ve listede aynı sırayla kullanılır
    private static readonly System.Windows.Media.Color[] SegmentColors =
    [
        System.Windows.Media.Color.FromRgb(0x60, 0xA5, 0xFA), System.Windows.Media.Color.FromRgb(0x34, 0xD3, 0x99),
        System.Windows.Media.Color.FromRgb(0xF5, 0x9E, 0x0B), System.Windows.Media.Color.FromRgb(0xF4, 0x72, 0xB6),
        System.Windows.Media.Color.FromRgb(0xA7, 0x8B, 0xFA), System.Windows.Media.Color.FromRgb(0x22, 0xD3, 0xEE),
    ];

    private VideoInfo? _info;
    private VideoCrop? _crop;
    private Point? _dragStart;
    private double? _dragRatio;
    private (int X, int Y) _edge;   // sürüklenen kenar: -1 sol/üst, 1 sağ/alt, 0 yok
    private Rect _dragRect;         // sürükleme başlarken kırpma alanı (ekran birimi)
    private (int X, int Y) _grab;   // tutulan kenar ya da köşe; (0,0) yeni alan çiziliyor
    private readonly System.Windows.Shapes.Rectangle[] _handles = new System.Windows.Shapes.Rectangle[8];
    private bool _tabbed;           // odak klavyeyle (Tab) mı taşındı
    private double? _start;
    private bool _playing;
    private bool _syncing;    // saat çubuğu oynatıcıdan güncellenirken geri sarma yapılmasın
    private bool _stillOnly;  // oynatıcı videoyu gösteremiyorsa kare kare ön izleme
    private CancellationTokenSource? _export;

    // Ses senkronu: sabitlenmemişken tek gecikme; sabitlenince iki noktadan geçen doğru
    private double _delay;
    private (double Time, double Delay)? _pin;
    private (double Time, double Delay)? _second;
    private readonly DispatcherTimer _clipDelay = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private CancellationTokenSource? _clipJob;
    private string? _clipFile;    // oynatıcıdaki ön izleme parçası; null ise oynatıcıda asıl video var
    private double _clipStart;
    private const string ClipPrefix = "asiliko_onizleme_";
    private const double ClipSeconds = 20;
    private const double MinPinDistance = 30;

    private AudioSync Sync => _pin is not { } pin ? new AudioSync(_delay)
        : _second is not { } second ? new AudioSync(pin.Delay)
        : AudioSync.Through(pin.Time, pin.Delay, second.Time, second.Delay);

    /// <summary>Ses kaydırılmışsa (ya da oynatıcının açamadığı .dat ise) hazırlanan parça oynatılır.</summary>
    private bool ClipMode => VideoEditService.IsDat(_path) || !Sync.IsZero;

    public VideoEditorWindow(string path, RingSettings settings, INotificationService? notifier)
    {
        _path = path;
        _settings = settings;
        _notifier = notifier;
        _editor = new FileConvertService().CreateVideoEditor();
        InitializeComponent();
        Height = Math.Max(MinHeight, Math.Min(Height, SystemParameters.WorkArea.Height));

        SourceText.Text = Path.GetFileName(path);
        // Click yerine Checked: ekran okuyucular kutuyu tıklamadan işaretler
        foreach (var option in new ToggleButton[] { SizeSame, Size1080, Size720, Size480, LimitNone, Limit16, Limit64, Limit100, LosslessBox, JoinBox })
            option.Checked += Option_Changed;
        CropBox.Checked += CropBox_Changed;
        CropBox.Unchecked += CropBox_Changed;
        _clock.Tick += (_, _) => SetTimeline((_clipFile is null ? 0 : _clipStart) + Player.Position.TotalSeconds);
        _clipDelay.Tick += async (_, _) => { _clipDelay.Stop(); await PlayClipAsync(); };
        _frameDelay.Tick += async (_, _) => { _frameDelay.Stop(); await ShowFrameAsync(); };
        PreviewArea.SizeChanged += (_, _) => DrawCrop();
        SegmentCanvas.SizeChanged += (_, _) => { DrawSegments(); DrawRuler(); };
        PreviewKeyDown += OnKey;
        PreviewMouseDown += (_, _) => _tabbed = false;
        // Alt ile boyutlandırdıktan sonra Alt'ı bırakmak pencere menüsünü açmasın
        PreviewKeyUp += (_, e) => e.Handled = e.Key == Key.System && e.SystemKey is Key.LeftAlt or Key.RightAlt;
        for (int i = 0; i < _handles.Length; i++)
        {
            _handles[i] = new System.Windows.Shapes.Rectangle
            {
                Width = 10, Height = 10, Fill = System.Windows.Media.Brushes.White,
                Stroke = System.Windows.Media.Brushes.Black, StrokeThickness = 1, IsHitTestVisible = false,
            };
            CropCanvas.Children.Add(_handles[i]);
        }
        Loaded += async (_, _) => await LoadAsync();
        Closed += (_, _) =>
        {
            _export?.Cancel();
            _clock.Stop();
            _clipDelay.Stop();
            _clipJob?.Cancel();
            DropClip();
            Player.Close();
            _editor.Cleanup();
        };
    }

    private async Task LoadAsync()
    {
        if (VideoEditService.IsDat(_path)) StatusText.Text = "VCD hazırlanıyor…";
        try
        {
            _info = await _editor.ProbeAsync(_path);
        }
        catch (Exception ex)
        {
            AsiLiKo.Contracts.AppDialog.Show(this, ex.Message, "Video Düzenle");
            Close();
            return;
        }

        SourceText.Text = $"{Path.GetFileName(_path)} · {_info.Width}×{_info.Height} · {Time(_info.Duration)}";
        Timeline.Maximum = _info.Duration;
        DeleteOldClips();
        SyncRow.Visibility = _info.HasAudio ? Visibility.Visible : Visibility.Collapsed;
        SyncHint.Visibility = SyncRow.Visibility;
        if (!VideoEditService.IsDat(_path)) OpenSource();
        UpdatePreview();
        UpdateSyncText();
        UpdatePositionText();
        DrawRuler();
        Refresh();
    }

    // ── Oynatma ───────────────────────────────────────────────────────────

    private void Player_MediaOpened(object sender, RoutedEventArgs e)
    {
        // Hazırlanan parça zaten doğru yönde
        if (_info is null || _clipFile is not null || Player.NaturalVideoWidth == _info.Width) return;
        // VCD/DVD gibi kare olmayan piksellerde yalnızca genişlik farklı görünür
        if (_info.Rotation == 0 && Player.NaturalVideoHeight == _info.Height) return;

        // Yan kaydedilmiş telefon videosunu oynatıcı döndürmez; burada döndür
        if (Player.NaturalVideoWidth == _info.Height && Player.NaturalVideoHeight == _info.Width)
            Player.LayoutTransform = new System.Windows.Media.RotateTransform(_info.Rotation);
        else
            UseStills();
    }

    private void Player_MediaFailed(object? sender, ExceptionRoutedEventArgs e)
    {
        if (_clipFile is null) { UseStills(); return; }
        SetPlaying(false);
        StatusText.Text = "Ön izleme oynatılamadı: " + e.ErrorException.Message;
    }

    private void Player_MediaEnded(object sender, RoutedEventArgs e)
    {
        SetPlaying(false);
        if (_clipFile is null) return;
        DropClip(); // sonraki Oynat kaldığı yerden yeni parça hazırlar
        UpdatePreview();
    }

    private void OpenSource()
    {
        Player.LayoutTransform = System.Windows.Media.Transform.Identity;
        Player.Source = new Uri(Path.GetFullPath(_path));
        Player.Play();
        Player.Pause();
        Player.Position = TimeSpan.FromSeconds(Timeline.Value);
    }

    private void UseStills()
    {
        SetPlaying(false);
        _stillOnly = true;
        Player.Close();
        PlayButton.IsEnabled = ClipMode;
        StatusText.Text = "Bu video oynatılamıyor; çubuğu kaydırarak kare kare bakabilirsiniz.";
        UpdatePreview();
    }

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        CropBox.IsChecked = false; // kırpma tek karede yapılır; oynatmak için kapat
        if (!_playing && ClipMode && _clipFile is null) _ = PlayClipAsync();
        else SetPlaying(!_playing);
    }

    private void SetPlaying(bool playing)
    {
        _playing = playing && (_clipFile is not null || !_stillOnly);
        PlayIcon.Text = _playing ? "\uE769" : "\uE768";
        System.Windows.Automation.AutomationProperties.SetName(PlayButton, _playing ? "Duraklat" : "Oynat");
        if (_playing)
        {
            Player.Play();
            _clock.Start();
        }
        else
        {
            Player.Pause();
            _clock.Stop();
        }
    }

    private void SetTimeline(double seconds)
    {
        _syncing = true;
        Timeline.Value = seconds;
        _syncing = false;
    }

    private void Timeline_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdatePositionText();
        if (_start is not null) DrawSegments(); // işaretlenmekte olan aralık imleçle büyür
        if (_pin is not null) UpdateSyncText(); // gecikme konuma göre değişir
        if (_syncing) return;
        if (ClipMode)
        {
            // Elle başka yere gidildi: hazır parça geçersiz, o anın karesini göster
            CancelClip();
            SetPlaying(false);
            DropClip();
            UpdatePreview();
            return;
        }
        Player.Position = TimeSpan.FromSeconds(e.NewValue);
        if (FrameImage.Visibility == Visibility.Visible)
        {
            _frameDelay.Stop();
            _frameDelay.Start();
        }
    }

    private void UpdatePositionText() =>
        PositionText.Text = $"{Time(Timeline.Value)} / {Time(Timeline.Maximum)}"
                            + (_start is double s ? $"  ·  başlangıç {Time(s)}, şimdi bitişi işaretleyin" : "");

    // ── Zamana gitme ──────────────────────────────────────────────────────

    /// <summary>
    /// "3:25", "3,25", "3.25", "3 25" → 3 dk 25 sn; üç bölüm saat:dk:sn; tek sayı saniyedir.
    /// İki nokta kullanılmışsa son bölümdeki virgül/nokta saniyenin kesridir ("3:25,4").
    /// </summary>
    internal static double? ParseTime(string text)
    {
        text = text.Trim();
        string[] parts = text.Contains(':')
            ? text.Split(':')
            : text.Split(new[] { ',', '.', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is < 1 or > 3) return null;

        double total = 0;
        for (int i = 0; i < parts.Length; i++)
        {
            var style = i == parts.Length - 1 ? NumberStyles.AllowDecimalPoint : NumberStyles.None;
            if (!double.TryParse(parts[i].Trim().Replace(',', '.'), style, CultureInfo.InvariantCulture, out double value))
                return null;
            total = total * 60 + value;
        }
        return total;
    }

    private void Go_Click(object sender, RoutedEventArgs e)
    {
        if (_info is null) return;
        if (ParseTime(GoBox.Text) is not double seconds)
        {
            StatusText.Text = "Zaman anlaşılamadı. Örnek: 3:25 (3 dk 25 sn)";
            return;
        }

        StatusText.Text = seconds > Timeline.Maximum ? $"Video {Time(Timeline.Maximum)} sürüyor; sona gidildi." : "";
        Timeline.Value = Math.Min(seconds, Timeline.Maximum);
        Timeline.Focus(); // ardından I / O ve ok tuşları çalışsın
    }

    private void GoBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        Go_Click(sender, e);
        e.Handled = true;
    }

    // ── İzleme çubuğu ─────────────────────────────────────────────────────

    /// <summary>Saniyenin çubuktaki yatay konumu; 12 birimlik tutamacın merkeziyle aynı hizada.</summary>
    private double TimeToX(double seconds) =>
        7 + seconds / Math.Max(0.001, Timeline.Maximum) * Math.Max(0, SegmentCanvas.ActualWidth - 14);

    private void DrawSegments()
    {
        SegmentCanvas.Children.Clear();
        if (_info is null) return;

        for (int i = 0; i < _segments.Count; i++)
            AddRange(_segments[i].Start, _segments[i].End, SegmentColors[i % SegmentColors.Length],
                (i + 1).ToString(), i == SegmentList.SelectedIndex);

        if (_start is double start)
            AddRange(start, Math.Max(start, Timeline.Value), SegmentColors[_segments.Count % SegmentColors.Length], "…", false);

        void AddRange(double from, double to, System.Windows.Media.Color color, string label, bool selected)
        {
            var block = new Border
            {
                Width = Math.Max(3, TimeToX(to) - TimeToX(from)),
                Height = SegmentCanvas.ActualHeight,
                Background = new System.Windows.Media.SolidColorBrush(color) { Opacity = selected ? 0.7 : 0.4 },
                BorderBrush = new System.Windows.Media.SolidColorBrush(color),
                BorderThickness = new Thickness(3, selected ? 3 : 0, 3, selected ? 3 : 0),
                Child = new TextBlock
                {
                    Text = label, FontSize = 12, FontWeight = FontWeights.Bold, Foreground = System.Windows.Media.Brushes.White,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            };
            Canvas.SetLeft(block, TimeToX(from));
            SegmentCanvas.Children.Add(block);
        }
    }

    /// <summary>Çubuğun altındaki zaman işaretleri.</summary>
    private void DrawRuler()
    {
        RulerCanvas.Children.Clear();
        if (_info is null || SegmentCanvas.ActualWidth <= 0) return;

        double[] steps = [1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600];
        double step = steps.FirstOrDefault(s => _info.Duration / s <= 10, 3600);
        var brush = (System.Windows.Media.Brush)FindResource("BrushText2");
        // Adım tam sayıyla sayılır: toplayarak ilerlemek "0:01" gibi yinelenen etiketler üretir
        for (int i = 0; i * step / 5 <= _info.Duration; i++)
        {
            double t = i * step / 5;
            bool major = i % 5 == 0;
            double x = TimeToX(t);
            RulerCanvas.Children.Add(new System.Windows.Shapes.Line { X1 = x, X2 = x, Y2 = major ? 5 : 3, Stroke = brush, StrokeThickness = 1 });
            if (!major || x > SegmentCanvas.ActualWidth - 30) continue;
            var label = new TextBlock
            {
                Text = TimeSpan.FromSeconds(t).ToString(t >= 3600 ? @"h\:mm\:ss" : @"m\:ss"), FontSize = 10, Foreground = brush,
            };
            Canvas.SetLeft(label, Math.Max(0, x - 10));
            Canvas.SetTop(label, 4);
            RulerCanvas.Children.Add(label);
        }
    }

    /// <summary>Oynatıcı ile tek kare arasında geçiş yapar.</summary>
    private void UpdatePreview()
    {
        bool cropping = CropBox.IsChecked == true;
        bool still = cropping || (ClipMode ? _clipFile is null : _stillOnly);
        if (still) SetPlaying(false);
        Player.Visibility = still ? Visibility.Collapsed : Visibility.Visible;
        FrameImage.Visibility = still ? Visibility.Visible : Visibility.Collapsed;
        CropCanvas.Visibility = cropping ? Visibility.Visible : Visibility.Collapsed;
        CropFields.Visibility = CropCanvas.Visibility;
        if (still)
        {
            _frameDelay.Stop();
            _frameDelay.Start();
        }
    }

    // ── Ses senkronu ──────────────────────────────────────────────────────

    private void Shift_Click(object sender, RoutedEventArgs e)
    {
        if (_info is null || _export is not null) return;
        double step = double.Parse((string)((FrameworkElement)sender).Tag, CultureInfo.InvariantCulture);
        double time = Timeline.Value;
        double delay = Math.Round(Math.Clamp(Sync.At(time) + step, -10, 10), 3);

        if (_pin is not { } pin) _delay = delay;
        else if (Math.Abs(time - pin.Time) < MinPinDistance) _pin = (pin.Time, delay);
        else _second = (time, delay);
        SyncChanged();
    }

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        if (_info is null || _export is not null) return;
        if (_pin is null)
            _pin = (Timeline.Value, _delay);
        else
        {
            _delay = Math.Round(Sync.At(Timeline.Value), 3);
            _pin = _second = null;
        }
        SyncChanged(replay: false);
    }

    private void SyncReset_Click(object sender, RoutedEventArgs e)
    {
        if (_info is null || _export is not null) return;
        _delay = 0;
        _pin = _second = null;
        SyncChanged();
    }

    /// <summary>Ayar değişti: eski parçayı bırak; art arda tıklamalar bitince yenisini hazırla.</summary>
    private void SyncChanged(bool replay = true)
    {
        UpdateSyncText();
        Refresh();
        if (!replay) return;

        CancelClip();
        CropBox.IsChecked = false;
        SetPlaying(false);
        DropClip();
        if (ClipMode)
        {
            PlayButton.IsEnabled = true;
            UpdatePreview();
            _clipDelay.Start();
        }
        else
        {
            PlayButton.IsEnabled = !_stillOnly;
            if (!_stillOnly) OpenSource();
            UpdatePreview();
        }
    }

    private void UpdateSyncText()
    {
        double delay = Math.Round(Sync.At(Timeline.Value), 2);
        SyncText.Text = delay == 0 ? "0 sn"
            : delay > 0 ? $"+{delay:0.0#} sn (geç)" : $"−{-delay:0.0#} sn (erken)";
        PinButton.Content = _pin is null ? "Burayı sabitle" : "Sabitlemeyi kaldır";
        SyncHint.Text = _pin is not { } pin
            ? "Ses erken geliyorsa +, geç geliyorsa − düğmesine basın; bulunduğunuz yerden yeni ayarla oynatılır."
            : _second is null
                ? $"{Time(pin.Time)} sabitlendi. Sona yakın bir yere gidip orada tekrar ayarlayın."
                : $"{Time(pin.Time)} ve {Time(_second.Value.Time)} noktaları ayarlı; aradaki fark tüm videoya yayılır.";
    }

    private async Task PlayClipAsync()
    {
        if (_info is null || _export is not null) return;
        CancelClip();
        DropClip();
        UpdatePreview();
        var job = _clipJob = new CancellationTokenSource();
        double start = Math.Clamp(Timeline.Value, 0, Math.Max(0, _info.Duration - 1));
        var sync = Sync;
        string file = Path.Combine(Path.GetTempPath(), $"{ClipPrefix}{Guid.NewGuid():N}.mp4");
        StatusText.Text = "Ön izleme hazırlanıyor…";
        try
        {
            var info = _info;
            await Task.Run(() => _editor.RenderPreviewAsync(_path, info, start, ClipSeconds, sync, file, job.Token));
            job.Token.ThrowIfCancellationRequested();
            Player.Close();
            _clipFile = file;
            _clipStart = start;
            Player.LayoutTransform = System.Windows.Media.Transform.Identity;
            Player.Source = new Uri(file);
            UpdatePreview();
            SetPlaying(true);
            Refresh();
        }
        catch (OperationCanceledException)
        {
            TryDelete(file);
        }
        catch (Exception ex)
        {
            TryDelete(file);
            StatusText.Text = ex.Message;
        }
    }

    private void CancelClip()
    {
        _clipDelay.Stop();
        _clipJob?.Cancel();
    }

    private void DropClip()
    {
        if (_clipFile is null) return;
        Player.Close();
        Player.Source = null;
        TryDelete(_clipFile);
        _clipFile = null;
    }

    private static void TryDelete(string file)
    {
        // Oynatıcı dosyayı hemen bırakmayabilir; kalan parça sonraki açılışta silinir
        try { File.Delete(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void DeleteOldClips()
    {
        foreach (var file in Directory.GetFiles(Path.GetTempPath(), ClipPrefix + "*.mp4"))
            TryDelete(file);
    }

    private async Task ShowFrameAsync()
    {
        try
        {
            byte[] bytes = await _editor.GetFrameAsync(_path, Math.Min(Timeline.Value, Math.Max(0, Timeline.Maximum - 0.1)));
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = new MemoryStream(bytes);
            bitmap.EndInit();
            FrameImage.Source = bitmap;
            DrawCrop();
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
        }
    }

    // ── Parçalar ──────────────────────────────────────────────────────────

    private void MarkStart_Click(object sender, RoutedEventArgs e)
    {
        _start = Timeline.Value;
        UpdatePositionText();
        DrawSegments();
    }

    private void MarkEnd_Click(object sender, RoutedEventArgs e)
    {
        double start = _start ?? 0, end = Timeline.Value;
        if (end - start < 0.1)
        {
            StatusText.Text = "Bitiş, başlangıçtan sonra olmalı.";
            return;
        }
        _segments.Add(new VideoSegment(start, end));
        _start = null;
        UpdatePositionText();
        Refresh();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        int index = SegmentList.SelectedIndex;
        if (index < 0) return;
        _segments.RemoveAt(index);
        SegmentList.SelectedIndex = -1;
        Refresh();
    }

    private void SegmentList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RemoveButton.IsEnabled = SegmentList.SelectedIndex >= 0;
        DrawSegments();
        if (e.AddedItems.Count > 0 && SegmentList.SelectedIndex >= 0 && !_playing)
            Timeline.Value = _segments[SegmentList.SelectedIndex].Start;
    }

    // ── Kırpma ────────────────────────────────────────────────────────────

    private void CropBox_Changed(object sender, RoutedEventArgs e)
    {
        if (CropBox.IsChecked == true && _info is not null) _crop ??= new VideoCrop(0, 0, _info.Width, _info.Height);
        UpdatePreview();
        DrawCrop();
        Refresh();
    }

    /// <summary>Videonun ön izlemede kapladığı alan (pencere birimi) ve ölçeği.</summary>
    private (Rect Area, double Scale) VideoArea()
    {
        if (_info is null || PreviewArea.ActualWidth <= 0 || PreviewArea.ActualHeight <= 0) return (Rect.Empty, 0);
        double scale = Math.Min(PreviewArea.ActualWidth / _info.Width, PreviewArea.ActualHeight / _info.Height);
        double w = _info.Width * scale, h = _info.Height * scale;
        return (new Rect((PreviewArea.ActualWidth - w) / 2, (PreviewArea.ActualHeight - h) / 2, w, h), scale);
    }

    private void DrawCrop()
    {
        var (area, scale) = VideoArea();
        if (_crop is null || scale <= 0) return;
        Canvas.SetLeft(CropRect, area.X + _crop.X * scale);
        Canvas.SetTop(CropRect, area.Y + _crop.Y * scale);
        CropRect.Width = _crop.Width * scale;
        CropRect.Height = _crop.Height * scale;

        // Köşe ve kenar ortalarındaki tutamaçlar
        var r = CropScreenRect();
        int n = 0;
        foreach (double fy in new[] { 0, 0.5, 1 })
            foreach (double fx in new[] { 0, 0.5, 1 })
            {
                if (fx == 0.5 && fy == 0.5) continue;
                Canvas.SetLeft(_handles[n], r.X + r.Width * fx - 5);
                Canvas.SetTop(_handles[n], r.Y + r.Height * fy - 5);
                n++;
            }
        CropX.Text = _crop.X.ToString();
        CropY.Text = _crop.Y.ToString();
        CropW.Text = _crop.Width.ToString();
        CropH.Text = _crop.Height.ToString();
    }

    /// <summary>Seçili oran (genişlik / yükseklik); serbestse null.</summary>
    private double? Ratio
    {
        get
        {
            if (_info is null) return null;
            string text = (string)((ComboBoxItem)RatioBox.SelectedItem).Content;
            if (text == "Özgün") return (double)_info.Width / _info.Height;
            var parts = text.Split(':');
            return parts.Length == 2 ? double.Parse(parts[0]) / double.Parse(parts[1]) : null;
        }
    }

    /// <summary>Oran seçilince, mevcut kırpmanın merkezinde o orandaki en büyük alanı kurar.</summary>
    private void Ratio_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_info is null || _crop is null || Ratio is not double ratio) return;
        double width = Math.Min(_info.Width, _info.Height * ratio), height = width / ratio;
        double cx = _crop.X + _crop.Width / 2.0, cy = _crop.Y + _crop.Height / 2.0;
        SetCrop((int)Math.Clamp(cx - width / 2, 0, _info.Width - width), (int)Math.Clamp(cy - height / 2, 0, _info.Height - height),
            (int)Math.Round(width), (int)Math.Round(height));
        Refresh();
    }

    private void SetCrop(int x, int y, int width, int height)
    {
        if (_info is null || _info.Width < 16 || _info.Height < 16) return;
        x = Math.Clamp(x, 0, _info.Width - 16);
        y = Math.Clamp(y, 0, _info.Height - 16);
        width = Math.Clamp(width, 16, _info.Width - x);
        height = Math.Clamp(height, 16, _info.Height - y);
        _crop = new VideoCrop(x, y, width, height);
        DrawCrop();
    }

    private void CropField_Changed(object sender, RoutedEventArgs e)
    {
        if (_info is not null && int.TryParse(CropX.Text, out int x) && int.TryParse(CropY.Text, out int y)
            && int.TryParse(CropW.Text, out int w) && int.TryParse(CropH.Text, out int h))
        {
            if (Ratio is double ratio)
            {
                // Değiştirilen kenar belirleyicidir; diğeri orana göre hesaplanır
                double width = sender == CropH ? h * ratio : w;
                x = Math.Clamp(x, 0, _info.Width - 16);
                y = Math.Clamp(y, 0, _info.Height - 16);
                width = Math.Min(width, Math.Min(_info.Width - x, (_info.Height - y) * ratio));
                w = (int)Math.Round(width);
                h = (int)Math.Round(width / ratio);
            }
            SetCrop(x, y, w, h);
            Refresh();
        }
        else
            DrawCrop();
    }

    private Rect CropScreenRect()
    {
        var (area, scale) = VideoArea();
        return _crop is null || scale <= 0
            ? Rect.Empty
            : new Rect(area.X + _crop.X * scale, area.Y + _crop.Y * scale, _crop.Width * scale, _crop.Height * scale);
    }

    /// <summary>İmlecin değdiği kenar ya da köşe (8 birim yakınlık).</summary>
    private (int X, int Y) HitEdge(Point p)
    {
        const double near = 8;
        var r = CropScreenRect();
        if (r.IsEmpty || p.X < r.Left - near || p.X > r.Right + near || p.Y < r.Top - near || p.Y > r.Bottom + near) return (0, 0);
        return (Math.Abs(p.X - r.Left) <= near ? -1 : Math.Abs(p.X - r.Right) <= near ? 1 : 0,
                Math.Abs(p.Y - r.Top) <= near ? -1 : Math.Abs(p.Y - r.Bottom) <= near ? 1 : 0);
    }

    private void Crop_MouseDown(object sender, MouseButtonEventArgs e)
    {
        var at = e.GetPosition(CropCanvas);
        _edge = _grab = HitEdge(at);
        _dragRect = CropScreenRect();
        _dragStart = at;
        // Köşeden tutmak, karşı köşeden yeni alan çizmekle aynı şeydir
        if (_edge.X != 0 && _edge.Y != 0)
        {
            _dragStart = new Point(_edge.X < 0 ? _dragRect.Right : _dragRect.Left, _edge.Y < 0 ? _dragRect.Bottom : _dragRect.Top);
            _edge = (0, 0);
        }
        // Shift ile sürüklemede korunacak oran, sürükleme başlamadan önceki alanınkidir
        _dragRatio = _crop is null ? null : (double)_crop.Width / _crop.Height;
        CropCanvas.CaptureMouse();
    }

    private double? DragRatio => Ratio ?? (Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift) ? _dragRatio : null);

    /// <summary>Tek kenardan boyutlandırma; oran korunuyorsa diğer boyut merkezden büyür.</summary>
    private Rect ResizeEdge(Point to, Rect area)
    {
        const double min = 8;
        var r = _dragRect;
        double left = r.Left, top = r.Top, right = r.Right, bottom = r.Bottom;
        if (_edge.X < 0) left = Math.Clamp(to.X, area.Left, Math.Max(area.Left, right - min));
        if (_edge.X > 0) right = Math.Clamp(to.X, Math.Min(area.Right, left + min), area.Right);
        if (_edge.Y < 0) top = Math.Clamp(to.Y, area.Top, Math.Max(area.Top, bottom - min));
        if (_edge.Y > 0) bottom = Math.Clamp(to.Y, Math.Min(area.Bottom, top + min), area.Bottom);
        double width = right - left, height = bottom - top;
        if (DragRatio is not double ratio) return new Rect(left, top, width, height);

        if (_edge.X != 0)
        {
            width = Math.Min(width, area.Height * ratio);
            height = width / ratio;
            left = _edge.X < 0 ? right - width : left;
            top = Math.Clamp(r.Top + (r.Height - height) / 2, area.Top, Math.Max(area.Top, area.Bottom - height));
        }
        else
        {
            height = Math.Min(height, area.Width / ratio);
            width = height * ratio;
            top = _edge.Y < 0 ? bottom - height : top;
            left = Math.Clamp(r.Left + (r.Width - width) / 2, area.Left, Math.Max(area.Left, area.Right - width));
        }
        return new Rect(left, top, width, height);
    }

    /// <summary>Alt ile: merkez yerinde kalır, karşı kenarlar birlikte hareket eder.</summary>
    private Rect ResizeCentered(Point to, Point center, Rect area)
    {
        bool edgeOnly = (_grab.X == 0) != (_grab.Y == 0);
        double halfW = edgeOnly && _grab.X == 0 ? _dragRect.Width / 2 : Math.Abs(to.X - center.X);
        double halfH = edgeOnly && _grab.Y == 0 ? _dragRect.Height / 2 : Math.Abs(to.Y - center.Y);
        double maxW = Math.Min(center.X - area.Left, area.Right - center.X);
        double maxH = Math.Min(center.Y - area.Top, area.Bottom - center.Y);
        if (DragRatio is double ratio)
        {
            // Tek kenardan tutulduysa o kenar belirler; köşede ve yeni çizimde büyük olan
            if (edgeOnly) halfW = _grab.X != 0 ? halfW : halfH * ratio;
            else halfW = Math.Max(halfW, halfH * ratio);
            halfW = Math.Max(0, Math.Min(halfW, Math.Min(maxW, maxH * ratio)));
            halfH = halfW / ratio;
        }
        else
        {
            halfW = Math.Max(0, Math.Min(halfW, maxW));
            halfH = Math.Max(0, Math.Min(halfH, maxH));
        }
        return new Rect(center.X - halfW, center.Y - halfH, halfW * 2, halfH * 2);
    }

    private void SetCropFromScreen(Rect r, Rect area, double scale) =>
        SetCrop((int)Math.Round((r.X - area.X) / scale), (int)Math.Round((r.Y - area.Y) / scale),
            (int)Math.Round(r.Width / scale), (int)Math.Round(r.Height / scale));

    private void Crop_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_dragStart is not Point from)
        {
            var (x, y) = HitEdge(e.GetPosition(CropCanvas));
            CropCanvas.Cursor = (x, y) switch
            {
                (0, 0) => System.Windows.Input.Cursors.Cross,
                (_, 0) => System.Windows.Input.Cursors.SizeWE,
                (0, _) => System.Windows.Input.Cursors.SizeNS,
                _ => x == y ? System.Windows.Input.Cursors.SizeNWSE : System.Windows.Input.Cursors.SizeNESW,
            };
            return;
        }
        var (area, scale) = VideoArea();
        if (scale <= 0) return;
        if (Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Alt))
        {
            // Tutamaçtan tutulduysa alanın merkezi, yeni çizimde tıklanan nokta sabit kalır
            var center = _grab == (0, 0) ? from : new Point(_dragRect.X + _dragRect.Width / 2, _dragRect.Y + _dragRect.Height / 2);
            var centered = ResizeCentered(e.GetPosition(CropCanvas), center, area);
            if (centered.Width >= 4 && centered.Height >= 4) SetCropFromScreen(centered, area, scale);
            return;
        }
        if (_edge != (0, 0))
        {
            SetCropFromScreen(ResizeEdge(e.GetPosition(CropCanvas), area), area, scale);
            return;
        }
        var to = e.GetPosition(CropCanvas);
        var drag = new Rect(from, to);
        drag.Intersect(area);
        if (drag.IsEmpty || drag.Width < 4 || drag.Height < 4) return;

        if (DragRatio is double r)
        {
            var anchor = new Point(Math.Clamp(from.X, area.Left, area.Right), Math.Clamp(from.Y, area.Top, area.Bottom));
            bool right = to.X >= anchor.X, down = to.Y >= anchor.Y;
            double width = Math.Max(Math.Abs(to.X - anchor.X), Math.Abs(to.Y - anchor.Y) * r);
            width = Math.Min(width, right ? area.Right - anchor.X : anchor.X - area.Left);
            width = Math.Min(width, (down ? area.Bottom - anchor.Y : anchor.Y - area.Top) * r);
            drag = new Rect(right ? anchor.X : anchor.X - width, down ? anchor.Y : anchor.Y - width / r, width, width / r);
        }
        SetCropFromScreen(drag, area, scale);
    }

    private void Crop_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _dragStart = null;
        CropCanvas.ReleaseMouseCapture();
        Refresh(); // kırpma küçüldüyse büyük çözünürlük seçenekleri gizlenir
    }

    // ── Seçenekler ve kaydetme ────────────────────────────────────────────

    private void Option_Changed(object sender, RoutedEventArgs e) => Refresh();

    private int? ShortSide => Size1080.IsChecked == true ? 1080 : Size720.IsChecked == true ? 720 : Size480.IsChecked == true ? 480 : null;

    private int? MaxMegabytes => Limit16.IsChecked == true ? 16 : Limit64.IsChecked == true ? 64 : Limit100.IsChecked == true ? 100 : null;

    private void Refresh()
    {
        int selected = SegmentList.SelectedIndex;
        SegmentList.Items.Clear();
        for (int i = 0; i < _segments.Count; i++)
        {
            var s = _segments[i];
            string text = $"{i + 1}.  {Time(s.Start)} → {Time(s.End)}   ({Time(s.Length)})";
            var item = new ListBoxItem
            {
                Content = new StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Horizontal,
                    Children =
                    {
                        new System.Windows.Shapes.Ellipse
                        {
                            Width = 10, Height = 10, Margin = new Thickness(0, 0, 8, 0),
                            Fill = new System.Windows.Media.SolidColorBrush(SegmentColors[i % SegmentColors.Length]),
                        },
                        new TextBlock { Text = text },
                    },
                },
            };
            System.Windows.Automation.AutomationProperties.SetName(item, text);
            SegmentList.Items.Add(item);
        }
        SegmentList.SelectedIndex = Math.Min(selected, _segments.Count - 1);
        DrawSegments();

        // Kaynaktan (kırpılıyorsa kırpılan alandan) büyük çözünürlükler gösterilmez
        if (_info is not null)
        {
            bool cropped = CropBox.IsChecked == true && _crop is not null;
            int shortSide = cropped ? Math.Min(_crop!.Width, _crop.Height) : Math.Min(_info.Width, _info.Height);
            foreach (var (button, size) in new[] { (Size1080, 1080), (Size720, 720), (Size480, 480) })
            {
                button.Visibility = size <= shortSide ? Visibility.Visible : Visibility.Collapsed;
                if (size > shortSide && button.IsChecked == true) SizeSame.IsChecked = true;
            }
        }
        SegmentHint.Text = _segments.Count == 0
            ? "Parça işaretlemezseniz videonun tamamı kaydedilir."
            : "Yalnızca bu parçalar kaydedilir.";
        JoinBox.IsEnabled = _segments.Count > 1;

        // Kayıpsız kesme yalnızca görüntüye dokunulmadığında yapılabilir
        bool untouched = CropBox.IsChecked != true && ShortSide is null && MaxMegabytes is null && Sync.IsZero;
        LosslessBox.IsEnabled = untouched;
        if (!untouched) LosslessBox.IsChecked = false;

        if (_info is null || _export is not null) return;
        double seconds = _segments.Count > 0 ? _segments.Sum(s => s.Length) : _info.Duration;
        StatusText.Text = $"Kaydedilecek süre: {Time(seconds)}";
        // Saniyede 700 kbit altı gözle görülür bulanıklık demek
        if (MaxMegabytes is int mb && mb * 8_000_000.0 / seconds < 700_000)
            StatusText.Text += $" · {mb} MB için uzun: görüntü kalitesi belirgin düşer, küçük çözünürlük seçmeniz önerilir.";
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_info is null || _export is not null) return;
        CancelClip();
        SetPlaying(false);
        string? targetDir = !_settings.SaveNextToOriginal && Directory.Exists(_settings.CustomSaveDirectory)
            ? _settings.CustomSaveDirectory
            : null;
        var request = new VideoEditRequest(_path, [.. _segments], JoinBox.IsChecked == true,
            CropBox.IsChecked == true ? _crop : null, ShortSide, MaxMegabytes, LosslessBox.IsChecked == true, targetDir,
            Sync: Sync.IsZero ? null : Sync);

        _export = new CancellationTokenSource();
        SaveButton.IsEnabled = false;
        CancelButton.Content = "İptal";
        Progress.Value = 0;
        Progress.Visibility = Visibility.Visible;
        string engine = ""; // kaydetme başlayınca "· CPU", "· NVIDIA NVENC"…
        StatusText.Text = "Kaydediliyor…";
        var progress = new Progress<double>(v =>
        {
            Progress.Value = v;
            if (_export is not null) StatusText.Text = $"Kaydediliyor… %{(int)(v * 100)}{engine}";
        });
        try
        {
            var token = _export.Token;
            var outputs = await Task.Run(() => _editor.ExportAsync(request, progress, token, name => engine = $" · {name}"));
            string first = outputs[0];
            StatusText.Text = outputs.Count == 1
                ? $"Hazır: {Path.GetFileName(first)} ({new FileInfo(first).Length / 1048576.0:0.#} MB)"
                : $"{outputs.Count} dosya hazır.";
            _notifier?.ShowDone("AsiLiKo Ring", $"{Path.GetFileName(first)} hazır. Göstermek için tıklayın.",
                () => DonutOverlayWindow.OpenInExplorer(first));
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "Kaydetme iptal edildi.";
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
        }
        finally
        {
            _export.Dispose();
            _export = null;
            SaveButton.IsEnabled = true;
            CancelButton.Content = "Kapat";
            Progress.Visibility = Visibility.Collapsed;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (_export is not null) _export.Cancel();
        else Close();
    }

    private void OnKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Cancel_Click(sender, e);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Tab) _tabbed = true;
        if (Keyboard.FocusedElement is TextBox) return;

        if (e.Key == Key.I) MarkStart_Click(sender, e);
        else if (e.Key == Key.O) MarkEnd_Click(sender, e);
        else if (e.Key == Key.Delete) Remove_Click(sender, e);
        // Boşluk oynatır/duraklatır. Yalnızca Tab ile bir düğmeye gelindiyse o düğmeyi çalıştırır;
        // fareyle tıklanmış "Bitiş" düğmesi boşlukta yeni parça eklemesin.
        else if (e.Key == Key.Space && !(_tabbed && Keyboard.FocusedElement is ButtonBase))
        {
            if (PlayButton.IsEnabled) Play_Click(sender, e);
        }
        else return;
        e.Handled = true;
    }

    private static string Time(double seconds) =>
        TimeSpan.FromSeconds(seconds).ToString(seconds >= 3600 ? @"h\:mm\:ss\.f" : @"mm\:ss\.f", CultureInfo.InvariantCulture);
}
