using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using AsiLiKo.Module.BatteryMonitor.Models;
using AsiLiKo.Module.BatteryMonitor.Services;
using WpfColor      = System.Windows.Media.Color;
using WpfBrush      = System.Windows.Media.Brush;
using WpfBrushes    = System.Windows.Media.Brushes;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfRectangle  = System.Windows.Shapes.Rectangle;

namespace AsiLiKo.Module.BatteryMonitor.Views;

/// <summary>
/// Pil cihaz listesini ve ayarları gösterir.
/// Görev çubuğunun üzerinde konumlanır; sol tıkta açılır/kapanır.
/// </summary>
public partial class BatteryFlyoutWindow : Window
{
    private readonly BatteryMonitorSettings _settings;
    private readonly BatteryMonitorService  _monitor;
    private bool _isLoadingSettings;
    private bool _settingsPanelVisible;

    public BatteryFlyoutWindow(BatteryMonitorSettings settings, BatteryMonitorService monitor)
    {
        _settings = settings;
        _monitor  = monitor;

        // Bool → Visibility converter ekliyoruz
        Resources.Add("BoolToVis",    new BooleanToVisibilityConverter());
        Resources.Add("StringToVis",  new StringToVisibilityConverter());

        InitializeComponent();
        LoadSettings();
    }

    // ─── Açma / Kapama ────────────────────────────────────────────────────

    public void ToggleOpen()
    {
        if (IsVisible) { Hide(); return; }

        // Ekranın sağ altına, görev çubuğu üzerinde konumlan
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 12;
        Top  = workArea.Bottom - ActualHeight - 10;

        UpdateDevices(_monitor.CurrentDevices);
        Show();
        Activate();

        // Konumu ActualHeight henüz hesaplanmadıysa Loaded sonrası ayarla
        Loaded += (_, _) =>
        {
            Top = workArea.Bottom - ActualHeight - 10;
        };
    }

    // ─── Cihaz Güncelleme ─────────────────────────────────────────────────

    public void UpdateDevices(IReadOnlyList<BatteryDeviceInfo> devices)
    {
        var visible = _settings.ShowDisconnectedDevices
            ? devices
            : devices.Where(d => d.IsConnected).ToList();
        visible = visible.Where(d => !d.BatteryUnsupported).ToList();

        if (visible.Count == 0)
        {
            EmptyStateText.Visibility   = Visibility.Visible;
            DeviceCardsControl.Visibility = Visibility.Collapsed;
            SubtitleText.Text = "Bağlı cihaz yok";
            return;
        }

        EmptyStateText.Visibility    = Visibility.Collapsed;
        DeviceCardsControl.Visibility = Visibility.Visible;

        int connected = visible.Count(d => d.IsConnected);
        SubtitleText.Text = $"{connected} bağlı cihaz";

        DeviceCardsControl.Items.Clear();
        foreach (var device in visible)
            DeviceCardsControl.Items.Add(BuildCard(device));
    }

    // ─── Olay İşleyicileri ────────────────────────────────────────────────

