using System.Windows;
using AsiLiKo.Core;

namespace AsiLiKo.UI.Setup;

public sealed class ModuleSelectionVm
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string Description { get; init; }
    public required string IconGlyph { get; init; }
    public bool IsEnabled { get; set; }
}

public partial class SetupWizardWindow : Window
{
    private readonly SettingsManager _settings;
    private readonly ModuleLoader _loader;
    private int _currentStep = 1;
    private const int TotalSteps = 3;

    public SetupWizardWindow(SettingsManager settings, ModuleLoader loader)
    {
        _settings = settings;
        _loader = loader;
        App.Log("SetupWizardWindow ctor başladı.");
        InitializeComponent();
        App.Log("SetupWizardWindow InitializeComponent bitti.");
        LoadModuleList();
        App.Log("SetupWizardWindow LoadModuleList bitti.");
    }

    private void LoadModuleList()
    {
        var vms = _loader.Modules.Values.Select(m => new ModuleSelectionVm
        {
            Id = m.Id,
            DisplayName = m.DisplayName,
            Description = m.Description,
            IconGlyph = m.IconGlyph,
            IsEnabled = _settings.Global.EnabledModuleIds.Contains(m.Id)
        }).ToList();
        ModuleSelectionList.ItemsSource = vms;
    }

    private void GoToStep(int step)
    {
        _currentStep = step;

        Step1Panel.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        Step2Panel.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        Step3Panel.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;

        (StepTitle.Text, StepSubtitle.Text) = step switch
        {
            1 => ("AsiLiKo'ya Hoş Geldiniz", "Modüler masaüstü araç setinizi yapılandıralım."),
            2 => ("Modülleri Seçin", "Kullanmak istediğiniz araçları aktifleştirin."),
            3 => ("Tercihler", "Son ayarları yapın, hepsi bu kadar!"),
            _ => (StepTitle.Text, StepSubtitle.Text)
        };

        Dot1.Fill = step >= 1 ? (System.Windows.Media.Brush)FindResource("BrushAccent") : (System.Windows.Media.Brush)FindResource("BrushBorder2");
        Dot2.Fill = step >= 2 ? (System.Windows.Media.Brush)FindResource("BrushAccent") : (System.Windows.Media.Brush)FindResource("BrushBorder2");
        Dot3.Fill = step >= 3 ? (System.Windows.Media.Brush)FindResource("BrushAccent") : (System.Windows.Media.Brush)FindResource("BrushBorder2");

        BackBtn.Visibility = step > 1 ? Visibility.Visible : Visibility.Collapsed;
        NextBtn.Content = step == TotalSteps ? "Tamamla ✓" : "İleri →";
    }

    private void NextBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_currentStep < TotalSteps) { GoToStep(_currentStep + 1); return; }

        _settings.Global.StartWithWindows = StartupCheck.IsChecked == true;
        _settings.Global.Theme = DarkThemeRadio.IsChecked == true ? "Dark"
                                : LightThemeRadio.IsChecked == true ? "Light"
                                : "System";
        _settings.Global.FirstRun = false;
        _settings.SetStartupEnabled(_settings.Global.StartWithWindows);
        _settings.Save();
        Close();
    }

    private void BackBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_currentStep > 1) GoToStep(_currentStep - 1);
    }

    private void ModuleCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.CheckBox { Tag: string id } cb) return;
        var list = _settings.Global.EnabledModuleIds;
        if (cb.IsChecked == true && !list.Contains(id)) list.Add(id);
        else if (cb.IsChecked == false) list.Remove(id);
    }

    private void ModuleCard_Toggle(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is System.Windows.Controls.Border { DataContext: ModuleSelectionVm vm })
        {
            vm.IsEnabled = !vm.IsEnabled;
            var list = _settings.Global.EnabledModuleIds;
            if (vm.IsEnabled && !list.Contains(vm.Id)) list.Add(vm.Id);
            else if (!vm.IsEnabled) list.Remove(vm.Id);
            LoadModuleList();
        }
    }
}
