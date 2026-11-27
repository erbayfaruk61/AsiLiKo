using System.Windows;
using System.Windows.Controls;
using AsiLiKo.Module.Ring.Models;

namespace AsiLiKo.Module.Ring.Views;

public partial class RingSettingsControl : UserControl
{
    private readonly RingSettings _settings;
    private readonly Action? _onSettingsChanged;

    public RingSettingsControl(RingSettings settings, Action? onSettingsChanged = null)
    {
        _settings = settings;
        _onSettingsChanged = onSettingsChanged;
        InitializeComponent();
        LoadValues();
    }

    private void LoadValues()
    {
        EnableCheck.IsChecked = _settings.IsEnabled;
        SaveNextToOriginalCheck.IsChecked = _settings.SaveNextToOriginal;

        foreach (ComboBoxItem item in TriggerKeyCombo.Items)
        {
            if (string.Equals(item.Tag?.ToString(), _settings.TriggerKey, StringComparison.OrdinalIgnoreCase))
            {
                TriggerKeyCombo.SelectedItem = item;
                break;
            }
        }

        foreach (ComboBoxItem item in QualityCombo.Items)
        {
            if (int.TryParse(item.Tag?.ToString(), out int q) && q == _settings.Quality)
            {
                QualityCombo.SelectedItem = item;
                break;
            }
        }
    }

    private void EnableCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.IsEnabled = EnableCheck.IsChecked == true;
        _onSettingsChanged?.Invoke();
    }

    private void SaveNextToOriginalCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.SaveNextToOriginal = SaveNextToOriginalCheck.IsChecked == true;
        _onSettingsChanged?.Invoke();
    }

    private void TriggerKeyCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TriggerKeyCombo?.SelectedItem is ComboBoxItem item && item.Tag is string tag)
        {
            _settings.TriggerKey = tag;
            _onSettingsChanged?.Invoke();
        }
    }

    private void QualityCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (QualityCombo?.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int q))
        {
            _settings.Quality = q;
            _onSettingsChanged?.Invoke();
        }
    }
}
