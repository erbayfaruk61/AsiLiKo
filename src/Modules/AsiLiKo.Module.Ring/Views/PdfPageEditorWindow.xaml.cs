using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Key = System.Windows.Input.Key;
using ModifierKeys = System.Windows.Input.ModifierKeys;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AsiLiKo.Contracts;
using AsiLiKo.Module.Ring.Models;
using AsiLiKo.Module.Ring.Services;
using ImageMagick;
using WinPdf = Windows.Data.Pdf;
using WpfPoint = System.Windows.Point;

namespace AsiLiKo.Module.Ring.Views;

/// <summary>Düzenleyicideki bir sayfa kartı.</summary>
public sealed class PdfPageItem : INotifyPropertyChanged
{
    public required string SourcePath { get; init; }
    public required int PageIndex { get; init; }

    private bool _showSourceName;
    public bool ShowSourceName
    {
        get => _showSourceName;
        set { _showSourceName = value; OnChanged(nameof(Caption)); }
    }

    private int _rotation;
    public int Rotation
    {
        get => _rotation;
        set { _rotation = ((value % 360) + 360) % 360; OnChanged(); }
    }

    private ImageSource? _thumbnail;
    public ImageSource? Thumbnail
    {
        get => _thumbnail;
        set { _thumbnail = value; OnChanged(); OnChanged(nameof(PlaceholderVisibility)); }
    }

    private int _position;
    public int Position
    {
        get => _position;
        set { _position = value; OnChanged(); }
    }

    public int OriginalPage => PageIndex + 1;
    public Visibility PlaceholderVisibility => _thumbnail is null ? Visibility.Visible : Visibility.Collapsed;
    public string Caption => ShowSourceName
        ? $"{Path.GetFileNameWithoutExtension(SourcePath)} · s.{OriginalPage}"
        : $"Sayfa {OriginalPage}";

    public PdfPageRef ToRef() => new(SourcePath, PageIndex, Rotation);

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>
/// Kayıpsız PDF sayfa düzenleyici: sıralama, döndürme, silme, başka PDF'ten sayfa ekleme,
/// seçili sayfaları ayrı PDF veya JPG olarak kaydetme.
/// </summary>
public partial class PdfPageEditorWindow : Window
{
    private const string PageDragFormat = "AsiLiKo.PdfPages";
    private const int ThumbnailWidth = 260;

    private readonly RingSettings _settings;
    private readonly INotificationService? _notifier;
    private readonly ObservableCollection<PdfPageItem> _pages = [];
    private readonly List<string> _sources = [];
    private readonly Dictionary<string, WinPdf.PdfDocument> _renderDocs = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _renderGate = new(2);
    private readonly CancellationTokenSource _closing = new();

    private bool _dirty;
    private bool _working;
    private WpfPoint _dragStart;
    private bool _dragArmed;
    private int _dropIndex = -1;

    public PdfPageEditorWindow(IReadOnlyList<string> pdfFiles, RingSettings settings, INotificationService? notifier)
    {
        _settings = settings;
        _notifier = notifier;
        InitializeComponent();

        PageList.ItemsSource = _pages;
        PreviewKeyDown += OnPreviewKeyDown;
        Closing += OnClosing;
        Drop += (_, e) => { if (!e.Handled) PageList_Drop(PageList, e); };
        DragOver += (_, e) => { if (!e.Handled) e.Effects = HasPdfFiles(e) ? DragDropEffects.Copy : DragDropEffects.None; };

        Loaded += async (_, _) =>
        {
            foreach (string file in pdfFiles) await AddFileAsync(file, _pages.Count, markDirty: false);
            _dirty = pdfFiles.Count > 1; // birden fazla dosya açıldıysa kaydetmek anlamlı
            if (_pages.Count > 0) PageList.SelectedIndex = 0;
            UpdateState();
        };
    }

    // ══ Sayfa ekleme ve önizleme ═════════════════════════════════════════════

