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
    public required WpfBrush IconBrush { get; init; }
    public required WpfBrush IconBgBrush { get; init; }
    public required WpfBrush StatusBrush { get; init; }
}

public partial class MainShellWindow : Window
{
    private readonly ModuleLoader _loader;
    private readonly UpdateService _update;
    private readonly SettingsManager _settings;
    private readonly TrayIconManager? _tray;
    private GitHubReleaseInfo? _pendingRelease;
    private string? _currentActiveModuleId;

    private static readonly WpfBrush BrushRunning = new WpfSolidBrush(WpfColor.FromRgb(52, 211, 153));
    private static readonly WpfBrush BrushStopped = new WpfSolidBrush(WpfColor.FromRgb(90, 90, 114));

    public MainShellWindow(ModuleLoader loader, UpdateService update, SettingsManager settings, TrayIconManager? tray = null)
    {
        _loader = loader;
        _update = update;
        _settings = settings;
        _tray = tray;
        InitializeComponent();
        FooterVersionText.Text = $"AsiLiKo v{_update.GetCurrentVersion()}";
        Topmost = _settings.Global.AlwaysOnTop;
        Loaded += (_, _) => CenterOnPrimaryScreen();
        RefreshAll();
    }

    /// <summary>
    /// Pencereyi daima birincil (ana) ekranın çalışma alanının merkezine yerleştirir.
    /// </summary>
    public void CenterOnPrimaryScreen()
    {
        var workArea = SystemParameters.WorkArea;

        // Küçük veya yüksek ölçekli ekranlarda pencere ekrana sığsın
        double maxHeight = Math.Max(480, workArea.Height - 40);
        if (Height > maxHeight) Height = maxHeight;
        MaxHeight = workArea.Height;

        double w = (ActualWidth > 0 && !double.IsNaN(ActualWidth)) ? ActualWidth : Width;
        double h = (ActualHeight > 0 && !double.IsNaN(ActualHeight)) ? ActualHeight : Height;
        Left = workArea.Left + (workArea.Width - w) / 2.0;
        Top = workArea.Top + (workArea.Height - h) / 2.0;
    }

    public void SetAlwaysOnTop(bool alwaysOnTop)
    {
        Topmost = alwaysOnTop;
        _settings.Global.AlwaysOnTop = alwaysOnTop;
        _settings.Save();
        _tray?.SetAlwaysOnTopState(alwaysOnTop);
    }

    public void ToggleOpen()
    {
        if (IsVisible)
        {
            Hide();
            _tray?.SetWindowVisibleState(false);
            return;
        }
        RefreshAll();
        CenterOnPrimaryScreen();
        Show();
        CenterOnPrimaryScreen();
        Activate();
        Focus();
        _tray?.SetWindowVisibleState(true);
    }

    /// <summary>Widget tıklaması: pencereyi (gizli, simge durumunda ya da arkada olsa da) öne getirip modülü açar.</summary>
    public void OpenModule(string moduleId)
    {
        if (!IsVisible) ToggleOpen();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        NavigateToModule(moduleId);

        // Yalnız Activate() arkadaki pencereyi her zaman öne almaz; kısa süre Topmost yapmak alır.
        Topmost = true;
        Activate();
        Topmost = _settings.Global.AlwaysOnTop;
    }

    /// <summary>
    /// Modül veya genel ayarlar tıklandığında sayfa görünümünü ana pencere içine gömer (drill-down).
    /// İkinci bir pencere açılmaz.
    /// </summary>
    public void NavigateToModule(string moduleId)
    {
        if (moduleId == "general-settings")
        {
            NavigateToGeneralSettings();
            return;
        }

        if (!_loader.Modules.TryGetValue(moduleId, out var mod))
            return;

        var view = mod.GetSettingsView();
        if (view is null)
            return;

        _currentActiveModuleId = moduleId;
        ModuleDetailHost.Content = view;

        // UI durumunu güncelle: Ana listeyi gizle, detay görünümünü aç
        MainListScrollViewer.Visibility = Visibility.Collapsed;
        ModuleDetailScrollViewer.Visibility = Visibility.Visible;
        ModuleDetailScrollViewer.ScrollToTop();

        // Header durumunu detay sayfasına uyarla
        BackBtn.Visibility = Visibility.Visible;
        HeaderLogoImage.Visibility = Visibility.Collapsed;
        HeaderIconBorder.Background = ModuleVisuals.BackgroundBrush(mod);
        HeaderIconGlyph.Visibility = Visibility.Visible;
        HeaderIconGlyph.Foreground = ModuleVisuals.IconBrush(mod);
        HeaderIconGlyph.Text = mod.IconGlyph;
        HeaderTitleText.Text = mod.DisplayName;
        SubtitleText.Text = mod.Description;
    }

