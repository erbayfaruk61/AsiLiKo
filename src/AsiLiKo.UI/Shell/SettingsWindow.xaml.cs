using System.Windows;
using System.Windows.Controls;
using WpfCheckBox = System.Windows.Controls.CheckBox;
using AsiLiKo.Contracts;
using AsiLiKo.Core;

namespace AsiLiKo.UI.Shell;

public sealed class ModuleToggleVm
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string Description { get; init; }
    public required string IconGlyph { get; init; }
    public required bool IsEnabled { get; set; }
}

public partial class SettingsWindow : Window
{
    private readonly SettingsManager _settings;
    private readonly ModuleLoader _loader;

    public SettingsWindow(SettingsManager settings, ModuleLoader loader)
    {
        _settings = settings;
        _loader = loader;
        InitializeComponent();
        LoadSettings();
        LoadModuleTabs();
    }

    private void LoadSettings()
    {
        StartWithWindowsCheck.IsChecked = _settings.Global.StartWithWindows;

        var modules = _loader.Modules.Values.Select(m => new ModuleToggleVm
        {
            Id = m.Id,
            DisplayName = m.DisplayName,
            Description = m.Description,
            IconGlyph = m.IconGlyph,
            IsEnabled = _settings.Global.EnabledModuleIds.Contains(m.Id)
        }).ToList();

        ModuleToggleList.ItemsSource = modules;
    }

    private void LoadModuleTabs()
    {
        foreach (var module in _loader.Modules.Values)
        {
            var view = module.GetSettingsView();
            if (view is null) continue;

            var tab = new TabItem
            {
                Header = module.DisplayName,
                Content = new ScrollViewer
                {
                    Content = view,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Margin = new Thickness(0, 12, 0, 0)
                }
            };
            SettingsTabs.Items.Add(tab);
        }
    }

    public void SelectModuleTab(string moduleId)
    {
        if (_loader.Modules.TryGetValue(moduleId, out var mod))
        {
            foreach (TabItem tab in SettingsTabs.Items)
            {
                if (tab.Header?.ToString() == mod.DisplayName)
                {
                    SettingsTabs.SelectedItem = tab;
                    break;
                }
            }
        }
    }

    private void StartWithWindowsCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.Global.StartWithWindows = StartWithWindowsCheck.IsChecked == true;
        _settings.Save();
    }

    private async void ModuleToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfCheckBox cb && cb.DataContext is ModuleToggleVm vm)
        {
            if (cb.IsChecked == true)
            {
                if (!_settings.Global.EnabledModuleIds.Contains(vm.Id))
                    _settings.Global.EnabledModuleIds.Add(vm.Id);

                if (_loader.Modules.TryGetValue(vm.Id, out var mod))
                    await _loader.StartModuleAsync(mod);
            }
            else
            {
                _settings.Global.EnabledModuleIds.Remove(vm.Id);
                if (_loader.Modules.TryGetValue(vm.Id, out var mod))
                    await _loader.StopModuleAsync(mod);
            }
            _settings.Save();
        }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();
}