    private void Window_Deactivated(object sender, EventArgs e) => Hide();

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        SubtitleText.Text = "Yenileniyor...";
        RefreshButton.IsEnabled = false;
        try   { await _monitor.RefreshNowAsync(); }
        finally { RefreshButton.IsEnabled = true; }
    }

    private void SettingsToggleButton_Click(object sender, RoutedEventArgs e)
    {
        _settingsPanelVisible = !_settingsPanelVisible;
        SettingsPanel.Visibility = _settingsPanelVisible ? Visibility.Visible : Visibility.Collapsed;
        DevicesPanel.Visibility  = _settingsPanelVisible ? Visibility.Collapsed : Visibility.Visible;
    }

    private void PollIntervalSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoadingSettings) return;
        int val = (int)e.NewValue;
        PollIntervalLabel.Text = $"Yenileme Sıklığı: {val} sn";
        _settings.PollIntervalSeconds = val;
        _monitor.RestartTimer();
    }

    private void LowThresholdSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoadingSettings) return;
        int val = (int)e.NewValue;
        LowThresholdLabel.Text = $"Düşük Pil Eşiği: %{val}";
        _settings.LowBatteryThreshold = val;
        UpdateDevices(_monitor.CurrentDevices);
    }

    private void SettingCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoadingSettings) return;
        _settings.EnableLowBatteryNotifications = NotificationsCheck.IsChecked == true;
        _settings.NotifyBatteryFull             = BatteryFullNotifyCheck.IsChecked == true;
        _settings.ShowDisconnectedDevices       = ShowDisconnectedCheck.IsChecked == true;
        _settings.RememberLastCharge            = RememberChargeCheck.IsChecked == true;
        UpdateDevices(_monitor.CurrentDevices);
    }

    private async void ReaderCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoadingSettings) return;
        var r = _settings.EnabledReaders;
        r.Bluetooth   = ReaderBluetoothCheck.IsChecked  == true;
        r.BleGatt     = ReaderBleGattCheck.IsChecked    == true;
        r.Logitech    = ReaderLogitechCheck.IsChecked   == true;
        r.Corsair     = ReaderCorsairCheck.IsChecked    == true;
        r.Razer       = ReaderRazerCheck.IsChecked      == true;
        r.SteelSeries = ReaderSteelSeriesCheck.IsChecked == true;
        r.HyperX      = ReaderHyperXCheck.IsChecked     == true;
        r.Xbox        = ReaderXboxCheck.IsChecked       == true;
        r.PlayStation = ReaderPlayStationCheck.IsChecked == true;
        await _monitor.RefreshNowAsync();
    }

    // ─── Ayar Yükleme ─────────────────────────────────────────────────────

    private void LoadSettings()
    {
        _isLoadingSettings = true;

        PollIntervalSlider.Value = _settings.PollIntervalSeconds;
        PollIntervalLabel.Text   = $"Yenileme Sıklığı: {_settings.PollIntervalSeconds} sn";

        LowThresholdSlider.Value = _settings.LowBatteryThreshold;
        LowThresholdLabel.Text   = $"Düşük Pil Eşiği: %{_settings.LowBatteryThreshold}";

        NotificationsCheck.IsChecked    = _settings.EnableLowBatteryNotifications;
        BatteryFullNotifyCheck.IsChecked = _settings.NotifyBatteryFull;
        ShowDisconnectedCheck.IsChecked  = _settings.ShowDisconnectedDevices;
        RememberChargeCheck.IsChecked    = _settings.RememberLastCharge;

        var r = _settings.EnabledReaders;
        ReaderBluetoothCheck.IsChecked   = r.Bluetooth;
        ReaderBleGattCheck.IsChecked     = r.BleGatt;
        ReaderLogitechCheck.IsChecked    = r.Logitech;
        ReaderCorsairCheck.IsChecked     = r.Corsair;
        ReaderRazerCheck.IsChecked       = r.Razer;
        ReaderSteelSeriesCheck.IsChecked = r.SteelSeries;
        ReaderHyperXCheck.IsChecked      = r.HyperX;
        ReaderXboxCheck.IsChecked        = r.Xbox;
        ReaderPlayStationCheck.IsChecked = r.PlayStation;

        _isLoadingSettings = false;
    }

    // ─── Kart Oluşturma (Code-behind ile dinamik) ─────────────────────────

    private static Border BuildCard(BatteryDeviceInfo device)
    {
        var card = new Border
        {
            Background      = new SolidColorBrush(WpfColor.FromArgb(0x12, 0xFF, 0xFF, 0xFF)),
            BorderBrush     = new SolidColorBrush(WpfColor.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius    = new CornerRadius(10),
            Padding         = new Thickness(12),
            Margin          = new Thickness(0, 0, 0, 8)
        };

        var stack = new StackPanel();

        // Üst satır
        var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var kindIcon = new TextBlock
        {
            Text           = device.KindGlyph,
            FontFamily     = new WpfFontFamily("Segoe MDL2 Assets"),
            FontSize       = 20,
            Foreground     = new SolidColorBrush(WpfColor.FromRgb(0x60, 0x80, 0xA0)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin         = new Thickness(0, 0, 10, 0)
        };
        Grid.SetColumn(kindIcon, 0);

        var nameStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        nameStack.Children.Add(new TextBlock
        {
            Text       = device.Name,
            FontSize   = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = WpfBrushes.White
        });
        nameStack.Children.Add(new TextBlock
        {
            Text       = device.StatusSummary,
            FontSize   = 10.5,
            Foreground = new SolidColorBrush(WpfColor.FromRgb(0x6A, 0x70, 0x80)),
            Margin     = new Thickness(0, 1, 0, 0)
        });
        Grid.SetColumn(nameStack, 1);

        if (device.IsCharging)
        {
            var chargingIcon = new TextBlock
            {
                Text       = "\uE945",
                FontFamily = new WpfFontFamily("Segoe MDL2 Assets"),
                FontSize   = 14,
                Foreground = new SolidColorBrush(WpfColor.FromRgb(0x60, 0xD0, 0xFF)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin     = new Thickness(0, 0, 6, 0)
            };
            Grid.SetColumn(chargingIcon, 2);
            headerGrid.Children.Add(chargingIcon);
        }

        var pctText = new TextBlock
        {
            Text       = device.DisplayPercentText,
            FontSize   = 20,
            FontWeight = FontWeights.Bold,
            Foreground = GetPercentBrush(device),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(pctText, 3);

        headerGrid.Children.Add(kindIcon);
        headerGrid.Children.Add(nameStack);
        headerGrid.Children.Add(pctText);

        // Pil bar
        var barBack = new Border { Height = 6, CornerRadius = new CornerRadius(3) };
        barBack.Background = new SolidColorBrush(WpfColor.FromArgb(0x20, 0xFF, 0xFF, 0xFF));
        var barGrid = new Grid();
        double barWidth = device.Percent.HasValue ? device.Percent.Value * 368.0 / 100.0 : 0;
        var barFill = new WpfRectangle
        {
            Fill              = GetFillBrush(device),
            Width             = barWidth,
            Height            = 6,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            RadiusX           = 3,
            RadiusY           = 3
        };
        barGrid.Children.Add(barFill);
        barBack.Child = barGrid;

        // Alt bilgi
        var footerGrid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var viaText = new TextBlock
        {
            Text       = device.ConnectionVia,
            FontSize   = 10,
            Foreground = new SolidColorBrush(WpfColor.FromRgb(0x40, 0x48, 0x58))
        };
        var timeText = new TextBlock
        {
            Text       = device.LastUpdated.ToString("HH:mm"),
            FontSize   = 10,
            Foreground = new SolidColorBrush(WpfColor.FromRgb(0x30, 0x38, 0x48))
        };
        Grid.SetColumn(timeText, 1);
        footerGrid.Children.Add(viaText);
        footerGrid.Children.Add(timeText);

        stack.Children.Add(headerGrid);
        stack.Children.Add(barBack);
        stack.Children.Add(footerGrid);

        // Alt pil (kulaklık, TWS)
        if (!string.IsNullOrEmpty(device.SubBatteriesText))
        {
            stack.Children.Add(new TextBlock
            {
                Text       = device.SubBatteriesText,
                FontSize   = 10.5,
                Foreground = new SolidColorBrush(WpfColor.FromRgb(0x6A, 0x70, 0x80)),
                Margin     = new Thickness(0, 4, 0, 0)
            });
        }

        card.Child = stack;
        return card;
    }

    private static SolidColorBrush GetPercentBrush(BatteryDeviceInfo d)
    {
        if (!d.IsConnected)      return new SolidColorBrush(WpfColor.FromRgb(0x40, 0x48, 0x58));
        if (d.IsCharging)        return new SolidColorBrush(WpfColor.FromRgb(0x60, 0xD0, 0xFF));
        if (!d.Percent.HasValue) return new SolidColorBrush(WpfColor.FromRgb(0x80, 0x88, 0x98));
        return d.Percent.Value switch
        {
            <= 10 => new SolidColorBrush(WpfColor.FromRgb(0xFF, 0x45, 0x45)),
            <= 25 => new SolidColorBrush(WpfColor.FromRgb(0xFF, 0xAA, 0x00)),
            _     => WpfBrushes.White
        };
    }

    private static SolidColorBrush GetFillBrush(BatteryDeviceInfo d)
    {
        if (d.IsCharging)        return new SolidColorBrush(WpfColor.FromRgb(0x60, 0xD0, 0xFF));
        if (!d.Percent.HasValue) return new SolidColorBrush(WpfColor.FromRgb(0x30, 0x38, 0x48));
        return d.Percent.Value switch
        {
            <= 10 => new SolidColorBrush(WpfColor.FromRgb(0xFF, 0x45, 0x45)),
            <= 25 => new SolidColorBrush(WpfColor.FromRgb(0xFF, 0xAA, 0x00)),
            _     => new SolidColorBrush(WpfColor.FromRgb(0x4C, 0xAF, 0x50))
        };
    }
}

/// <summary>
/// Boş string → Collapsed, dolu string → Visible converter.
/// </summary>
public sealed class StringToVisibilityConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => value is string s && !string.IsNullOrEmpty(s) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => throw new NotSupportedException();
}
