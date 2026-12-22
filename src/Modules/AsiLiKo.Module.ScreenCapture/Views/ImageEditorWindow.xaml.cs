using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WpfColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfMouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfRadioButton = System.Windows.Controls.RadioButton;
using WpfComboBoxItem = System.Windows.Controls.ComboBoxItem;
using WpfSelectionChangedEventArgs = System.Windows.Controls.SelectionChangedEventArgs;
using WpfColorConverter = System.Windows.Media.ColorConverter;
using WpfClipboard = System.Windows.Clipboard;
using WpfMessageBox = System.Windows.MessageBox;
using WpfSaveFileDialog = Microsoft.Win32.SaveFileDialog;
using WpfCursors = System.Windows.Input.Cursors;
using WpfTextBox = System.Windows.Controls.TextBox;
using WpfTextBlock = System.Windows.Controls.TextBlock;
using WpfImage = System.Windows.Controls.Image;
using WpfCanvas = System.Windows.Controls.Canvas;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfFlowDirection = System.Windows.FlowDirection;
using AsiLiKo.Module.ScreenCapture.Services;

namespace AsiLiKo.Module.ScreenCapture.Views;

public partial class ImageEditorWindow : Window
{
    private BitmapSource _originalBitmap;
    private readonly string? _originalFilePath;
    private WpfColor _selectedColor = WpfColor.FromRgb(0xEF, 0x44, 0x44); // Varsayılan Kırmızı
    private double _strokeThickness = 4.0;
    private string _currentTool = "Pen";
    private double _fontSize = 24.0; // Metin aracının puntosu

    private WpfPoint _shapeStartPoint;
    private Stroke? _currentShapeStroke;

    private double _zoomFactor = 1.0;
    private const double MinZoom = 0.20;
    private const double MaxZoom = 3.0;

    // Space basılı tutarak kaydırma (Pan)
    private bool _isSpacePressed;
    private bool _isPanning;
    private WpfPoint _panStartMousePoint;
    private double _panStartHScroll;
    private double _panStartVScroll;

    // Kırpma (Crop)
    private bool _isCropping;
    private Rect? _cropRect;

    // Mozaik (Mosaic)
    private bool _isMosaicing;

    // Metin Girişi
    private WpfTextBox? _activeTextBox;
    private WpfPoint _activeTextPosition;

    // Geri Al / İleri Al Geçmişi ve Katmanlar
    private interface IUndoAction
    {
        void Undo();
        void Redo();
    }

    private sealed class StrokeUndoAction(Stroke stroke, StrokeCollection strokes) : IUndoAction
    {
        public void Undo() => strokes.Remove(stroke);
        public void Redo() => strokes.Add(stroke);
    }

    private sealed class MosaicUndoAction(UIElement visual, WpfCanvas canvas, MosaicLayer item, List<MosaicLayer> list) : IUndoAction
    {
        public void Undo()
        {
            canvas.Children.Remove(visual);
            list.Remove(item);
        }

        public void Redo()
        {
            canvas.Children.Add(visual);
            list.Add(item);
        }
    }

    private sealed class TextUndoAction(UIElement visual, WpfCanvas canvas, TextLayer item, List<TextLayer> list) : IUndoAction
    {
        public bool IsNumber => item.IsNumber;

        public void Undo()
        {
            canvas.Children.Remove(visual);
            list.Remove(item);
        }

        public void Redo()
        {
            canvas.Children.Add(visual);
            list.Add(item);
        }
    }

    private sealed class CropUndoAction(
        BitmapSource previousBitmap,
        string previousDimensionText,
        BitmapSource croppedBitmap,
        string croppedDimensionText,
        StrokeCollection previousStrokes,
        List<(UIElement visual, MosaicLayer layer)> previousMosaics,
        List<(UIElement visual, TextLayer layer)> previousTexts,
        ImageEditorWindow editor) : IUndoAction
    {
        public void Undo() =>
            editor.RestoreCropState(previousBitmap, previousDimensionText, previousStrokes, previousMosaics, previousTexts);

        // Kırpılmış görselde katmanlar zaten işlenmiştir; boş katmanlarla geri döner
        public void Redo() => editor.RestoreCropState(croppedBitmap, croppedDimensionText, [], [], []);
    }

    private sealed record MosaicLayer(BitmapSource Bitmap, Rect DestinationRect);

    /// <summary>Yazı ya da numara dairesi; numarada <see cref="FontSize"/> dairenin çapıdır.</summary>
    private sealed record TextLayer(string Text, WpfPoint Position, WpfColor Color, double FontSize, bool IsNumber = false);

    private readonly List<IUndoAction> _history = [];
    private readonly List<IUndoAction> _redo = [];
    private readonly List<MosaicLayer> _mosaicLayers = [];
    private readonly List<TextLayer> _textLayers = [];

    private void Record(IUndoAction action)
    {
        _history.Add(action);
        _redo.Clear();
    }