    /// <summary>
    /// Sistem başlangıcı ve modül açma/kapama ayarlarını ana ekranda açar.
    /// </summary>
    public void NavigateToGeneralSettings()
    {
        _currentActiveModuleId = "general-settings";
        ModuleDetailHost.Content = new GeneralSettingsControl(_settings, _loader, RefreshAll);

        MainListScrollViewer.Visibility = Visibility.Collapsed;
        ModuleDetailScrollViewer.Visibility = Visibility.Visible;

        BackBtn.Visibility = Visibility.Visible;
        HeaderLogoImage.Visibility = Visibility.Collapsed;
        HeaderIconBorder.Background = (WpfBrush)FindResource("BrushAccentGlow");
        HeaderIconGlyph.Visibility = Visibility.Visible;
        HeaderIconGlyph.Foreground = (WpfBrush)FindResource("BrushAccent");
        HeaderIconGlyph.Text = "\uE713";
        HeaderTitleText.Text = "Genel Ayarlar";
        SubtitleText.Text = "Sistem başlangıcı ve modül tercihleri";
    }

    /// <summary>Tüm araçların kısayollarını listeleyen sayfayı açar.</summary>
    public void NavigateToShortcuts()
    {
        _currentActiveModuleId = "shortcuts";
        ModuleDetailHost.Content = new ShortcutsControl(_loader, _settings);

        MainListScrollViewer.Visibility = Visibility.Collapsed;
        ModuleDetailScrollViewer.Visibility = Visibility.Visible;

        BackBtn.Visibility = Visibility.Visible;
        HeaderLogoImage.Visibility = Visibility.Collapsed;
        HeaderIconBorder.Background = (WpfBrush)FindResource("BrushAccentGlow");
        HeaderIconGlyph.Visibility = Visibility.Visible;
        HeaderIconGlyph.Foreground = (WpfBrush)FindResource("BrushAccent");
        HeaderIconGlyph.Text = "\uE765";
        HeaderTitleText.Text = "Klavye Kısayolları";
        SubtitleText.Text = "Tüm araçların kısayolları";
    }

    // ── Hızlı erişim düğmeleri ────────────────────────────────────────────────
    private void QuickSetupBtn_Click(object sender, RoutedEventArgs e) => App.OpenSetupWizard();
    private void QuickShortcutsBtn_Click(object sender, RoutedEventArgs e) => NavigateToShortcuts();
    private void QuickScreenshotsBtn_Click(object sender, RoutedEventArgs e) => App.OpenScreenshotsFolder();
    private void QuickDataFolderBtn_Click(object sender, RoutedEventArgs e) => App.OpenFolder(SettingsManager.DataDirectory);
    private void QuickSettingsBtn_Click(object sender, RoutedEventArgs e) => NavigateToGeneralSettings();

    private async void QuickUpdateBtn_Click(object sender, RoutedEventArgs e)
    {
        QuickUpdateBtn.IsEnabled = false;
        QuickUpdateBtnText.Text = "Denetleniyor...";
        try
        {
            var release = await _update.CheckNowAsync();
            if (release is not null)
                { ShowUpdateBanner(release); _tray?.SetUpdateAvailable(release.TagName); }
            else
                NotificationHub.ShowInfo("AsiLiKo güncel", $"En son sürümü kullanıyorsunuz (v{_update.GetCurrentVersion()}).");
        }
        catch (Exception ex)
        {
            NotificationHub.ShowWarning("Güncelleme denetlenemedi", $"GitHub'a ulaşılamadı: {ex.Message}");
        }
        finally
        {
            QuickUpdateBtn.IsEnabled = true;
            QuickUpdateBtnText.Text = "Güncelleme Denetle";
        }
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
        HeaderIconGlyph.Visibility = Visibility.Collapsed;
        HeaderIconBorder.Background = System.Windows.Media.Brushes.Transparent;
        HeaderLogoImage.Visibility = Visibility.Visible;
        HeaderTitleText.Text = "AsiLiKo";
        SubtitleText.Text = "Modüler Masaüstü Araçları";

        RefreshAll();
    }