    private async Task AddFileAsync(string path, int insertAt, bool markDirty = true)
    {
        int count;
        try
        {
            count = await Task.Run(() => PdfConvertService.GetPageCount(path));
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
            return;
        }

        if (!_sources.Contains(path, StringComparer.OrdinalIgnoreCase)) _sources.Add(path);
        bool showSource = _sources.Count > 1;
        if (showSource) RefreshCaptions();

        insertAt = Math.Clamp(insertAt, 0, _pages.Count);
        var added = new List<PdfPageItem>();
        for (int i = 0; i < count; i++)
        {
            var item = new PdfPageItem { SourcePath = path, PageIndex = i, ShowSourceName = showSource };
            _pages.Insert(insertAt + i, item);
            added.Add(item);
        }

        if (markDirty) _dirty = true;
        Renumber();
        UpdateState();
        _ = LoadThumbnailsAsync(added);
    }

    /// <summary>İkinci bir dosya eklenince mevcut kartlar da dosya adını göstersin.</summary>
    private void RefreshCaptions()
    {
        foreach (var page in _pages) page.ShowSourceName = true;
    }

    private async Task LoadThumbnailsAsync(IEnumerable<PdfPageItem> items)
    {
        foreach (var item in items)
        {
            if (_closing.IsCancellationRequested) return;
            await _renderGate.WaitAsync();
            try
            {
                if (_closing.IsCancellationRequested) return;
                if (!_renderDocs.TryGetValue(item.SourcePath, out var doc))
                    _renderDocs[item.SourcePath] = doc = await PdfRenderService.OpenAsync(item.SourcePath);

                byte[] png = await PdfRenderService.RenderPagePngAsync(doc, item.PageIndex, ThumbnailWidth);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = new MemoryStream(png);
                bitmap.EndInit();
                bitmap.Freeze();
                item.Thumbnail = bitmap;
            }
            catch
            {
                // Önizleme olmadan da düzenlenebilir; sayfa numarası gösterilir
            }
            finally
            {
                _renderGate.Release();
            }
        }
    }

    // ══ Araç çubuğu ══════════════════════════════════════════════════════════

    private List<PdfPageItem> SelectedInOrder() =>
        _pages.Where(p => PageList.SelectedItems.Contains(p)).ToList();

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "PDF dosyaları (*.pdf)|*.pdf",
            Multiselect = true,
            Title = "Eklenecek PDF'leri seçin"
        };
        if (dialog.ShowDialog(this) != true) return;