    public ImageEditorWindow(BitmapSource imageSource, string? filePath = null)
    {
        _originalBitmap = imageSource;
        _originalFilePath = filePath;
        InitializeComponent();

        var workArea = SystemParameters.WorkArea;
        Width = Math.Min(1600, Math.Max(1000, workArea.Width * 0.88));
        Height = Math.Min(980, Math.Max(650, workArea.Height * 0.88));

        BaseImage.Source = imageSource;
        DimensionText.Text = $"Ölçü: {imageSource.PixelWidth} x {imageSource.PixelHeight} px";
        PathText.Text = !string.IsNullOrEmpty(filePath) ? filePath : "Geçici Görüntü (Kaydedilmedi)";

        UpdateDrawingAttributes();
        EditorInkCanvas.StrokeCollected += (_, e) =>
        {
            Record(new StrokeUndoAction(e.Stroke, EditorInkCanvas.Strokes));
        };

        Loaded += (_, _) => AutoFitImage();
    }

    private void AutoFitImage()
    {
        if (ImageScrollViewer.ActualWidth <= 40 || ImageScrollViewer.ActualHeight <= 40) return;

        double availableWidth = ImageScrollViewer.ActualWidth - 60;
        double availableHeight = ImageScrollViewer.ActualHeight - 60;

        double baseW = _originalBitmap.PixelWidth > 0 ? _originalBitmap.PixelWidth : (BaseImage.ActualWidth > 0 ? BaseImage.ActualWidth : 1);
        double baseH = _originalBitmap.PixelHeight > 0 ? _originalBitmap.PixelHeight : (BaseImage.ActualHeight > 0 ? BaseImage.ActualHeight : 1);

        double scaleX = availableWidth / baseW;
        double scaleY = availableHeight / baseH;
        double fitScale = Math.Min(scaleX, scaleY);

        SetZoom(fitScale > 0.05 ? fitScale : 1.0);
    }

    private void SetZoom(double zoom)
    {
        _zoomFactor = Math.Clamp(zoom, MinZoom, MaxZoom);
        CanvasScaleTransform.ScaleX = _zoomFactor;
        CanvasScaleTransform.ScaleY = _zoomFactor;
        ZoomPercentText.Text = $"{(int)(_zoomFactor * 100)}%";
        if (ZoomSlider is not null && Math.Abs(ZoomSlider.Value - (_zoomFactor * 100)) > 1)
        {
            ZoomSlider.Value = _zoomFactor * 100;
        }
    }

