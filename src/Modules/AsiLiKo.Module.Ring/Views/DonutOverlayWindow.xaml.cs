using System.IO;
using System.Runtime.InteropServices;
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

    // UIPI (Yönetici hakları filtresi)
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ChangeWindowMessageFilterEx(
        nint hWnd,
        uint message,
        uint action,
        ref CHANGEFILTERSTRUCT pChangeFilterStruct);

    [StructLayout(LayoutKind.Sequential)]
    private struct CHANGEFILTERSTRUCT
    {
        public uint cbSize;
        public uint extStatus;
    }

    private const uint WM_DROPFILES      = 0x0233;
    private const uint WM_COPYDATA       = 0x004A;
    private const uint WM_COPYGLOBALDATA = 0x0049;
    private const uint MSGFLT_ALLOW      = 1;

    public DonutOverlayWindow(RingSettings settings, INotificationService? notifier = null)
    {
        _settings = settings;
        _notifier = notifier;
        InitializeComponent();
        Loaded += DonutOverlayWindow_Loaded;
    }

    private void DonutOverlayWindow_Loaded(object sender, RoutedEventArgs e)
    {
        nint hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == nint.Zero) return;

        var filter = new CHANGEFILTERSTRUCT { cbSize = (uint)Marshal.SizeOf<CHANGEFILTERSTRUCT>() };
        ChangeWindowMessageFilterEx(hwnd, WM_DROPFILES, MSGFLT_ALLOW, ref filter);
        ChangeWindowMessageFilterEx(hwnd, WM_COPYDATA, MSGFLT_ALLOW, ref filter);
        ChangeWindowMessageFilterEx(hwnd, WM_COPYGLOBALDATA, MSGFLT_ALLOW, ref filter);
    }

    public void ShowAtCursor(Point screenPoint)
    {
        var source = PresentationSource.FromVisual(this);
        double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        // Fiziksel pikseli WPF birimine dönüştür
        double logicalX = screenPoint.X / dpiX;
        double logicalY = screenPoint.Y / dpiY;

        Left = logicalX - (Width / 2);
        Top = logicalY - (Height / 2);
        Show();
        Activate();
    }

    private void Window_DragEnter(object sender, DragEventArgs e)
    {
        HandleDrag(e);
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        HandleDrag(e);
    }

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

    private void Window_DragLeave(object sender, DragEventArgs e)
    {
        ResetHighlight();
    }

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

    private async void Window_Drop(object sender, DragEventArgs e)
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