    public void ShowUpdateBanner(GitHubReleaseInfo info)
    {
        _pendingRelease = info;
        UpdateVersionText.Text = $"Yeni sürüm mevcut: {info.TagName}";
        UpdateDateText.Text = $"{info.PublishedAt.LocalDateTime:dd MMM yyyy} tarihinde yayınlandı";
        UpdateBanner.Visibility = Visibility.Visible;
    }

    public void RefreshAll()
    {
        RefreshModuleCards();
    }

    private void RefreshModuleCards()
    {
        var enabledIds = _settings.Global.EnabledModuleIds;
        var cards = _loader.Modules.Values
            .Where(m => enabledIds.Contains(m.Id))
            .Select(m =>
            {
                return new ModuleCardVm
                {
                    Id = m.Id,
                    DisplayName = m.DisplayName,
                    Description = m.Description,
                    IconGlyph = m.IconGlyph,
                    IconBrush = ModuleVisuals.IconBrush(m),
                    IconBgBrush = ModuleVisuals.BackgroundBrush(m),
                    StatusBrush = m.IsRunning ? BrushRunning : BrushStopped
                };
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
    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        _tray?.SetWindowVisibleState(false);
    }
    private void BackBtn_Click(object sender, RoutedEventArgs e) => NavigateBackToMain();
    private void UpdateBannerClose_Click(object sender, RoutedEventArgs e) => UpdateBanner.Visibility = Visibility.Collapsed;
    private void SettingsBtn_Click(object sender, RoutedEventArgs e) => NavigateToGeneralSettings();

    private void ModuleCard_Click(object sender, RoutedEventArgs e)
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
        // Düğme devre dışı bırakılmaz (silikleşir); ikinci tıklama burada engellenir
        if (_pendingRelease is null || !UpdateDownloadBtn.IsHitTestVisible) return;
        UpdateDownloadBtn.IsHitTestVisible = false;
        UpdateDownloadBtn.MinWidth = 140; // yüzde değiştikçe genişlik oynamasın
        UpdateDownloadBtn.Content = "İndiriliyor...";
        ShowDownloadFill(0);

        var progress = new Progress<double>(p =>
        {
            UpdateDownloadBtn.Content = $"İndiriliyor... %{p * 100:0}";
            ShowDownloadFill(p);
        });
        try
        {
            if (await _update.DownloadAndUpdateAsync(_pendingRelease, progress))
            {
                UpdateDownloadBtn.Content = "Yeniden başlatılıyor...";
                App.RequestExit();
                return;
            }

            NotificationHub.ShowWarning("Güncelleme", "Bu sürüm için indirilebilir dosya bulunamadı.");
        }
        catch (Exception ex)
        {
            NotificationHub.ShowError("Güncelleme indirilemedi", ex.Message);
        }

        UpdateDownloadBtn.IsHitTestVisible = true;
        UpdateDownloadBtn.ClearValue(MinWidthProperty);
        UpdateDownloadBtn.ClearValue(BackgroundProperty);
        UpdateDownloadBtn.Content = "Güncelle";
    }

    /// <summary>Güncelle düğmesini soldan sağa, indirme oranı (0-1) kadar doldurur.</summary>
    private void ShowDownloadFill(double ratio)
    {
        var filled = (System.Windows.Media.Color)FindResource("ColorAccent");
        var empty = System.Windows.Media.Color.FromRgb(0x2B, 0x2F, 0x55); // beyaz yazı iki temada da okunur
        UpdateDownloadBtn.Background = new System.Windows.Media.LinearGradientBrush(
            [new(filled, 0), new(filled, ratio), new(empty, ratio), new(empty, 1)], 0);
    }
}
