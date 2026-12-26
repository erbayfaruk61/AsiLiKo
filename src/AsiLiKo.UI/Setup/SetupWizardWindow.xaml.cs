using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using AsiLiKo.Core;
using AsiLiKo.UI.Services;

namespace AsiLiKo.UI.Setup;

public sealed class ModuleSelectionVm : INotifyPropertyChanged
{
    private bool _isEnabled;

    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string Description { get; init; }
    public required string LongDescription { get; init; }
    public required IReadOnlyList<string> Highlights { get; init; }
    public required string IconGlyph { get; init; }
    public required System.Windows.Media.Brush IconBrush { get; init; }
    public required System.Windows.Media.Brush IconBgBrush { get; init; }

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value) return;
            _isEnabled = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>
/// İlk çalıştırma sihirbazı: uygulamayı tanıtır, her modülün ne işe yaradığını
/// açıklayarak seçtirir ve temel tercihleri alır. Seçim tamamlanana kadar modüller çalışmaz.
/// </summary>
public partial class SetupWizardWindow : Window
{
    private readonly SettingsManager _settings;
    private readonly ModuleLoader _loader;
    private readonly UpdateService _update;
    private List<ModuleSelectionVm> _modules = [];
    private int _currentStep = 1;

    /// <summary>Kullanıcı "Kurulumu Tamamla" ile bitirdi mi? (Pencere X ile kapatılırsa false)</summary>
    public bool Completed { get; private set; }
    private const int TotalSteps = 4;

    public SetupWizardWindow(SettingsManager settings, ModuleLoader loader, UpdateService update)
    {
        _settings = settings;
        _loader = loader;
        _update = update;
        InitializeComponent();

        VersionText.Text = $"Sürüm {_update.GetCurrentVersion()}";
        StartupCheck.IsChecked = _settings.Global.FirstRun || _settings.Global.StartWithWindows;
        StartMinimizedCheck.IsChecked = _settings.Global.StartMinimized;
        LoadModuleList();
        GoToStep(1);
    }

    private void LoadModuleList()
    {
        _modules = _loader.Modules.Values.Select(m => new ModuleSelectionVm
        {
            Id = m.Id,
            DisplayName = m.DisplayName,
            Description = m.Description,
            LongDescription = m.LongDescription,
            Highlights = m.Highlights,
            IconGlyph = m.IconGlyph,
            IconBrush = AsiLiKo.UI.Shell.ModuleVisuals.IconBrush(m),
            IconBgBrush = AsiLiKo.UI.Shell.ModuleVisuals.BackgroundBrush(m),
            IsEnabled = _settings.Global.EnabledModuleIds.Contains(m.Id)
        }).ToList();

        ModuleSelectionList.ItemsSource = _modules;
        IntroPoints.ItemsSource = _modules
            .Select(m => $"{m.DisplayName}: {m.Description}")
            .ToList();
    }

