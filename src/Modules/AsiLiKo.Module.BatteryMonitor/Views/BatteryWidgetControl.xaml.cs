using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using AsiLiKo.Module.BatteryMonitor.Models;
using WpfColor      = System.Windows.Media.Color;
using WpfBrush      = System.Windows.Media.Brush;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfRectangle  = System.Windows.Shapes.Rectangle;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace AsiLiKo.Module.BatteryMonitor.Views;

/// <summary>
/// Ana panelde gösterilen kompakt pil widget'ı.
/// Sol tıklamada OpenFlyoutRequested event'i tetiklenir.
/// </summary>
public partial class BatteryWidgetControl : WpfUserControl
{
    public event Action? OpenFlyoutRequested;

    public BatteryWidgetControl()
    {
        InitializeComponent();
        MouseLeftButtonUp += (_, _) => OpenFlyoutRequested?.Invoke();
    }

    public void UpdateDevices(IReadOnlyList<BatteryDeviceInfo> devices)
    {
        var visible = devices.Where(d => d.IsConnected || d.Percent.HasValue).ToList();

        if (visible.Count == 0)
        {
            EmptyText.Visibility  = Visibility.Visible;
            DeviceList.Visibility = Visibility.Collapsed;
            DeviceCountText.Text  = "0 cihaz";
            return;
        }

        EmptyText.Visibility  = Visibility.Collapsed;
        DeviceList.Visibility = Visibility.Visible;
        DeviceCountText.Text  = $"{visible.Count} cihaz";

        DeviceList.Items.Clear();
        foreach (var device in visible.Take(5))
            DeviceList.Items.Add(BuildRow(device));
    }

    private static FrameworkElement BuildRow(BatteryDeviceInfo device)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });

        // İkon
        var icon = new TextBlock
        {
            Text              = device.KindGlyph,
            FontFamily        = new WpfFontFamily("Segoe MDL2 Assets"),
            FontSize          = 12,
            Foreground        = new SolidColorBrush(WpfColor.FromRgb(0x88, 0x99, 0xBB)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin            = new Thickness(0, 0, 7, 0)
        };
        Grid.SetColumn(icon, 0);

        // Ad
        var name = new TextBlock
        {
            Text              = device.Name,
            FontSize          = 11,
            Foreground        = new SolidColorBrush(WpfColor.FromRgb(0xC8, 0xD0, 0xE0)),
            TextTrimming      = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(name, 1);

        // Yüzde
        var pct = new TextBlock
        {
            Text              = device.DisplayPercentText,
            FontSize          = 11,
            FontWeight        = FontWeights.SemiBold,
            Foreground        = GetPercentColor(device),
            VerticalAlignment = VerticalAlignment.Center,
            Margin            = new Thickness(6, 0, 6, 0)
        };
        Grid.SetColumn(pct, 2);

        // Mini pil barı
        var barBorder = new Border
        {
            Width           = 34,
            Height          = 10,
            BorderBrush     = new SolidColorBrush(WpfColor.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius    = new CornerRadius(2),
            VerticalAlignment = VerticalAlignment.Center
        };
        var barGrid = new Grid();
        var fill = new WpfRectangle
        {
            Fill              = GetFillBrush(device),
            Width             = device.Percent.HasValue ? device.Percent.Value * 32.0 / 100.0 : 0,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            RadiusX           = 1,
            RadiusY           = 1
        };
        barGrid.Children.Add(fill);
        barBorder.Child = barGrid;
        Grid.SetColumn(barBorder, 3);

        grid.Children.Add(icon);
        grid.Children.Add(name);
        grid.Children.Add(pct);
        grid.Children.Add(barBorder);

        return grid;
    }

    private static SolidColorBrush GetPercentColor(BatteryDeviceInfo device)
    {
        if (!device.IsConnected)        return new SolidColorBrush(WpfColor.FromRgb(0x50, 0x50, 0x60));
        if (device.IsCharging)          return new SolidColorBrush(WpfColor.FromRgb(0x60, 0xD0, 0xFF));
        if (!device.Percent.HasValue)   return new SolidColorBrush(WpfColor.FromRgb(0xA0, 0xA0, 0xB0));
        return device.Percent.Value switch
        {
            <= 10 => new SolidColorBrush(WpfColor.FromRgb(0xFF, 0x45, 0x45)),
            <= 25 => new SolidColorBrush(WpfColor.FromRgb(0xFF, 0xAA, 0x00)),
            _     => new SolidColorBrush(WpfColor.FromRgb(0xE0, 0xE8, 0xFF))
        };
    }

    private static SolidColorBrush GetFillBrush(BatteryDeviceInfo device)
    {
        if (device.IsCharging) return new SolidColorBrush(WpfColor.FromRgb(0x60, 0xD0, 0xFF));
        if (!device.Percent.HasValue) return new SolidColorBrush(WpfColor.FromRgb(0x40, 0x40, 0x50));
        return device.Percent.Value switch
        {
            <= 10 => new SolidColorBrush(WpfColor.FromRgb(0xFF, 0x45, 0x45)),
            <= 25 => new SolidColorBrush(WpfColor.FromRgb(0xFF, 0xAA, 0x00)),
            _     => new SolidColorBrush(WpfColor.FromRgb(0x4C, 0xAF, 0x50))
        };
    }
}
