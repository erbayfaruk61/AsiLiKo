using System.Windows;
using WpfUserControl = System.Windows.Controls.UserControl;
using System.Windows.Controls;
using System.Windows.Threading;
using AsiLiKo.Module.WindowManager.Constants;
using AsiLiKo.Module.WindowManager.Models;
using AsiLiKo.Module.WindowManager.Services;

namespace AsiLiKo.Module.WindowManager.Views;

public partial class WindowManagerSettingsControl : WpfUserControl
{
    private readonly WindowManagerSettings _settings;
    private readonly Action? _onSettingsChanged;
    private bool _isLoading;
    private DispatcherTimer? _pickerTimer;
    private int _pickerSecondsLeft;
    private string _pickedProcess = string.Empty;
    private string _pickedWindowPattern = string.Empty;

    public WindowManagerSettingsControl(WindowManagerSettings settings, Action? onSettingsChanged = null)
    {
        _settings = settings;
        _onSettingsChanged = onSettingsChanged;
        InitializeComponent();
        LoadValues();
    }

    private void LoadValues()
    {
        _isLoading = true;
        ResizeCheck.IsChecked = _settings.EnableResize;
        OpacityScrollCheck.IsChecked = _settings.EnableOpacityScroll;
        ExcludedProcessesBox.Text = _settings.ExcludedProcesses;
        ExcludedWindowsBox.Text = _settings.ExcludedWindows;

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
        _isLoading = false;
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

    private void ExceptionsBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isLoading) return;
        _settings.ExcludedProcesses = ExcludedProcessesBox.Text.Trim();
        _settings.ExcludedWindows = ExcludedWindowsBox.Text.Trim();
        _onSettingsChanged?.Invoke();
    }

    private void PickWindowBtn_Click(object sender, RoutedEventArgs e)
    {
        _pickerTimer?.Stop();
        _pickerSecondsLeft = 3;
        PickWindowBtn.IsEnabled = false;
        PickWindowBtn.Content = $"Bekleniyor ({_pickerSecondsLeft}s)";
        PickerHintText.Text = "Hedef pencerenin üzerine fareyi getirin...";

        _pickerTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _pickerTimer.Tick += (_, _) =>
        {
            _pickerSecondsLeft--;
            if (_pickerSecondsLeft > 0)
            {
                PickWindowBtn.Content = $"Bekleniyor ({_pickerSecondsLeft}s)";
                return;
            }

            _pickerTimer.Stop();
            CaptureWindowUnderCursor();
            PickWindowBtn.Content = "Pencere Bul";
            PickWindowBtn.IsEnabled = true;
            PickerHintText.Text = "Butona basıp 3 sn içinde hedef pencerenin üzerine gelin";
        };
        _pickerTimer.Start();
    }

    private void CaptureWindowUnderCursor()
    {
        if (!NativeMethods.GetCursorPos(out var pt)) return;
        nint raw = NativeMethods.WindowFromPoint(pt);
        if (raw == nint.Zero) return;

        nint root = NativeMethods.GetAncestor(raw, NativeMethods.GaRoot);
        nint hwnd = root != nint.Zero ? root : raw;

        var (procExe, title, cls) = WindowHookService.GetWindowIdentity(hwnd);
        _pickedProcess = procExe;
        _pickedWindowPattern = string.IsNullOrWhiteSpace(cls) ? title : $"*|{cls}";

        PickedInfoBox.Text = $"{procExe}  —  {title}|{cls}";
        bool hasAny = !string.IsNullOrWhiteSpace(_pickedProcess) || !string.IsNullOrWhiteSpace(_pickedWindowPattern);
        PickedActionsPanel.Visibility = hasAny ? Visibility.Visible : Visibility.Collapsed;
        AddPickedProcessBtn.Visibility = !string.IsNullOrWhiteSpace(_pickedProcess) ? Visibility.Visible : Visibility.Collapsed;
        AddPickedWindowBtn.Visibility = !string.IsNullOrWhiteSpace(_pickedWindowPattern) ? Visibility.Visible : Visibility.Collapsed;

        // Bulunanı bildirimle sor; tıklanırsa (onay) ilgili istisna listesine ekle
        if (!string.IsNullOrWhiteSpace(procExe))
            AsiLiKo.Contracts.NotificationHub.ShowClickableInfo("İşlem bulundu",
                $"{procExe} — işlem istisnalarına eklemek için tıklayın.",
                () => Dispatcher.Invoke(() => AddPickedProcessBtn_Click(this, new RoutedEventArgs())), 8000);
        else if (!string.IsNullOrWhiteSpace(_pickedWindowPattern))
            AsiLiKo.Contracts.NotificationHub.ShowClickableInfo("Pencere bulundu",
                $"{_pickedWindowPattern} — pencere istisnalarına eklemek için tıklayın.",
                () => Dispatcher.Invoke(() => AddPickedWindowBtn_Click(this, new RoutedEventArgs())), 8000);
    }

    private void AddPickedProcessBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_pickedProcess)) return;
        ExcludedProcessesBox.Text = AppendUniqueCsv(ExcludedProcessesBox.Text, _pickedProcess);
    }

    private void AddPickedWindowBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_pickedWindowPattern)) return;
        ExcludedWindowsBox.Text = AppendUniqueCsv(ExcludedWindowsBox.Text, _pickedWindowPattern);
    }

    private static string AppendUniqueCsv(string existing, string entry)
    {
        var items = existing
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        if (!items.Any(i => i.Equals(entry, StringComparison.OrdinalIgnoreCase)))
            items.Add(entry);

        return string.Join(",", items);
    }
}