    private void GoToStep(int step)
    {
        _currentStep = step;

        Step1Panel.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        Step2Panel.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        ToolsPanel.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
        Step3Panel.Visibility = step == 4 ? Visibility.Visible : Visibility.Collapsed;

        (StepTitle.Text, StepSubtitle.Text) = step switch
        {
            1 => ("AsiLiKo'ya Hoş Geldiniz", "Birkaç adımda kullanmak istediğiniz araçları seçelim."),
            2 => ("Araçlarınızı Seçin", "Her aracın ne işe yaradığını okuyun ve istediklerinizi işaretleyin."),
            3 => ("Ek Bileşenler", "İstediklerinizi işaretleyin; kurulum bitince arka planda indirilir."),
            _ => ("Hazırsınız", "Seçimlerinizi kontrol edin ve kurulumu tamamlayın."),
        };

        if (step == 3)
        {
            var needed = NeededTools().ToList();
            ToolChoices.Show(needed);
            NoToolsText.Visibility = needed.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        if (step == 4)
        {
            var selected = _modules.Where(m => m.IsEnabled).ToList();
            SummaryList.ItemsSource = selected;
            NoModuleWarning.Visibility = selected.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        StepCounterText.Text = $"Adım {step} / {TotalSteps}";
        var active = (System.Windows.Media.Brush)FindResource("BrushAccent");
        var inactive = (System.Windows.Media.Brush)FindResource("BrushBorder2");
        Dot1.Background = step >= 1 ? active : inactive;
        Dot2.Background = step >= 2 ? active : inactive;
        Dot3.Background = step >= 3 ? active : inactive;
        Dot4.Background = step >= 4 ? active : inactive;

        BackBtn.Visibility = step > 1 ? Visibility.Visible : Visibility.Collapsed;
        NextBtn.Content = step == TotalSteps ? "Kurulumu Tamamla" : "İleri";
    }

    private void NextBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_currentStep < TotalSteps) { GoToStep(_currentStep + 1); return; }

        // Seçilen modülleri kaydet (kayıtlı ama listede olmayan eski id'leri koru)
        var enabled = _settings.Global.EnabledModuleIds;
        foreach (var m in _modules)
        {
            if (m.IsEnabled && !enabled.Contains(m.Id)) enabled.Add(m.Id);
            else if (!m.IsEnabled) enabled.Remove(m.Id);
        }

        _settings.Global.FirstRun = false;
        _settings.Global.StartMinimized = StartMinimizedCheck.IsChecked == true; // aşağıdaki Save ile kaydedilir
        Completed = true;

        // Kısayollar: hata kurulumu engellemesin
        _settings.Global.ShortcutsOffered = true;
        try { if (DesktopShortcutCheck.IsChecked == true) Services.ShortcutHelper.CreateDesktopShortcut(); }
        catch (Exception ex) { App.Log($"Masaüstü kısayolu oluşturulamadı: {ex.Message}"); }
        try { if (StartMenuShortcutCheck.IsChecked == true) Services.ShortcutHelper.CreateStartMenuShortcut(); }
        catch (Exception ex) { App.Log($"Başlat menüsü kısayolu oluşturulamadı: {ex.Message}"); }

        try
        {
            _settings.SetStartupEnabled(StartupCheck.IsChecked == true); // kaydeder
        }
        catch (Exception ex)
        {
            App.Log($"Başlangıç kaydı yazılamadı: {ex.Message}");
            _settings.Global.StartWithWindows = StartupCheck.IsChecked == true;
            _settings.Save();
        }

        // Beklenmez: sihirbaz kapansa da indirme sürer, sonucu bildirimle gelir
        foreach (var tool in NeededTools().Where(t => t.IsSelected).ToList())
            _ = tool.StartDownloadAsync();

        Close();
    }

    /// <summary>Seçili modüllerin ihtiyaç duyduğu indirilebilir bileşenler.</summary>
    private IEnumerable<ExternalTool> NeededTools()
        => ExternalTool.All.Where(t => t.IsDownloadable && _modules.Any(m => m.IsEnabled && m.Id == t.ModuleId));

    private void BackBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_currentStep > 1) GoToStep(_currentStep - 1);
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var m in _modules) m.IsEnabled = true;
    }

    private void SelectNone_Click(object sender, RoutedEventArgs e)
    {
        foreach (var m in _modules) m.IsEnabled = false;
    }

    private void ModuleCard_Toggle(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        // Onay kutusunun kendisine tıklandıysa kutu zaten değişti
        if (e.OriginalSource is DependencyObject src && FindParent<System.Windows.Controls.CheckBox>(src) is not null)
            return;

        if (sender is FrameworkElement { DataContext: ModuleSelectionVm vm })
            vm.IsEnabled = !vm.IsEnabled;
    }

    private static T? FindParent<T>(DependencyObject? child) where T : DependencyObject
    {
        while (child is not null)
        {
            if (child is T t) return t;
            child = child is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D
                ? System.Windows.Media.VisualTreeHelper.GetParent(child)
                : LogicalTreeHelper.GetParent(child);
        }
        return null;
    }
}
