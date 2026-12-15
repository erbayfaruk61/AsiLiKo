using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AsiLiKo.Contracts;
using AsiLiKo.Module.ColorPicker.Models;
using AsiLiKo.Module.ColorPicker.Services;
using WpfColor = System.Windows.Media.Color;

namespace AsiLiKo.Module.ColorPicker.Views;

public partial class ColorPickerSettingsControl : UserControl
{
    private readonly ColorPickerModule _module;
    private readonly ColorPickerSettings _settings;
    private readonly Action _save;
    private bool _loading = true;

    public ColorPickerSettingsControl(ColorPickerModule module, ColorPickerSettings settings, Action save)
    {
        _module = module;
        _settings = settings;
        _save = save;
        InitializeComponent();

        foreach (ComboBoxItem item in HotkeyCombo.Items)
            if (string.Equals(item.Tag as string, settings.Hotkey, StringComparison.OrdinalIgnoreCase))
                HotkeyCombo.SelectedItem = item;
        if (HotkeyCombo.SelectedItem is null) HotkeyCombo.SelectedIndex = 0;

        (settings.CopyFormat switch
        {
            "HEX_NOHASH" => FmtHexNoHash,
            "RGB" => FmtRgb,
            "HSL" => FmtHsl,
            _ => FmtHex
        }).IsChecked = true;

        UpdateHint();
        BuildHistory();
        _loading = false;

        _module.HistoryChanged += OnHistoryChanged;
        Unloaded += (_, _) => _module.HistoryChanged -= OnHistoryChanged;
    }

    private void OnHistoryChanged() => Dispatcher.Invoke(BuildHistory);

    private void UpdateHint()
    {
        string keys = (HotkeyCombo.SelectedItem as ComboBoxItem)?.Content as string ?? _settings.Hotkey;
        HotkeyHint.Text = $"{keys} ile ekranın herhangi bir yerinden renk alın. Renk panoya kopyalanır.";
    }

    private void BuildHistory()
    {
        HistoryPanel.Children.Clear();
        EmptyText.Visibility = _settings.History.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (string hex in _settings.History)
        {
            if (!ColorFormats.TryParseHex(hex, out WpfColor color)) continue;
            var chip = new Border
            {
                Width = 92, Height = 52, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 8, 8),
                Background = new SolidColorBrush(color), Cursor = Cursors.Hand,
                BorderBrush = (Brush)FindResource("BrushBorder2"), BorderThickness = new Thickness(1),
                ToolTip = $"{ColorFormats.Hex(color)}\n{ColorFormats.Rgb(color)}\n{ColorFormats.Hsl(color)}",
                Child = new TextBlock
                {
                    Text = hex, FontFamily = new FontFamily("Consolas"), FontSize = 12, FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(ColorFormats.Contrast(color)),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 0, 6)
                }
            };
            System.Windows.Automation.AutomationProperties.SetName(chip, $"{hex} rengini kopyala");
            chip.MouseLeftButtonUp += (_, _) =>
            {
                ColorPickerModule.CopyText(ColorFormats.Format(color, _settings.CopyFormat));
                if (chip.Child is TextBlock t)
                {
                    t.Text = "Kopyalandı";
                    var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
                    timer.Tick += (_, _) => { timer.Stop(); t.Text = hex; };
                    timer.Start();
                }
            };
            HistoryPanel.Children.Add(chip);
        }
    }

    private void Pick_Click(object sender, RoutedEventArgs e)
    {
        // Ayar penceresinin arkasındaki ekrandan seçilebilsin
        var window = Window.GetWindow(this);
        window?.Hide();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => { timer.Stop(); _module.StartPicking(); };
        timer.Start();
    }

    private void HotkeyCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || HotkeyCombo.SelectedItem is not ComboBoxItem { Tag: string tag }) return;
        _settings.Hotkey = tag;
        UpdateHint();
        _save();
    }

    private void Format_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag }) return;
        _settings.CopyFormat = tag;
        _save();
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        _settings.History.Clear();
        _save();
        BuildHistory();
    }
}
