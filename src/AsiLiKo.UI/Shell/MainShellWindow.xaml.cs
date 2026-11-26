using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using AsiLiKo.Contracts;
using AsiLiKo.Core;
using WpfBrush = System.Windows.Media.Brush;
using WpfColor = System.Windows.Media.Color;
using WpfSolidBrush = System.Windows.Media.SolidColorBrush;

namespace AsiLiKo.UI.Shell;

public sealed class ModuleCardVm
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string Description { get; init; }
    public required string IconGlyph { get; init; }
    public required WpfBrush StatusBrush { get; init; }
}

public partial class MainShellWindow : Window
{
    private readonly ModuleLoader _loader;
    private readonly UpdateService _update;
    private readonly SettingsManager _settings;
    private GitHubReleaseInfo? _pendingRelease;
    private SettingsWindow? _settingsWindow;
    private string? _currentActiveModuleId;

    private static readonly WpfBrush BrushRunning = new WpfSolidBrush(WpfColor.FromRgb(52, 211, 153));
    private static readonly WpfBrush BrushStopped = new WpfSolidBrush(WpfColor.FromRgb(90, 90, 114));

    public MainShellWindow(ModuleLoader loader, UpdateService update, SettingsManager settings)
    {
        _loader = loader;
        _update = update;
        _settings = settings;
        InitializeComponent();
        Deactivated += (_, _) => { /* istenirse gizleme eklenebilir */ };
        RefreshAll();
    }

    public void ToggleOpen()
    {
        if (IsVisible) { Hide(); return; }
        RefreshAll();
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Show();
        Activate();
        Focus();
    }

    /// <summary>
    /// Modül tıklandığında ayar/yönetim görünümünü doğrudan ana panelin içine gömer (drill-down).
    /// </summary>
    public void NavigateToModule(string moduleId)
    {
        if (!_loader.Modules.TryGetValue(moduleId, out var mod))
            return;

        var view = mod.GetSettingsView();
        if (view is null)
        {
            // Eğer modülün özel ayar görünümü yoksa genel ayarlar penceresini aç
            OpenSettings(moduleId);
            return;
        }

        _currentActiveModuleId = moduleId;
        ModuleDetailHost.Content = view;

        // UI durumunu güncelle: Ana listeyi gizle, detay görünümünü aç
        MainListScrollViewer.Visibility = Visibility.Collapsed;
        ModuleDetailScrollViewer.Visibility = Visibility.Visible;

        // Header durumunu detay sayfasına uyarla
        BackBtn.Visibility = Visibility.Visible;
        HeaderIconGlyph.Text = mod.IconGlyph;
        HeaderTitleText.Text = mod.DisplayName;
        SubtitleText.Text = mod.Description;
    }

    /// <summary>
    /// Detay sayfasından ana modül listesine geri döner.
    /// </summary>
    public void NavigateBackToMain()
    {
        _currentActiveModuleId = null;
        ModuleDetailHost.Content = null;

        ModuleDetailScrollViewer.Visibility = Visibility.Collapsed;
        MainListScrollViewer.Visibility = Visibility.Visible;

        BackBtn.Visibility = Visibility.Collapsed;
        HeaderIconGlyph.Text = "⚡";
        HeaderTitleText.Text = "AsiLiKo";
        SubtitleText.Text = "Modüler Masaüstü Araçları";

        RefreshAll();
    }

    public void OpenSettings(string? selectModuleId = null)
    {
        if (_settingsWindow is null || !_settingsWindow.IsLoaded)
        {
            _settingsWindow = new SettingsWindow(_settings, _loader);
            _settingsWindow.Closed += (_, _) =>
            {
                _settingsWindow = null;
                RefreshAll();
            };
        }

        if (!string.IsNullOrEmpty(selectModuleId))
        {
            _settingsWindow.SelectModuleTab(selectModuleId);
        }

        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    public void ShowUpdateBanner(GitHubReleaseInfo info)
    {
        _pendingRelease = info;
        UpdateVersionText.Text = $"Yeni sürüm mevcut: {info.TagName}";
        UpdateDateText.Text = $"{info.PublishedAt.LocalDateTime:dd MMM yyyy} tarihinde yayınlandı";
        UpdateBanner.Visibility = Visibility.Visible;
    }

    private void RefreshAll()
    {
        RefreshWidgets();
        RefreshModuleCards();
    }

    private void RefreshWidgets()
    {
        WidgetsContainer.Children.Clear();
        foreach (var mod in _loader.Modules.Values)
        {
            if (!mod.IsRunning) continue;
            var widget = mod.GetPanelWidget();
            if (widget is not null)
            {
                if (widget is FrameworkElement fe)
                {
                    fe.Margin = new Thickness(0, 0, 0, 8);
                }
                WidgetsContainer.Children.Add(widget);
            }
        }
    }

    private void RefreshModuleCards()
    {
        var cards = _loader.Modules.Values.Select(m => new ModuleCardVm
        {
            Id = m.Id,
            DisplayName = m.DisplayName,
            Description = m.Description,
            IconGlyph = m.IconGlyph,
            StatusBrush = m.IsRunning ? BrushRunning : BrushStopped
        }).ToList();

        ModuleCardsControl.ItemsSource = cards;
        EmptyStateText.Visibility = cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_currentActiveModuleId is null)
        {
            SubtitleText.Text = cards.Count > 0
                ? $"{cards.Count(c => c.StatusBrush == BrushRunning)} aktif modül"
                : "Modüler Masaüstü Araçları";
        }
    }

    // ── Event Handlers ───────────────────────────────────────────────────────
    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();
    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Hide();
    private void BackBtn_Click(object sender, RoutedEventArgs e) => NavigateBackToMain();
    private void UpdateBannerClose_Click(object sender, RoutedEventArgs e) => UpdateBanner.Visibility = Visibility.Collapsed;
    private void SettingsBtn_Click(object sender, RoutedEventArgs e) => OpenSettings();

    private void ModuleCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ModuleCardVm vm)
        {
            NavigateToModule(vm.Id);
        }
    }

    private void GitHubBtn_Click(object sender, RoutedEventArgs e)
        => Process.Start(new ProcessStartInfo("https://github.com/erbayfaruk61/AsiLiKo") { UseShellExecute = true });

    private async void UpdateDownloadBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingRelease is null) return;
        UpdateDownloadBtn.IsEnabled = false;
        UpdateDownloadBtn.Content = "İndiriliyor...";
        await _update.DownloadAndUpdateAsync(_pendingRelease);
    }
}