    private void ZoomSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        // XAML yüklenirken de tetiklenir; yüzde yazısı henüz oluşmamış olabilir
        if (ZoomPercentText is null) return;
        double zoom = e.NewValue / 100.0;
        if (Math.Abs(_zoomFactor - zoom) > 0.01)
        {
            SetZoom(zoom);
        }
    }

    private void ZoomInBtn_Click(object sender, RoutedEventArgs e) => SetZoom(_zoomFactor + 0.15);
    private void ZoomOutBtn_Click(object sender, RoutedEventArgs e) => SetZoom(_zoomFactor - 0.15);
    private void ZoomFitBtn_Click(object sender, RoutedEventArgs e) => AutoFitImage();

    // Metin yazılırken (veya başka bir metin kutusundayken) boşluk normal karakter olarak kalır
    private bool IsTyping(object? source) => _activeTextBox is not null || source is WpfTextBox;

    /// <summary>Ctrl+Z/Y/C/S ve tek tuşla araç seçimi. Tuş kullanıldıysa true.</summary>
    private bool HandleShortcut(Key key)
    {
        var modifiers = Keyboard.Modifiers;
        var none = new RoutedEventArgs();
        if (modifiers == ModifierKeys.Control && key == Key.Z) UndoBtn_Click(this, none);
        else if ((modifiers == ModifierKeys.Control && key == Key.Y)
                 || (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.Z)) RedoBtn_Click(this, none);
        else if (modifiers == ModifierKeys.Control && key == Key.C) CopyBtn_Click(this, none);
        else if (modifiers == ModifierKeys.Control && key == Key.S) SaveBtn_Click(this, none);
        else if (modifiers == ModifierKeys.None)
        {
            WpfRadioButton? tool = key switch
            {
                Key.P => ToolPenRadio, Key.H => ToolMarkerRadio, Key.L => ToolLineRadio, Key.R => ToolRectRadio,
                Key.E => ToolEllipseRadio, Key.A => ToolArrowRadio, Key.N => ToolNumberRadio,
                Key.M => ToolMosaicRadio, Key.T => ToolTextRadio, Key.C => ToolCropRadio, _ => null,
            };
            if (tool is null) return false;
            tool.IsChecked = true;
            ToolRadio_Click(tool, none);
        }
        else return false;
        return true;
    }

    private void Window_KeyDown(object sender, WpfKeyEventArgs e)
    {
        if (IsTyping(e.OriginalSource)) return;
        if (e.Key != Key.Space)
        {
            e.Handled = HandleShortcut(e.Key);
            return;
        }

        // Odaktaki düğmenin/radyonun boşlukla tetiklenmesini engelle
        e.Handled = true;
        if (_isSpacePressed) return;

        _isSpacePressed = true;
        // InkCanvas kendi imlecini kullandığından el işareti doğrudan ona verilir
        EditorInkCanvas.UseCustomCursor = true;
        EditorInkCanvas.Cursor = WpfCursors.Hand;
        EditorInkCanvas.EditingMode = InkCanvasEditingMode.None;
    }

    private void Window_KeyUp(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Space && _isSpacePressed)
        {
            e.Handled = true;
            EndPanMode();
        }
        // Alt + tekerle yakınlaştırdıktan sonra Alt'ı bırakmak pencere menüsünü açmasın
        else if (e.Key == Key.System && e.SystemKey is Key.LeftAlt or Key.RightAlt)
        {
            e.Handled = true;
        }
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        // Boşluk basılıyken pencere değişirse KeyUp gelmez; kaydırma modunda takılı kalmasın
        if (_isSpacePressed) EndPanMode();
    }

    private void EndPanMode()
    {
        _isSpacePressed = false;
        if (_isPanning)
        {
            _isPanning = false;
            EditorInkCanvas.ReleaseMouseCapture();
        }
        EditorInkCanvas.UseCustomCursor = false;
        EditorInkCanvas.Cursor = _currentTool == "Ocr" ? WpfCursors.Cross : null;
        if (_currentTool is "Pen" or "Marker")
            EditorInkCanvas.EditingMode = InkCanvasEditingMode.Ink;
    }

    private void ImageScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        // Alt + tekerlek yakınlaştırır/uzaklaştırır (Ctrl + tekerlek de çalışmaya devam eder)
        if ((Keyboard.Modifiers & (ModifierKeys.Alt | ModifierKeys.Control)) != 0)
        {
            e.Handled = true;
            double delta = e.Delta > 0 ? 0.15 : -0.15;
            ZoomAtCursor(_zoomFactor + delta, e);
        }
    }

    /// <summary>Yakınlaştırırken imlecin altındaki görsel noktası ekranda sabit kalır.</summary>
    private void ZoomAtCursor(double zoom, MouseWheelEventArgs e)
    {
        var contentPt = e.GetPosition(CanvasContainer);   // yakınlaştırmadan bağımsız yerel koordinat
        var viewportPt = e.GetPosition(ImageScrollViewer);

        SetZoom(zoom);
        ImageScrollViewer.UpdateLayout();

        var now = CanvasContainer.TranslatePoint(contentPt, ImageScrollViewer);
        ImageScrollViewer.ScrollToHorizontalOffset(ImageScrollViewer.HorizontalOffset + now.X - viewportPt.X);
        ImageScrollViewer.ScrollToVerticalOffset(ImageScrollViewer.VerticalOffset + now.Y - viewportPt.Y);
    }

    private void UpdateDrawingAttributes()
    {
        if (EditorInkCanvas is null) return;

        bool marker = _currentTool == "Marker";
        double size = marker ? _strokeThickness * 4 : _strokeThickness;
        EditorInkCanvas.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = _selectedColor,
            Width = marker ? size / 2 : size,
            Height = size,
            StylusTip = marker ? StylusTip.Rectangle : StylusTip.Ellipse,
            IsHighlighter = marker, // yarı saydam; alttaki yazı okunur kalır
            FitToCurve = true
        };
    }

    private void ToolRadio_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfRadioButton rb) return;

        CommitActiveText();
        if (_currentTool == "Ocr") EndOcrSelection();

        ApplyCropBtn.Visibility = (rb == ToolCropRadio) ? Visibility.Visible : Visibility.Collapsed;
        FontSizePanel.Visibility = (rb == ToolTextRadio) ? Visibility.Visible : Visibility.Collapsed;
        if (rb != ToolCropRadio)
        {
            CropSelectionBox.Visibility = Visibility.Collapsed;
            _cropRect = null;
        }
        if (rb != ToolMosaicRadio)
        {
            MosaicSelectionBox.Visibility = Visibility.Collapsed;
        }

        _currentTool = rb.Name["Tool".Length..^"Radio".Length];
        EditorInkCanvas.EditingMode = _currentTool is "Pen" or "Marker" ? InkCanvasEditingMode.Ink : InkCanvasEditingMode.None;
        UpdateDrawingAttributes();
    }

    private void Color_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string hex })
        {
            _selectedColor = (WpfColor)WpfColorConverter.ConvertFromString(hex);
            UpdateDrawingAttributes();
            if (_activeTextBox is not null)
            {
                _activeTextBox.Foreground = new SolidColorBrush(_selectedColor);
            }
        }
    }

    private void StrokeThickness_Changed(object sender, WpfSelectionChangedEventArgs e)
    {
        if (StrokeThicknessCombo?.SelectedItem is WpfComboBoxItem item &&
            double.TryParse(item.Tag?.ToString(), out double thick))
        {
            _strokeThickness = thick;
            UpdateDrawingAttributes();
        }
    }

    private void FontSize_Changed(object sender, WpfSelectionChangedEventArgs e)
    {
        if (FontSizeCombo?.SelectedItem is WpfComboBoxItem item &&
            double.TryParse(item.Tag?.ToString(), out double size))
        {
            _fontSize = size;
            if (_activeTextBox is not null) _activeTextBox.FontSize = size;
        }
    }

    private void UndoBtn_Click(object sender, RoutedEventArgs e)
    {
        CommitActiveText();
        if (_history.Count > 0)
        {
            var lastAction = _history[^1];
            _history.RemoveAt(_history.Count - 1);
            lastAction.Undo();
            _redo.Add(lastAction);
        }
    }

    private void RedoBtn_Click(object sender, RoutedEventArgs e)
    {
        CommitActiveText();
        if (_redo.Count > 0)
        {
            var action = _redo[^1];
            _redo.RemoveAt(_redo.Count - 1);
            action.Redo();
            _history.Add(action);
        }
    }

    private void EditorInkCanvas_MouseDown(object sender, WpfMouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;

        // Space basılıysa Pan başlat
        if (_isSpacePressed)
        {
            _isPanning = true;
            _panStartMousePoint = e.GetPosition(this);
            _panStartHScroll = ImageScrollViewer.HorizontalOffset;
            _panStartVScroll = ImageScrollViewer.VerticalOffset;
            EditorInkCanvas.CaptureMouse();
            return;
        }

        if (_currentTool is "Pen" or "Marker") return;

        _shapeStartPoint = e.GetPosition(EditorInkCanvas);

        if (_currentTool is "Crop" or "Ocr")
        {
            _isCropping = true;
            WpfCanvas.SetLeft(CropSelectionBox, _shapeStartPoint.X);
            WpfCanvas.SetTop(CropSelectionBox, _shapeStartPoint.Y);
            CropSelectionBox.Width = 0;
            CropSelectionBox.Height = 0;
            CropSelectionBox.Visibility = Visibility.Visible;
            EditorInkCanvas.CaptureMouse();
            return;
        }

        if (_currentTool == "Mosaic")
        {
            _isMosaicing = true;
            WpfCanvas.SetLeft(MosaicSelectionBox, _shapeStartPoint.X);
            WpfCanvas.SetTop(MosaicSelectionBox, _shapeStartPoint.Y);
            MosaicSelectionBox.Width = 0;
            MosaicSelectionBox.Height = 0;
            MosaicSelectionBox.Visibility = Visibility.Visible;
            EditorInkCanvas.CaptureMouse();
            return;
        }

        if (_currentTool == "Text")
        {
            if (_activeTextBox is not null)
            {
                CommitActiveText();
            }
            else
            {
                StartTextEntry(_shapeStartPoint);
            }
            return;
        }

        if (_currentTool == "Number")
        {
            AddNumber(_shapeStartPoint);
            return;
        }

        var pts = new StylusPointCollection { new StylusPoint(_shapeStartPoint.X, _shapeStartPoint.Y) };
        _currentShapeStroke = new Stroke(pts, new DrawingAttributes
        {
            Color = _selectedColor,
            Width = _strokeThickness,
            Height = _strokeThickness
        });

        EditorInkCanvas.Strokes.Add(_currentShapeStroke);
        Record(new StrokeUndoAction(_currentShapeStroke, EditorInkCanvas.Strokes));
        EditorInkCanvas.CaptureMouse();
    }

    private void EditorInkCanvas_MouseMove(object sender, WpfMouseEventArgs e)
    {
        if (_isPanning)
        {
            var cur = e.GetPosition(this);
            double dx = cur.X - _panStartMousePoint.X;
            double dy = cur.Y - _panStartMousePoint.Y;
            ImageScrollViewer.ScrollToHorizontalOffset(_panStartHScroll - dx);
            ImageScrollViewer.ScrollToVerticalOffset(_panStartVScroll - dy);
            return;
        }

        if (_isCropping)
        {
            var cur = e.GetPosition(EditorInkCanvas);
            double x = Math.Min(_shapeStartPoint.X, cur.X);
            double y = Math.Min(_shapeStartPoint.Y, cur.Y);
            double w = Math.Abs(cur.X - _shapeStartPoint.X);
            double h = Math.Abs(cur.Y - _shapeStartPoint.Y);

            WpfCanvas.SetLeft(CropSelectionBox, x);
            WpfCanvas.SetTop(CropSelectionBox, y);
            CropSelectionBox.Width = w;
            CropSelectionBox.Height = h;
            _cropRect = new Rect(x, y, w, h);
            return;
        }

        if (_isMosaicing)
        {
            var cur = e.GetPosition(EditorInkCanvas);
            double x = Math.Min(_shapeStartPoint.X, cur.X);
            double y = Math.Min(_shapeStartPoint.Y, cur.Y);
            double w = Math.Abs(cur.X - _shapeStartPoint.X);
            double h = Math.Abs(cur.Y - _shapeStartPoint.Y);

            WpfCanvas.SetLeft(MosaicSelectionBox, x);
            WpfCanvas.SetTop(MosaicSelectionBox, y);
            MosaicSelectionBox.Width = w;
            MosaicSelectionBox.Height = h;
            return;
        }

        if (_currentShapeStroke is null || e.LeftButton != MouseButtonState.Pressed) return;

        var currentPoint = e.GetPosition(EditorInkCanvas);
        var pts = new StylusPointCollection();

        if (_currentTool == "Rect")
        {
            double x1 = _shapeStartPoint.X;
            double y1 = _shapeStartPoint.Y;
            double x2 = currentPoint.X;
            double y2 = currentPoint.Y;

            pts.Add(new StylusPoint(x1, y1));
            pts.Add(new StylusPoint(x2, y1));
            pts.Add(new StylusPoint(x2, y2));
            pts.Add(new StylusPoint(x1, y2));
            pts.Add(new StylusPoint(x1, y1));
        }
        else if (_currentTool == "Line")
        {
            pts.Add(new StylusPoint(_shapeStartPoint.X, _shapeStartPoint.Y));
            pts.Add(new StylusPoint(currentPoint.X, currentPoint.Y));
        }
        else if (_currentTool == "Ellipse")
        {
            double cx = (_shapeStartPoint.X + currentPoint.X) / 2, cy = (_shapeStartPoint.Y + currentPoint.Y) / 2;
            double rx = Math.Abs(currentPoint.X - _shapeStartPoint.X) / 2, ry = Math.Abs(currentPoint.Y - _shapeStartPoint.Y) / 2;
            for (int i = 0; i <= 90; i++)
            {
                double a = i * Math.PI / 45;
                pts.Add(new StylusPoint(cx + rx * Math.Cos(a), cy + ry * Math.Sin(a)));
            }
        }
        else if (_currentTool == "Arrow")
        {
            pts.Add(new StylusPoint(_shapeStartPoint.X, _shapeStartPoint.Y));
            pts.Add(new StylusPoint(currentPoint.X, currentPoint.Y));

            double dx = currentPoint.X - _shapeStartPoint.X;
            double dy = currentPoint.Y - _shapeStartPoint.Y;
            double angle = Math.Atan2(dy, dx);
            double arrowLength = 16.0;

            double angle1 = angle + Math.PI * 0.85;
            double angle2 = angle - Math.PI * 0.85;

            pts.Add(new StylusPoint(currentPoint.X + arrowLength * Math.Cos(angle1), currentPoint.Y + arrowLength * Math.Sin(angle1)));
            pts.Add(new StylusPoint(currentPoint.X, currentPoint.Y));
            pts.Add(new StylusPoint(currentPoint.X + arrowLength * Math.Cos(angle2), currentPoint.Y + arrowLength * Math.Sin(angle2)));
        }

        _currentShapeStroke.StylusPoints = pts;
    }

    private void EditorInkCanvas_MouseUp(object sender, WpfMouseButtonEventArgs e)
    {
        if (_isPanning)
        {
            _isPanning = false;
            EditorInkCanvas.ReleaseMouseCapture();
            return;
        }

        if (_isCropping)
        {
            _isCropping = false;
            EditorInkCanvas.ReleaseMouseCapture();
            if (_currentTool == "Ocr") _ = RunOcrAsync(_cropRect);
            return;
        }

        if (_isMosaicing)
        {
            _isMosaicing = false;
            MosaicSelectionBox.Visibility = Visibility.Collapsed;
            EditorInkCanvas.ReleaseMouseCapture();

            var cur = e.GetPosition(EditorInkCanvas);
            double x = Math.Min(_shapeStartPoint.X, cur.X);
            double y = Math.Min(_shapeStartPoint.Y, cur.Y);
            double w = Math.Abs(cur.X - _shapeStartPoint.X);
            double h = Math.Abs(cur.Y - _shapeStartPoint.Y);

            if (w >= 6 && h >= 6)
            {
                ApplyMosaic(new Rect(x, y, w, h));
            }
            return;
        }

        if (_currentShapeStroke is not null)
        {
            _currentShapeStroke = null;
            EditorInkCanvas.ReleaseMouseCapture();
        }
    }

    // ══ Mozaikleme (Pixelate) ══
    private void ApplyMosaic(Rect rect)
    {
        double scaleX = BaseImage.ActualWidth > 0 ? (double)_originalBitmap.PixelWidth / BaseImage.ActualWidth : 1.0;
        double scaleY = BaseImage.ActualHeight > 0 ? (double)_originalBitmap.PixelHeight / BaseImage.ActualHeight : 1.0;

        int px = (int)Math.Max(0, rect.X * scaleX);
        int py = (int)Math.Max(0, rect.Y * scaleY);
        int pw = (int)Math.Min(_originalBitmap.PixelWidth - px, rect.Width * scaleX);
        int ph = (int)Math.Min(_originalBitmap.PixelHeight - py, rect.Height * scaleY);

        if (pw <= 0 || ph <= 0) return;

        try
        {
            var cropped = new CroppedBitmap(_originalBitmap, new Int32Rect(px, py, pw, ph));
            int pixelSize = Math.Max(8, (int)_strokeThickness * 3);

            int smallW = Math.Max(1, pw / pixelSize);
            int smallH = Math.Max(1, ph / pixelSize);

            var small = new TransformedBitmap(cropped, new ScaleTransform((double)smallW / pw, (double)smallH / ph));
            var scaledBack = new TransformedBitmap(small, new ScaleTransform((double)pw / smallW, (double)ph / smallH));

            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.NearestNeighbor);
                dc.DrawImage(scaledBack, new Rect(0, 0, pw, ph));
            }
            var rtb = new RenderTargetBitmap(pw, ph, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();

            var mosaicImg = new WpfImage
            {
                Source = rtb,
                Width = rect.Width,
                Height = rect.Height,
                Stretch = Stretch.Fill
            };
            WpfCanvas.SetLeft(mosaicImg, rect.X);
            WpfCanvas.SetTop(mosaicImg, rect.Y);

            MosaicCanvas.Children.Add(mosaicImg);

            var layer = new MosaicLayer(rtb, new Rect(px, py, pw, ph));
            _mosaicLayers.Add(layer);
            Record(new MosaicUndoAction(mosaicImg, MosaicCanvas, layer, _mosaicLayers));
        }
        catch { }
    }

    // ══ Numara dairesi ══
    private void AddNumber(WpfPoint center)
    {
        CommitActiveText();
        // Numara geçmişten sayılır: geri alınca azalır, kırpmadan sonra kaldığı yerden sürer
        int number = _history.OfType<TextUndoAction>().Count(a => a.IsNumber) + 1;
        double diameter = 16 + _strokeThickness * 3;
        var position = new WpfPoint(center.X - diameter / 2, center.Y - diameter / 2);
        var layer = new TextLayer(number.ToString(), position, _selectedColor, diameter, IsNumber: true);

        var badge = new Grid { Width = diameter, Height = diameter, IsHitTestVisible = false };
        badge.Children.Add(new System.Windows.Shapes.Ellipse { Fill = new SolidColorBrush(layer.Color) });
        badge.Children.Add(new WpfTextBlock
        {
            Text = layer.Text,
            Foreground = NumberBrush(layer.Color),
            FontFamily = new WpfFontFamily("Segoe UI"),
            FontWeight = FontWeights.Bold,
            FontSize = diameter * 0.55,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });
        WpfCanvas.SetLeft(badge, position.X);
        WpfCanvas.SetTop(badge, position.Y);
        TextCanvas.Children.Add(badge);
        _textLayers.Add(layer);
        Record(new TextUndoAction(badge, TextCanvas, layer, _textLayers));
    }

    // Açık renkli dairede rakam koyu yazılır
    private static System.Windows.Media.Brush NumberBrush(WpfColor c) =>
        c.R * 0.3 + c.G * 0.6 + c.B * 0.1 > 170 ? System.Windows.Media.Brushes.Black : System.Windows.Media.Brushes.White;

    // ══ Metin Kutusu (Text) ══
    private void StartTextEntry(WpfPoint pos)
    {
        _activeTextPosition = pos;
        double fontSize = _fontSize;

        _activeTextBox = new WpfTextBox
        {
            Background = new SolidColorBrush(WpfColor.FromArgb(180, 20, 20, 30)),
            Foreground = new SolidColorBrush(_selectedColor),
            BorderBrush = new SolidColorBrush(_selectedColor),
            BorderThickness = new Thickness(1.5),
            FontSize = fontSize,
            FontWeight = FontWeights.SemiBold,
            FontFamily = new WpfFontFamily("Segoe UI"),
            Padding = new Thickness(6, 4, 6, 4),
            AcceptsReturn = true,
            MinWidth = 120,
            MinHeight = 32
        };

        WpfCanvas.SetLeft(_activeTextBox, pos.X);
        WpfCanvas.SetTop(_activeTextBox, pos.Y);

        _activeTextBox.KeyDown += (s, e) =>
        {
            if (e.Key == Key.Enter && (Keyboard.Modifiers == ModifierKeys.Control || Keyboard.Modifiers == ModifierKeys.Shift))
            {
                e.Handled = true;
                CommitActiveText();
            }
            else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && !_activeTextBox.AcceptsReturn)
            {
                e.Handled = true;
                CommitActiveText();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CancelActiveText();
            }
        };

        TextCanvas.Children.Add(_activeTextBox);
        Dispatcher.BeginInvoke(() =>
        {
            _activeTextBox?.Focus();
            Keyboard.Focus(_activeTextBox);
        });
    }

    private void CommitActiveText()
    {
        if (_activeTextBox is null) return;

        string text = _activeTextBox.Text.Trim();
        var pos = _activeTextPosition;
        double fontSize = _activeTextBox.FontSize;
        var color = _selectedColor;

        TextCanvas.Children.Remove(_activeTextBox);
        _activeTextBox = null;

        if (string.IsNullOrEmpty(text)) return;

        var tb = new WpfTextBlock
        {
            Text = text,
            Foreground = new SolidColorBrush(color),
            FontSize = fontSize,
            FontWeight = FontWeights.SemiBold,
            FontFamily = new WpfFontFamily("Segoe UI"),
            TextWrapping = TextWrapping.Wrap,
            IsHitTestVisible = false
        };

        WpfCanvas.SetLeft(tb, pos.X);
        WpfCanvas.SetTop(tb, pos.Y);
        TextCanvas.Children.Add(tb);

        var layer = new TextLayer(text, pos, color, fontSize);
        _textLayers.Add(layer);
        Record(new TextUndoAction(tb, TextCanvas, layer, _textLayers));
    }

    private void CancelActiveText()
    {
        if (_activeTextBox is not null)
        {
            TextCanvas.Children.Remove(_activeTextBox);
            _activeTextBox = null;
        }
    }

    // ══ Kırpma (Crop) ══
    private void ApplyCropBtn_Click(object sender, RoutedEventArgs e)
    {
        CommitActiveText();

        if (!_cropRect.HasValue || _cropRect.Value.Width < 10 || _cropRect.Value.Height < 10)
        {
            AsiLiKo.Contracts.NotificationHub.ShowInfo("AsiLiKo", "Lütfen önce kırpmak istediğiniz alanı görsel üzerinde sürükleyerek seçin.");
            return;
        }

        // Geri alma için mevcut durumu sakla
        var oldBitmap = _originalBitmap;
        var oldDimensionText = DimensionText.Text;
        var oldStrokes = new StrokeCollection(EditorInkCanvas.Strokes);

        var oldMosaics = new List<(UIElement visual, MosaicLayer layer)>();
        for (int i = 0; i < MosaicCanvas.Children.Count && i < _mosaicLayers.Count; i++)
        {
            oldMosaics.Add((MosaicCanvas.Children[i], _mosaicLayers[i]));
        }

        var oldTexts = new List<(UIElement visual, TextLayer layer)>();
        for (int i = 0; i < TextCanvas.Children.Count && i < _textLayers.Count; i++)
        {
            oldTexts.Add((TextCanvas.Children[i], _textLayers[i]));
        }

        var fullBmp = RenderCompositeBitmap();

        double scaleX = BaseImage.ActualWidth > 0 ? (double)fullBmp.PixelWidth / BaseImage.ActualWidth : 1.0;
        double scaleY = BaseImage.ActualHeight > 0 ? (double)fullBmp.PixelHeight / BaseImage.ActualHeight : 1.0;

        int x = (int)Math.Max(0, _cropRect.Value.X * scaleX);
        int y = (int)Math.Max(0, _cropRect.Value.Y * scaleY);
        int w = (int)Math.Min(fullBmp.PixelWidth - x, _cropRect.Value.Width * scaleX);
        int h = (int)Math.Min(fullBmp.PixelHeight - y, _cropRect.Value.Height * scaleY);

        if (w <= 0 || h <= 0) return;

        var cropped = new CroppedBitmap(fullBmp, new Int32Rect(x, y, w, h));
        _originalBitmap = cropped;
        BaseImage.Source = cropped;

        // Katmanları temizle (çünkü kompozit olarak orijinal görsele işlendi)
        EditorInkCanvas.Strokes.Clear();
        MosaicCanvas.Children.Clear();
        TextCanvas.Children.Clear();
        _mosaicLayers.Clear();
        _textLayers.Clear();

        // Kırpma işlemini geri alma geçmişine ekle (geçmiş temizlenmez!)
        Record(new CropUndoAction(oldBitmap, oldDimensionText, cropped, $"Ölçü: {w} x {h} px", oldStrokes, oldMosaics, oldTexts, this));

        CropSelectionBox.Visibility = Visibility.Collapsed;
        _cropRect = null;

        DimensionText.Text = $"Ölçü: {w} x {h} px";
        ToolPenRadio.IsChecked = true;
        ToolRadio_Click(ToolPenRadio, new RoutedEventArgs());
        AutoFitImage();
    }

    private void RestoreCropState(
        BitmapSource previousBitmap,
        string previousDimensionText,
        StrokeCollection previousStrokes,
        List<(UIElement visual, MosaicLayer layer)> previousMosaics,
        List<(UIElement visual, TextLayer layer)> previousTexts)
    {
        _originalBitmap = previousBitmap;
        BaseImage.Source = previousBitmap;
        DimensionText.Text = previousDimensionText;

        EditorInkCanvas.Strokes.Clear();
        foreach (var s in previousStrokes)
        {
            EditorInkCanvas.Strokes.Add(s);
        }

        MosaicCanvas.Children.Clear();
        _mosaicLayers.Clear();
        foreach (var (visual, layer) in previousMosaics)
        {
            MosaicCanvas.Children.Add(visual);
            _mosaicLayers.Add(layer);
        }

        TextCanvas.Children.Clear();
        _textLayers.Clear();
        foreach (var (visual, layer) in previousTexts)
        {
            TextCanvas.Children.Add(visual);
            _textLayers.Add(layer);
        }

        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            AutoFitImage();
        });
    }

    // ══ Kompozit Görsel Render ══
    private RenderTargetBitmap RenderCompositeBitmap()
    {
        CommitActiveText();

        int width = _originalBitmap.PixelWidth;
        int height = _originalBitmap.PixelHeight;

        double scaleX = BaseImage.ActualWidth > 0 ? (double)width / BaseImage.ActualWidth : 1.0;
        double scaleY = BaseImage.ActualHeight > 0 ? (double)height / BaseImage.ActualHeight : 1.0;

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            // 1. Orijinal Görsel
            dc.DrawImage(_originalBitmap, new Rect(0, 0, width, height));

            // 2. Mozaik Katmanları
            foreach (var m in _mosaicLayers)
            {
                dc.DrawImage(m.Bitmap, m.DestinationRect);
            }

            // 3. Çizim Çizgileri ve Şekiller (Strokes)
            if (Math.Abs(scaleX - 1.0) > 0.01 || Math.Abs(scaleY - 1.0) > 0.01)
            {
                dc.PushTransform(new ScaleTransform(scaleX, scaleY));
                EditorInkCanvas.Strokes.Draw(dc);
                dc.Pop();
            }
            else
            {
                EditorInkCanvas.Strokes.Draw(dc);
            }

            // 4. Metin Katmanları
            foreach (var t in _textLayers)
            {
                var ft = new FormattedText(
                    t.Text,
                    CultureInfo.CurrentCulture,
                    WpfFlowDirection.LeftToRight,
                    new Typeface(new WpfFontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                    (t.IsNumber ? t.FontSize * 0.55 : t.FontSize) * scaleX,
                    t.IsNumber ? NumberBrush(t.Color) : new SolidColorBrush(t.Color),
                    1.0);
                var origin = new WpfPoint(t.Position.X * scaleX, t.Position.Y * scaleY);
                if (t.IsNumber)
                {
                    ft.SetFontWeight(FontWeights.Bold);
                    var center = new WpfPoint(origin.X + t.FontSize * scaleX / 2, origin.Y + t.FontSize * scaleY / 2);
                    dc.DrawEllipse(new SolidColorBrush(t.Color), null, center, t.FontSize * scaleX / 2, t.FontSize * scaleY / 2);
                    origin = new WpfPoint(center.X - ft.Width / 2, center.Y - ft.Height / 2);
                }
                dc.DrawText(ft, origin);
            }
        }

        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        return rtb;
    }

    // ══ Ekrana Sabitle (Pin to screen) ══
    private void PinToScreenBtn_Click(object sender, RoutedEventArgs e)
    {
        var finalBmp = RenderCompositeBitmap();
        var pinWin = new PinnedImageWindow(finalBmp);
        pinWin.Show();
    }

    private string? _toolBeforeOcr;

    /// <summary>OCR düğmesi alan seçimini başlatır; tekrar basmak iptal eder. Seçmeden tıklamak tüm görseli tarar.</summary>
    private void OcrBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_currentTool == "Ocr")
        {
            EndOcrSelection();
            return;
        }

        CommitActiveText();
        _toolBeforeOcr = _currentTool;
        _currentTool = "Ocr";
        _cropRect = null;
        ApplyCropBtn.Visibility = Visibility.Collapsed;
        EditorInkCanvas.EditingMode = System.Windows.Controls.InkCanvasEditingMode.None;
        EditorInkCanvas.Cursor = WpfCursors.Cross;
        OcrBtnText.Text = "Alan seçin (iptal: tekrar bas)";
    }

    private void EndOcrSelection()
    {
        CropSelectionBox.Visibility = Visibility.Collapsed;
        _cropRect = null;
        EditorInkCanvas.Cursor = null;
        OcrBtnText.Text = "Metin Oku (OCR)";
        _currentTool = _toolBeforeOcr ?? "Pen";
        if (_currentTool is "Pen" or "Marker") EditorInkCanvas.EditingMode = System.Windows.Controls.InkCanvasEditingMode.Ink;
    }

    private async Task RunOcrAsync(Rect? selection)
    {
        try
        {
            OcrBtn.IsEnabled = false;
            OcrBtnText.Text = "Taranıyor...";

            BitmapSource source = RenderCompositeBitmap();
            if (selection is { Width: >= 8, Height: >= 8 } r)
            {
                double sx = BaseImage.ActualWidth > 0 ? source.PixelWidth / BaseImage.ActualWidth : 1.0;
                double sy = BaseImage.ActualHeight > 0 ? source.PixelHeight / BaseImage.ActualHeight : 1.0;
                int x = (int)Math.Max(0, r.X * sx), y = (int)Math.Max(0, r.Y * sy);
                int w = (int)Math.Min(source.PixelWidth - x, r.Width * sx), h = (int)Math.Min(source.PixelHeight - y, r.Height * sy);
                if (w > 0 && h > 0) source = new CroppedBitmap(source, new Int32Rect(x, y, w, h));
            }

            string text = await OcrService.ExtractTextAsync(source);
            EndOcrSelection();

            if (string.IsNullOrWhiteSpace(text))
            {
                AsiLiKo.Contracts.NotificationHub.ShowInfo("AsiLiKo OCR", "Seçilen alanda okunabilir bir metin bulunamadı.");
            }
            else
            {
                var ocrWindow = new OcrResultWindow(text);
                ocrWindow.Owner = this;
                ocrWindow.ShowDialog();
            }
        }
        catch (Exception ex)
        {
            EndOcrSelection();
            AsiLiKo.Contracts.NotificationHub.ShowError("AsiLiKo OCR", $"Metin tanıma sırasında hata oluştu:\n{ex.Message}");
        }
        finally
        {
            OcrBtn.IsEnabled = true;
        }
    }

    private void CopyBtn_Click(object sender, RoutedEventArgs e)
    {
        var finalBmp = RenderCompositeBitmap();
        WpfClipboard.SetImage(finalBmp);
        AsiLiKo.Contracts.NotificationHub.ShowInfo("AsiLiKo", "Düzenlenen görsel panoya kopyalandı!");
    }

    private void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        var finalBmp = RenderCompositeBitmap();
        string targetPath = !string.IsNullOrEmpty(_originalFilePath)
            ? _originalFilePath
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), $"Ekran_Goruntusu_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png");

        SaveToFile(finalBmp, targetPath);
        AsiLiKo.Contracts.NotificationHub.ShowInfo("AsiLiKo", $"Görsel başarıyla kaydedildi:\n{targetPath}");
        Close();
    }

    private void SaveAsBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new WpfSaveFileDialog
        {
            Title = "Görseli Farklı Kaydet",
            Filter = "PNG Görüntüsü (*.png)|*.png|JPEG Görüntüsü (*.jpg)|*.jpg",
            FileName = $"Ekran_Goruntusu_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png"
        };

        if (dlg.ShowDialog() == true)
        {
            var finalBmp = RenderCompositeBitmap();
            SaveToFile(finalBmp, dlg.FileName);
            AsiLiKo.Contracts.NotificationHub.ShowInfo("AsiLiKo", $"Görsel kaydedildi:\n{dlg.FileName}");
        }
    }

    private static void SaveToFile(RenderTargetBitmap bmp, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }
}