        int insertAt = PageList.SelectedItems.Count > 0 ? _pages.IndexOf(SelectedInOrder().Last()) + 1 : _pages.Count;
        foreach (string file in dialog.FileNames)
        {
            int before = _pages.Count;
            await AddFileAsync(file, insertAt);
            insertAt += _pages.Count - before;
        }
    }

    private void RotateLeft_Click(object sender, RoutedEventArgs e) => RotateSelected(-90);
    private void RotateRight_Click(object sender, RoutedEventArgs e) => RotateSelected(90);

    private void RotateSelected(int degrees)
    {
        var selected = SelectedInOrder();
        if (selected.Count == 0) return;
        foreach (var item in selected) item.Rotation += degrees;
        _dirty = true;
        UpdateState();
    }

    private void Delete_Click(object sender, RoutedEventArgs e) => DeleteSelected();

    private void DeleteSelected()
    {
        var selected = SelectedInOrder();
        if (selected.Count == 0) return;
        if (selected.Count == _pages.Count)
        {
            ShowError("Tüm sayfalar silinemez; en az bir sayfa kalmalı.");
            return;
        }

        int firstIndex = _pages.IndexOf(selected[0]);
        foreach (var item in selected) _pages.Remove(item);
        _dirty = true;
        Renumber();
        if (_pages.Count > 0) PageList.SelectedIndex = Math.Min(firstIndex, _pages.Count - 1);
        UpdateState();
    }

    private void MoveLeft_Click(object sender, RoutedEventArgs e) => MoveSelected(-1);
    private void MoveRight_Click(object sender, RoutedEventArgs e) => MoveSelected(1);

    private void MoveSelected(int direction)
    {
        var selected = SelectedInOrder();
        if (selected.Count == 0) return;

        int first = _pages.IndexOf(selected[0]);
        int last = _pages.IndexOf(selected[^1]);
        int target = direction < 0 ? first - 1 : last + 2;
        if (target < 0 || target > _pages.Count) return;
        MoveItems(selected, target);
    }

    /// <summary>Seçili kartları <paramref name="insertIndex"/> konumuna (taşımadan önceki sıraya göre) taşır.</summary>
    private void MoveItems(List<PdfPageItem> items, int insertIndex)
    {
        int before = items.Count(i => _pages.IndexOf(i) < insertIndex);
        foreach (var item in items) _pages.Remove(item);
        int at = Math.Clamp(insertIndex - before, 0, _pages.Count);
        for (int i = 0; i < items.Count; i++) _pages.Insert(at + i, items[i]);

        PageList.SelectedItems.Clear();
        foreach (var item in items) PageList.SelectedItems.Add(item);
        PageList.ScrollIntoView(items[0]);
        _dirty = true;
        Renumber();
        UpdateState();
    }

    private async void Extract_Click(object sender, RoutedEventArgs e)
    {
        var selected = SelectedInOrder();
        if (selected.Count == 0) return;

        string first = selected[0].SourcePath;
        string dir = FileNaming.ResolveDirectory(first, TargetDirectory);
        string target = FileNaming.UniqueFile(dir, $"{Path.GetFileNameWithoutExtension(first)}_secilen", "pdf");
        await RunAsync($"{selected.Count} sayfa yeni PDF'e kaydediliyor…", async () =>
        {
            var refs = selected.Select(p => p.ToRef()).ToList();
            await Task.Run(() => new PdfConvertService().Compose(refs, target));
            Notify($"{selected.Count} sayfa {Path.GetFileName(target)} olarak kaydedildi. Göstermek için tıklayın.", target);
        });
    }

    private async void Images_Click(object sender, RoutedEventArgs e)
    {
        var selected = SelectedInOrder();
        if (selected.Count == 0) return;

        string first = selected[0].SourcePath;
        string dir = FileNaming.ResolveDirectory(first, TargetDirectory);
        string baseName = Path.GetFileNameWithoutExtension(first);
        string outDir = selected.Count == 1 ? dir : FileNaming.UniqueDirectory(dir, $"{baseName}_secilen_jpg");

        await RunAsync($"{selected.Count} sayfa JPG olarak kaydediliyor…", async () =>
        {
            if (selected.Count > 1) Directory.CreateDirectory(outDir);
            string last = outDir;
            int n = 0;
            foreach (var page in selected)
            {
                if (!_renderDocs.TryGetValue(page.SourcePath, out var doc))
                    _renderDocs[page.SourcePath] = doc = await PdfRenderService.OpenAsync(page.SourcePath);
                int width = PdfRenderService.WidthForDpi(doc, page.PageIndex, _settings.PdfDpi);
                byte[] png = await PdfRenderService.RenderPagePngAsync(doc, page.PageIndex, width);
                string name = $"{Path.GetFileNameWithoutExtension(page.SourcePath)}_sayfa{page.OriginalPage}";
                string target = FileNaming.UniqueFile(outDir, name, "jpg");
                int rotation = page.Rotation;
                await Task.Run(() =>
                {
                    using var image = new MagickImage(png);
                    if (rotation != 0) image.Rotate(rotation);
                    image.ColorAlpha(MagickColors.White);
                    image.Quality = (uint)Math.Clamp(_settings.Quality, 1, 100);
                    image.Write(target, MagickFormat.Jpeg);
                });
                last = target;
                StatusText.Text = $"JPG kaydediliyor… {++n}/{selected.Count}";
            }
            Notify(selected.Count == 1
                ? $"{Path.GetFileName(last)} kaydedildi. Göstermek için tıklayın."
                : $"{selected.Count} sayfa JPG olarak kaydedildi. Klasörü açmak için tıklayın.",
                selected.Count == 1 ? last : outDir);
        });
    }

    // ══ Kaydetme ═════════════════════════════════════════════════════════════

    private string? TargetDirectory =>
        !_settings.SaveNextToOriginal && Directory.Exists(_settings.CustomSaveDirectory) ? _settings.CustomSaveDirectory : null;

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_pages.Count == 0) return;
        string first = _sources[0];
        string dir = FileNaming.ResolveDirectory(first, TargetDirectory);
        string target = FileNaming.UniqueFile(dir, $"{Path.GetFileNameWithoutExtension(first)}_duzenlendi", "pdf");
        await SaveToAsync(target);
    }

    private async void SaveAs_Click(object sender, RoutedEventArgs e)
    {
        if (_pages.Count == 0) return;
        string first = _sources[0];
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "PDF dosyası (*.pdf)|*.pdf",
            InitialDirectory = FileNaming.ResolveDirectory(first, TargetDirectory),
            FileName = $"{Path.GetFileNameWithoutExtension(first)}_duzenlendi.pdf",
            OverwritePrompt = true,
            Title = "Düzenlenen PDF'i kaydet"
        };
        if (dialog.ShowDialog(this) != true) return;
        await SaveToAsync(dialog.FileName);
    }

    private async Task SaveToAsync(string target)
    {
        var refs = _pages.Select(p => p.ToRef()).ToList();
        bool ok = await RunAsync("Kaydediliyor…", async () =>
        {
            // Kaynaklardan birinin üzerine yazılacaksa önizleme belgeleri dosyayı tutmasın
            if (_sources.Contains(target, StringComparer.OrdinalIgnoreCase)) _renderDocs.Clear();
            await Task.Run(() => new PdfConvertService().Compose(refs, target));
        });
        if (!ok) return;

        _dirty = false;
        Notify($"{refs.Count} sayfa {Path.GetFileName(target)} olarak kaydedildi. Göstermek için tıklayın.", target);
        Close();
    }

    private async Task<bool> RunAsync(string status, Func<Task> work)
    {
        if (_working) return false;
        _working = true;
        UpdateState();
        StatusText.Text = status;
        Cursor = Cursors.Wait;
        try
        {
            await work();
            return true;
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
            return false;
        }
        finally
        {
            Cursor = null;
            _working = false;
            UpdateState();
        }
    }

    private void Notify(string message, string path) =>
        _notifier?.ShowClickableInfo("PDF Sayfa Düzenleyici", message, () => DonutOverlayWindow.OpenInExplorer(path));

    private void ShowError(string message) =>
        MessageBox.Show(this, message, "PDF Sayfa Düzenleyici", MessageBoxButton.OK, MessageBoxImage.Warning);

    // ══ Durum ════════════════════════════════════════════════════════════════

    private void Renumber()
    {
        for (int i = 0; i < _pages.Count; i++) _pages[i].Position = i + 1;
    }

    private void PageList_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateState();

    private void UpdateState()
    {
        int selected = PageList.SelectedItems.Count;
        bool hasSelection = selected > 0 && !_working;
        RotateLeftButton.IsEnabled = RotateRightButton.IsEnabled = hasSelection;
        MoveLeftButton.IsEnabled = MoveRightButton.IsEnabled = hasSelection;
        ExtractButton.IsEnabled = ImagesButton.IsEnabled = hasSelection;
        DeleteButton.IsEnabled = hasSelection && selected < _pages.Count;
        SaveButton.IsEnabled = SaveAsButton.IsEnabled = _pages.Count > 0 && !_working;

        SourceText.ToolTip = string.Join("\n", _sources);
        SourceText.Text = _sources.Count switch
        {
            0 => "",
            1 => Path.GetFileName(_sources[0]),
            _ => $"{_sources.Count} dosya: {string.Join(", ", _sources.Select(Path.GetFileName))}"
        };

        if (_working) return;
        int rotated = _pages.Count(p => p.Rotation != 0);
        StatusText.Text = $"{_pages.Count} sayfa"
            + (selected > 0 ? $" · {selected} seçili" : "")
            + (rotated > 0 ? $" · {rotated} döndürülmüş" : "")
            + (_dirty ? " · kaydedilmemiş değişiklik var" : "");
    }

    // ══ Klavye ═══════════════════════════════════════════════════════════════

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        switch (e.Key)
        {
            case Key.Delete when PageList.IsKeyboardFocusWithin || PageList.SelectedItems.Count > 0:
                DeleteSelected(); e.Handled = true; break;
            case Key.S when ctrl:
                Save_Click(this, new RoutedEventArgs()); e.Handled = true; break;
            case Key.R when ctrl:
                RotateSelected(90); e.Handled = true; break;
            case Key.L when ctrl:
                RotateSelected(-90); e.Handled = true; break;
            case Key.Left when ctrl:
                MoveSelected(-1); e.Handled = true; break;
            case Key.Right when ctrl:
                MoveSelected(1); e.Handled = true; break;
            case Key.Escape:
                Close(); e.Handled = true; break;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_working)
        {
            e.Cancel = true;
            return;
        }
        if (_dirty && MessageBox.Show(this, "Kaydedilmemiş değişiklikler var. Kaydetmeden kapatılsın mı?",
                "PDF Sayfa Düzenleyici", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            e.Cancel = true;
            return;
        }
        _closing.Cancel();
        _renderDocs.Clear();
    }

    // ══ README görselleri için önizleme ═════════════════════════════════════

    internal async Task PreparePreviewAsync()
    {
        var until = DateTime.UtcNow.AddSeconds(12);
        while (DateTime.UtcNow < until && (_pages.Count == 0 || _pages.Any(p => p.Thumbnail is null)))
            await Task.Delay(150);

        if (_pages.Count > 3)
        {
            _pages[2].Rotation = 90;
            PageList.SelectedItems.Clear();
            PageList.SelectedItems.Add(_pages[1]);
            PageList.SelectedItems.Add(_pages[2]);
        }
        _dirty = false; // önizleme kapatılırken soru sorulmasın
        UpdateState();
        await Task.Delay(200);
    }

    internal System.Windows.Media.Imaging.BitmapSource Snapshot(double scale = 1.5)
    {
        var root = (FrameworkElement)Content;
        if (root is Panel panel) panel.Background = Background;
        root.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)(root.ActualWidth * scale), (int)(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(root);
        bitmap.Freeze();
        return bitmap;
    }

    // ══ Sürükleyerek sıralama ve dışarıdan PDF bırakma ═══════════════════════

    private void PageList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(PageList);
        _dragArmed = FindItem(e.OriginalSource as DependencyObject) is not null;
    }

    private void PageList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragArmed || e.LeftButton != MouseButtonState.Pressed || _working) return;
        var pos = e.GetPosition(PageList);
        if (Math.Abs(pos.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        _dragArmed = false;
        var item = FindItem(e.OriginalSource as DependencyObject);
        if (item is null) return;
        if (!PageList.SelectedItems.Contains(item))
        {
            PageList.SelectedItems.Clear();
            PageList.SelectedItems.Add(item);
        }

        var selected = SelectedInOrder();
        DragDrop.DoDragDrop(PageList, new DataObject(PageDragFormat, selected), DragDropEffects.Move);
        HideDropLine();
    }

    private void PageList_DragOver(object sender, DragEventArgs e)
    {
        bool internalMove = e.Data.GetDataPresent(PageDragFormat);
        if (!internalMove && !HasPdfFiles(e))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        e.Effects = internalMove ? DragDropEffects.Move : DragDropEffects.Copy;
        e.Handled = true;
        _dropIndex = ComputeDropIndex(e.GetPosition(PageList));
        ShowDropLine(_dropIndex);
        AutoScroll(e.GetPosition(PageList));
    }

    private void PageList_DragLeave(object sender, DragEventArgs e) => HideDropLine();

    private async void PageList_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        int index = _dropIndex >= 0 ? _dropIndex : ComputeDropIndex(e.GetPosition(PageList));
        HideDropLine();

        if (e.Data.GetData(PageDragFormat) is List<PdfPageItem> moving)
        {
            MoveItems(moving, index);
            return;
        }

        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            foreach (string file in files.Where(FileConvertService.IsPdf))
            {
                int before = _pages.Count;
                await AddFileAsync(file, index);
                index += _pages.Count - before;
            }
        }
    }

    private static bool HasPdfFiles(DragEventArgs e) =>
        e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Any(FileConvertService.IsPdf);

    private PdfPageItem? FindItem(DependencyObject? source)
    {
        while (source is not null and not ListBoxItem)
            source = source is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
        return (source as ListBoxItem)?.DataContext as PdfPageItem;
    }

    /// <summary>İmlecin en yakın olduğu kartın soluna veya sağına göre ekleme sırası.</summary>
    private int ComputeDropIndex(WpfPoint pos)
    {
        if (_pages.Count == 0) return 0;
        double best = double.MaxValue;
        int bestIndex = _pages.Count;
        for (int i = 0; i < _pages.Count; i++)
        {
            if (PageList.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem container) continue;
            var topLeft = container.TranslatePoint(new WpfPoint(0, 0), PageList);
            var rect = new Rect(topLeft, new Size(container.ActualWidth, container.ActualHeight));
            double dy = pos.Y < rect.Top ? rect.Top - pos.Y : pos.Y > rect.Bottom ? pos.Y - rect.Bottom : 0;
            double dx = pos.X < rect.Left ? rect.Left - pos.X : pos.X > rect.Right ? pos.X - rect.Right : 0;
            double distance = dy * 4 + dx; // önce satır, sonra sütun
            if (distance < best)
            {
                best = distance;
                bestIndex = pos.X < rect.Left + rect.Width / 2 ? i : i + 1;
            }
        }
        return bestIndex;
    }

    private void ShowDropLine(int index)
    {
        if (_pages.Count == 0) { HideDropLine(); return; }
        bool after = index >= _pages.Count;
        int refIndex = after ? _pages.Count - 1 : index;
        if (PageList.ItemContainerGenerator.ContainerFromIndex(refIndex) is not ListBoxItem container) return;

        var topLeft = container.TranslatePoint(new WpfPoint(0, 0), PageList);
        double x = after ? topLeft.X + container.ActualWidth + 4 : topLeft.X - 8;
        Canvas.SetLeft(DropLine, x);
        Canvas.SetTop(DropLine, topLeft.Y + 6);
        DropLine.Height = Math.Max(20, container.ActualHeight - 12);
        DropLine.Visibility = Visibility.Visible;
    }

    private void HideDropLine()
    {
        DropLine.Visibility = Visibility.Collapsed;
        _dropIndex = -1;
    }

    private void AutoScroll(WpfPoint pos)
    {
        if (FindScrollViewer(PageList) is not { } scroll) return;
        const double edge = 40;
        if (pos.Y < edge) scroll.ScrollToVerticalOffset(scroll.VerticalOffset - 14);
        else if (pos.Y > PageList.ActualHeight - edge) scroll.ScrollToVerticalOffset(scroll.VerticalOffset + 14);
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer sv) return sv;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindScrollViewer(VisualTreeHelper.GetChild(root, i)) is { } found) return found;
        return null;
    }
}
