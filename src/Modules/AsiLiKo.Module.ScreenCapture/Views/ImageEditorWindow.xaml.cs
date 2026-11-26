using System.IO;
using System.Windows;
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

namespace AsiLiKo.Module.ScreenCapture.Views;

public partial class ImageEditorWindow : Window
{
    private BitmapSource _originalBitmap;
    private readonly string? _originalFilePath;
    private WpfColor _selectedColor = WpfColor.FromRgb(0xEF, 0x44, 0x44); // Kırmızı varsayılan
    private double _strokeThickness = 4.0;
    private string _currentTool = "Pen";

    private WpfPoint _shapeStartPoint;
    private Stroke? _currentShapeStroke;

    private double _zoomFactor = 1.0;
    private const double MinZoom = 0.20;
    private const double MaxZoom = 3.0;

    // Space Pan değişkenleri
    private bool _isSpacePressed;
    private bool _isPanning;
    private WpfPoint _panStartMousePoint;
    private double _panStartHScroll;
    private double _panStartVScroll;

    // Kırpma (Crop) değişkenleri
    private bool _isCropping;
    private Rect? _cropRect;

    public ImageEditorWindow(BitmapSource imageSource, string? filePath = null)
    {
        _originalBitmap = imageSource;
        _originalFilePath = filePath;
        InitializeComponent();

        BaseImage.Source = imageSource;
        DimensionText.Text = $"Ölçü: {imageSource.PixelWidth} x {imageSource.PixelHeight} px";
        PathText.Text = !string.IsNullOrEmpty(filePath) ? filePath : "Geçici Görüntü (Kaydedilmedi)";

        UpdateDrawingAttributes();
        Loaded += (_, _) => AutoFitImage();
    }

    private void AutoFitImage()
    {
        if (ImageScrollViewer.ActualWidth <= 40 || ImageScrollViewer.ActualHeight <= 40) return;

        double availableWidth = ImageScrollViewer.ActualWidth - 60;
        double availableHeight = ImageScrollViewer.ActualHeight - 60;

        double scaleX = availableWidth / _originalBitmap.PixelWidth;
        double scaleY = availableHeight / _originalBitmap.PixelHeight;
        double fitScale = Math.Min(scaleX, scaleY);

        // Eğer görsel pencereden büyükse veya sığdırılması gerekiyorsa ölçekle, max 1.0
        SetZoom(fitScale < 1.0 ? fitScale : 1.0);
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
        if (CanvasScaleTransform is null) return;
        double zoom = e.NewValue / 100.0;
        if (Math.Abs(_zoomFactor - zoom) > 0.01)
        {
            SetZoom(zoom);
        }
    }

    private void ZoomInBtn_Click(object sender, RoutedEventArgs e)
    {
        SetZoom(_zoomFactor + 0.15);
    }

    private void ZoomOutBtn_Click(object sender, RoutedEventArgs e)
    {
        SetZoom(_zoomFactor - 0.15);
    }

    private void ZoomFitBtn_Click(object sender, RoutedEventArgs e)
    {
        AutoFitImage();
    }

