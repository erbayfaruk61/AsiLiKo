using System.Windows;
using WpfUserControl = System.Windows.Controls.UserControl;
using System.Windows.Controls;
using AsiLiKo.Module.WindowManager.Constants;
using AsiLiKo.Module.WindowManager.Models;

namespace AsiLiKo.Module.WindowManager.Views;

public partial class WindowManagerSettingsControl : WpfUserControl
{
    private readonly WindowManagerSettings _settings;
    private readonly Action? _onSettingsChanged;

    public WindowManagerSettingsControl(WindowManagerSettings settings, Action? onSettingsChanged = null)
    {
        _settings = settings;
        _onSettingsChanged = onSettingsChanged;
        InitializeComponent();
        LoadValues();
    }

    private void LoadValues()
    {
        ResizeCheck.IsChecked = _settings.EnableResize;
        OpacityScrollCheck.IsChecked = _settings.EnableOpacityScroll;

        // Modifier Tuş Seçimi
        foreach (ComboBoxItem item in ModifierKeyCombo.Items)
        {
            if (item.Tag?.ToString() == _settings.ModifierKey.ToString())
            {
                ModifierKeyCombo.SelectedItem = item;
                break;
            }
        }

        // Orta Tık Aksiyonu
        foreach (ComboBoxItem item in MiddleClickCombo.Items)
        {
            if (item.Tag?.ToString() == _settings.MiddleClickAction.ToString())
            {
                MiddleClickCombo.SelectedItem = item;
                break;
            }
        }

        UpdateTips(_settings.ModifierKey);
    }

    private void UpdateTips(ModifierKeyChoice modifier)
    {
        string keyName = modifier switch
        {
            ModifierKeyChoice.Win => "Win",
            ModifierKeyChoice.Ctrl => "Ctrl",
            _ => "Alt"
        };

        if (TipResizeText is not null)
            TipResizeText.Text = $"• {keyName} + Sol Tık: En yakın köşeden çekerek boyutlandırın.";

        if (TipOpacityText is not null)
            TipOpacityText.Text = $"• {keyName} + Fare Tekerleği: Pencereyi saydamlaştırın veya normale döndürün.";

        if (TipMiddleClickText is not null)
            TipMiddleClickText.Text = $"• {keyName} + Orta Tık: Pencereyi tüm pencerelerin en üstüne kilitleyin.";
    }

    private void ModifierKeyCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ModifierKeyCombo.SelectedItem is ComboBoxItem item &&
            Enum.TryParse<ModifierKeyChoice>(item.Tag?.ToString(), out var choice))
        {
            _settings.ModifierKey = choice;
            UpdateTips(choice);
            _onSettingsChanged?.Invoke();
        }
    }

    private void ResizeCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.EnableResize = ResizeCheck.IsChecked == true;
        _onSettingsChanged?.Invoke();
    }

    private void OpacityScrollCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.EnableOpacityScroll = OpacityScrollCheck.IsChecked == true;
        _onSettingsChanged?.Invoke();
    }

    private void MiddleClickCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MiddleClickCombo.SelectedItem is ComboBoxItem item &&
            Enum.TryParse<MiddleClickAction>(item.Tag?.ToString(), out var action))
        {
            _settings.MiddleClickAction = action;
            _onSettingsChanged?.Invoke();
        }
    }
}
