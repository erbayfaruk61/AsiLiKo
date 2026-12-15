using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Key = System.Windows.Input.Key;
using ModifierKeys = System.Windows.Input.ModifierKeys;
using AsiLiKo.Contracts;
using AsiLiKo.Module.Ring.Models;
using AsiLiKo.Module.Ring.Services;

namespace AsiLiKo.Module.Ring.Views;

/// <summary>Bir PDF'ten sayfa aralığı seçip yeni PDF veya görsel olarak kaydeder.</summary>
public partial class PdfPagePickerWindow : Window
{
    private readonly string _pdfPath;
    private readonly RingSettings _settings;
    private readonly INotificationService? _notifier;
    private readonly int _pageCount;
    private List<int>? _pages;

    public PdfPagePickerWindow(string pdfPath, RingSettings settings, INotificationService? notifier)
    {
        _pdfPath = pdfPath;
        _settings = settings;
        _notifier = notifier;
        InitializeComponent();

        _pageCount = PdfConvertService.GetPageCount(pdfPath);
        FileText.Text = $"{Path.GetFileName(pdfPath)} · {_pageCount} sayfa";
        RangeBox.Text = _pageCount > 1 ? $"1-{_pageCount}" : "1";
        Loaded += (_, _) =>
        {
            RangeBox.Focus();
            RangeBox.SelectAll();
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Validate();
    }

    private void RangeBox_TextChanged(object sender, TextChangedEventArgs e) => Validate();

    private void Validate()
    {
        if (ResultText is null) return;
        _pages = PdfConvertService.ParsePageRange(RangeBox.Text, _pageCount);
        OkButton.IsEnabled = _pages is not null;
        if (_pages is null)
        {
            ResultText.Text = string.IsNullOrWhiteSpace(RangeBox.Text)
                ? "Sayfa numarası yazın."
                : $"Geçersiz aralık. Sayfalar 1 ile {_pageCount} arasında olmalı.";
            ResultText.Foreground = (System.Windows.Media.Brush)FindResource("BrushWarning");
        }
        else
        {
            ResultText.Text = _pages.Count == 1 ? "1 sayfa seçildi." : $"{_pages.Count} sayfa seçildi.";
            ResultText.Foreground = (System.Windows.Media.Brush)FindResource("BrushText1");
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private async void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (_pages is null) return;
        var pages = _pages;
        string? targetDir = !_settings.SaveNextToOriginal && Directory.Exists(_settings.CustomSaveDirectory)
            ? _settings.CustomSaveDirectory
            : null;

        OkButton.IsEnabled = false;
        Cursor = Cursors.Wait;
        try
        {
            List<string> outputs;
            if (AsPdfRadio.IsChecked == true)
            {
                outputs = [await Task.Run(() => new PdfConvertService().ExtractPages(_pdfPath, pages, targetDir))];
            }
            else
            {
                string format = AsPngRadio.IsChecked == true ? "PNG" : "JPG";
                outputs = await new PdfRenderService().ExportImagesAsync(_pdfPath, format, _settings.PdfDpi, _settings.Quality, targetDir, pages);
            }

            string first = outputs[0];
            _notifier?.ShowClickableInfo("AsiLiKo Ring",
                Directory.Exists(first)
                    ? $"{pages.Count} sayfa {Path.GetFileName(first)} klasörüne kaydedildi. Açmak için tıklayın."
                    : $"{Path.GetFileName(first)} hazır. Göstermek için tıklayın.",
                () => DonutOverlayWindow.OpenInExplorer(first));
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Sayfa al", MessageBoxButton.OK, MessageBoxImage.Warning);
            OkButton.IsEnabled = true;
        }
        finally
        {
            Cursor = null;
        }
    }
}