    private void Window_KeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Space && !_isSpacePressed)
        {
            _isSpacePressed = true;
            Cursor = WpfCursors.Hand;
            EditorInkCanvas.EditingMode = System.Windows.Controls.InkCanvasEditingMode.None;
        }
    }

    private void Window_KeyUp(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Space)
        {
            _isSpacePressed = false;
            _isPanning = false;
            Cursor = WpfCursors.Arrow;
            if (_currentTool == "Pen")
                EditorInkCanvas.EditingMode = System.Windows.Controls.InkCanvasEditingMode.Ink;
        }
    }

    private void ImageScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            double delta = e.Delta > 0 ? 0.15 : -0.15;
            SetZoom(_zoomFactor + delta);
        }
    }

    private void UpdateDrawingAttributes()
    {
        if (EditorInkCanvas is null) return;

        EditorInkCanvas.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = _selectedColor,
            Width = _strokeThickness,
            Height = _strokeThickness,
            FitToCurve = true
        };
    }

    private void ToolRadio_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfRadioButton rb)
        {
            ApplyCropBtn.Visibility = (rb == ToolCropRadio) ? Visibility.Visible : Visibility.Collapsed;
            if (rb != ToolCropRadio)
            {
                CropSelectionBox.Visibility = Visibility.Collapsed;
                _cropRect = null;
            }

            if (rb == ToolPenRadio)
            {
                _currentTool = "Pen";
                EditorInkCanvas.EditingMode = System.Windows.Controls.InkCanvasEditingMode.Ink;
            }
            else if (rb == ToolRectRadio)
            {
                _currentTool = "Rect";
                EditorInkCanvas.EditingMode = System.Windows.Controls.InkCanvasEditingMode.None;
            }
            else if (rb == ToolArrowRadio)
            {
                _currentTool = "Arrow";
                EditorInkCanvas.EditingMode = System.Windows.Controls.InkCanvasEditingMode.None;
            }
            else if (rb == ToolCropRadio)
            {
                _currentTool = "Crop";
                EditorInkCanvas.EditingMode = System.Windows.Controls.InkCanvasEditingMode.None;
            }
        }
    }

    private void ColorBorder_MouseLeftButtonUp(object sender, WpfMouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string hex)
        {
            try
            {
                _selectedColor = (WpfColor)WpfColorConverter.ConvertFromString(hex);
                UpdateDrawingAttributes();
            }
            catch { }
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

    private void UndoBtn_Click(object sender, RoutedEventArgs e)
    {
        if (EditorInkCanvas.Strokes.Count > 0)
        {
            EditorInkCanvas.Strokes.RemoveAt(EditorInkCanvas.Strokes.Count - 1);
        }
    }

    private void EditorInkCanvas_MouseDown(object sender, WpfMouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;

        // Space basılıysa Pan (Kaydırma) başlat
        if (_isSpacePressed)
        {
            _isPanning = true;
            _panStartMousePoint = e.GetPosition(this);
            _panStartHScroll = ImageScrollViewer.HorizontalOffset;
            _panStartVScroll = ImageScrollViewer.VerticalOffset;
            EditorInkCanvas.CaptureMouse();
            return;
        }

        if (_currentTool == "Pen") return;

        _shapeStartPoint = e.GetPosition(EditorInkCanvas);

        if (_currentTool == "Crop")
        {
            _isCropping = true;
            System.Windows.Controls.Canvas.SetLeft(CropSelectionBox, _shapeStartPoint.X);
            System.Windows.Controls.Canvas.SetTop(CropSelectionBox, _shapeStartPoint.Y);
            CropSelectionBox.Width = 0;
            CropSelectionBox.Height = 0;
            CropSelectionBox.Visibility = Visibility.Visible;
            EditorInkCanvas.CaptureMouse();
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

            System.Windows.Controls.Canvas.SetLeft(CropSelectionBox, x);
            System.Windows.Controls.Canvas.SetTop(CropSelectionBox, y);
            CropSelectionBox.Width = w;
            CropSelectionBox.Height = h;
            _cropRect = new Rect(x, y, w, h);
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
        else if (_currentTool == "Arrow")
        {
            pts.Add(new StylusPoint(_shapeStartPoint.X, _shapeStartPoint.Y));
            pts.Add(new StylusPoint(currentPoint.X, currentPoint.Y));

            // Ok ucu çizgileri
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
            return;
        }

        if (_currentShapeStroke is not null)
        {
            _currentShapeStroke = null;
            EditorInkCanvas.ReleaseMouseCapture();
        }
    }

    private void ApplyCropBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!_cropRect.HasValue || _cropRect.Value.Width < 10 || _cropRect.Value.Height < 10)
        {
            WpfMessageBox.Show("Lütfen önce kırpmak istediğiniz alanı görsel üzerinde sürükleyerek seçin.", "AsiLiKo", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // Önce mevcut çizimlerle birleşik görseli al
        var fullBmp = RenderCompositeBitmap();

        int x = (int)Math.Max(0, _cropRect.Value.X);
        int y = (int)Math.Max(0, _cropRect.Value.Y);
        int w = (int)Math.Min(fullBmp.PixelWidth - x, _cropRect.Value.Width);
        int h = (int)Math.Min(fullBmp.PixelHeight - y, _cropRect.Value.Height);

        if (w <= 0 || h <= 0) return;

        var cropped = new CroppedBitmap(fullBmp, new Int32Rect(x, y, w, h));
        _originalBitmap = cropped;
        BaseImage.Source = cropped;

        // Çizimleri ve kırpma kutusunu sıfırla
        EditorInkCanvas.Strokes.Clear();
        CropSelectionBox.Visibility = Visibility.Collapsed;
        _cropRect = null;

        DimensionText.Text = $"Ölçü: {w} x {h} px";
        ToolPenRadio.IsChecked = true;
        ToolRadio_Click(ToolPenRadio, new RoutedEventArgs());
        AutoFitImage();
    }

    private RenderTargetBitmap RenderCompositeBitmap()
    {
        int width = _originalBitmap.PixelWidth;
        int height = _originalBitmap.PixelHeight;

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawImage(_originalBitmap, new Rect(0, 0, width, height));
            EditorInkCanvas.Strokes.Draw(dc);
        }

        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        return rtb;
    }

    private void CopyBtn_Click(object sender, RoutedEventArgs e)
    {
        var finalBmp = RenderCompositeBitmap();
        WpfClipboard.SetImage(finalBmp);
        WpfMessageBox.Show("Düzenlenen görsel panoya kopyalandı!", "AsiLiKo", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        var finalBmp = RenderCompositeBitmap();
        string targetPath = !string.IsNullOrEmpty(_originalFilePath)
            ? _originalFilePath
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), $"Ekran_Goruntusu_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png");

        SaveToFile(finalBmp, targetPath);
        WpfMessageBox.Show($"Görsel başarıyla kaydedildi:\n{targetPath}", "AsiLiKo", MessageBoxButton.OK, MessageBoxImage.Information);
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
            WpfMessageBox.Show($"Görsel kaydedildi:\n{dlg.FileName}", "AsiLiKo", MessageBoxButton.OK, MessageBoxImage.Information);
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
