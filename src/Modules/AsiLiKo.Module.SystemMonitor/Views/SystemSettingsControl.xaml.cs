using System.Windows;
using AsiLiKo.Module.SystemMonitor.Models;
using AsiLiKo.Module.SystemMonitor.Services;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace AsiLiKo.Module.SystemMonitor.Views;

public partial class SystemSettingsControl : WpfUserControl
{
    private readonly SystemMonitorSettings _settings;
    private readonly SystemMonitorService? _service;
    private readonly Action? _onSettingsChanged;

    public SystemSettingsControl(SystemMonitorSettings settings, SystemMonitorService? service, Action? onSettingsChanged = null)
    {
        _settings = settings;
        _service = service;
        _onSettingsChanged = onSettingsChanged;
        InitializeComponent();

        ShowWidgetCheck.IsChecked = _settings.ShowTaskbarWidget;
        ShowPingCheck.IsChecked = _settings.ShowPing;
        HighCpuNotifyCheck.IsChecked = _settings.NotifyHighCpu;

        if (_service is not null)
        {
            _service.MetricsUpdated += OnMetricsUpdated;
            UpdateUi(_service.Current);
        }
    }

    private void OnMetricsUpdated(SystemMetrics metrics)
    {
        Dispatcher.Invoke(() => UpdateUi(metrics));
    }

    private void UpdateUi(SystemMetrics m)
    {
        CpuText.Text = $"%{m.CpuUsagePercent}";
        CpuBar.Value = m.CpuUsagePercent;

        RamText.Text = $"%{m.RamUsagePercent}";
        RamBar.Value = m.RamUsagePercent;

        SwapText.Text = $"%{m.SwapUsagePercent}";
        SwapBar.Value = m.SwapUsagePercent;
    }

    private void SettingCheck_Changed(object sender, RoutedEventArgs e)
    {
        _settings.ShowTaskbarWidget = ShowWidgetCheck.IsChecked == true;
        _settings.ShowPing = ShowPingCheck.IsChecked == true;
        _settings.NotifyHighCpu = HighCpuNotifyCheck.IsChecked == true;
        _onSettingsChanged?.Invoke();
    }
}
