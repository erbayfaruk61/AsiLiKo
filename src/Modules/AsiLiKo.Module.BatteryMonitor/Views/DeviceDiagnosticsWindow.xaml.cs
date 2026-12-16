using System.Windows;
using System.Windows.Media;
using AsiLiKo.Module.BatteryMonitor.Models;
using AsiLiKo.Module.BatteryMonitor.Services;

namespace AsiLiKo.Module.BatteryMonitor.Views;

public sealed class DiagnosticRowVm
{
    public required string Name { get; init; }
    public required string Meta { get; init; }
    public required string StatusText { get; init; }
    public required System.Windows.Media.Brush StatusBrush { get; init; }
    public string Details { get; init; } = string.Empty;
    public Visibility DetailsVisibility => string.IsNullOrEmpty(Details) ? Visibility.Collapsed : Visibility.Visible;
}

/// <summary>Bağlı cihazları ve pil bilgisi gönderip göndermediklerini gösteren pencere.</summary>
public partial class DeviceDiagnosticsWindow : Window
{
    private readonly Func<IReadOnlyList<BatteryDeviceInfo>> _trackedDevices;
    private readonly string _appVersion;
    private IReadOnlyList<DiagnosticDevice> _last = [];

    private static readonly SolidColorBrush GreenBrush = new(System.Windows.Media.Color.FromRgb(0x34, 0xD3, 0x99));
    private static readonly SolidColorBrush AmberBrush = new(System.Windows.Media.Color.FromRgb(0xF5, 0x9E, 0x0B));
    private static readonly SolidColorBrush GrayBrush = new(System.Windows.Media.Color.FromRgb(0x85, 0x85, 0xA0));

    public DeviceDiagnosticsWindow(Func<IReadOnlyList<BatteryDeviceInfo>> trackedDevices)
    {
        _trackedDevices = trackedDevices;
        _appVersion = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "?";
        InitializeComponent();
        Loaded += async (_, _) => await ScanAsync();
    }

    private async Task ScanAsync()
    {
        RefreshBtn.IsEnabled = false;
        CopyBtn.IsEnabled = false;
        SendBtn.IsEnabled = false;
        SummaryText.Text = "Bağlı cihazlar taranıyor...";
        try
        {
            _last = await DeviceDiagnostics.CollectAsync(_trackedDevices());
            DeviceList.ItemsSource = _last.Select(d => new DiagnosticRowVm
            {
                Name = d.Name,
                Meta = string.Join(" · ", new[] { d.Kind, d.Connection, d.Identifier }.Where(s => !string.IsNullOrWhiteSpace(s))),
                StatusText = d.StatusText,
                StatusBrush = d.Status switch
                {
                    DiagnosticStatus.BatteryRead => GreenBrush,
                    DiagnosticStatus.BatteryNotRead => AmberBrush,
                    _ => GrayBrush
                },
                Details = d.Details
            }).ToList();

            int read = _last.Count(d => d.Status == DiagnosticStatus.BatteryRead);
            SummaryText.Text = _last.Count == 0
                ? "Bağlı Bluetooth veya kablosuz giriş cihazı bulunamadı."
                : $"{_last.Count} cihaz bulundu, {read} tanesinin pili okunabiliyor. " +
                  "Pil bilgisi göndermeyen cihazları hiçbir yazılım okuyamaz; bu, cihazın kendi sınırlamasıdır." +
                  $"\n(Tarama: {DeviceDiagnostics.LastTimings})";
        }
        catch (Exception ex)
        {
            SummaryText.Text = $"Tarama sırasında hata oluştu: {ex.Message}";
        }
        finally
        {
            RefreshBtn.IsEnabled = true;
            CopyBtn.IsEnabled = true;
            SendBtn.IsEnabled = true;
        }
    }

    private async void RefreshBtn_Click(object sender, RoutedEventArgs e) => await ScanAsync();

    private void SendBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string path = DeviceDiagnostics.SaveReport(_last, _appVersion);
            SendBtn.Content = "Kaydedildi";
            AsiLiKo.Contracts.NotificationHub.ShowClickableInfo("Rapor masaüstüne kaydedildi",
                System.IO.Path.GetFileName(path),
                () => System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\""), 6000);
        }
        catch (Exception ex)
        {
            SendBtn.Content = "Kaydedilemedi";
            AsiLiKo.Contracts.NotificationHub.ShowInfo("Rapor kaydedilemedi", ex.Message);
        }
    }

    private void CopyBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(DeviceDiagnostics.BuildTextReport(_last, _appVersion));
            CopyBtn.Content = "Kopyalandı";
        }
        catch
        {
            CopyBtn.Content = "Kopyalanamadı";
        }
    }
}
