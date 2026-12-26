using System.Windows;
using System.Windows.Controls;
using AsiLiKo.Contracts;
using AsiLiKo.Module.ScreenCapture.Services;
using WpfClipboard = System.Windows.Clipboard;

namespace AsiLiKo.Module.ScreenCapture.Views;

public partial class OcrResultWindow : Window
{
    // Pencere kapanınca süren indirme ve çeviri iptal edilir
    private readonly CancellationTokenSource _closing = new();

    public OcrResultWindow(string initialText)
    {
        InitializeComponent();
        Closed += (_, _) => _closing.Cancel();
        OcrTextBox.Text = initialText ?? string.Empty;
        UpdateStats();

        if (!string.IsNullOrWhiteSpace(initialText))
        {
            try
            {
                WpfClipboard.SetText(initialText);
            }
            catch { }
        }
    }

    private void UpdateStats()
    {
        string text = OcrTextBox.Text ?? string.Empty;
        int charCount = text.Length;
        int wordCount = text.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;
        CharacterCountText.Text = $"{charCount} karakter · {wordCount} kelime";
    }

    private void OcrTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateStats();
    }

    private void CopyBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            WpfClipboard.SetText(OcrTextBox.Text ?? string.Empty);
            StatusBadgeText.Text = "Panoya kopyalandı";
        }
        catch { }
    }

    private void ClearBtn_Click(object sender, RoutedEventArgs e)
    {
        OcrTextBox.Text = string.Empty;
        StatusBadgeText.Text = "Metin temizlendi";
    }

    private async void TranslateBtn_Click(object sender, RoutedEventArgs e)
    {
        string text = OcrTextBox.Text;
        if (string.IsNullOrWhiteSpace(text)) return;
        bool toEnglish = (string)((System.Windows.Controls.Button)sender).Tag == "en";

        if (!TranslateService.IsInstalled && !AppDialog.Show(this,
                "Çevrimdışı çeviri için motor ve iki dil modeli indirilecek (yaklaşık 90 MB). " +
                "Bir kez indirilir; metinleriniz bilgisayardan çıkmaz.\n\nŞimdi indirilsin mi?",
                "AsiLiKo Çeviri", yesNo: true))
            return;

        ToEnglishBtn.IsEnabled = ToTurkishBtn.IsEnabled = OcrTextBox.IsEnabled = ClearBtn.IsEnabled = false;
        try
        {
            if (!TranslateService.IsInstalled)
                await TranslateService.DownloadAsync(new Progress<string>(s => StatusBadgeText.Text = s), _closing.Token);

            StatusBadgeText.Text = "Çevriliyor...";
            string result = await TranslateService.TranslateAsync(text, toEnglish, _closing.Token);

            // Seçimi değiştirerek yaz: Ctrl+Z özgün metni geri getirir
            OcrTextBox.IsEnabled = true;
            OcrTextBox.SelectAll();
            OcrTextBox.SelectedText = result;
            OcrTextBox.Select(0, 0);
            OcrTextBox.Focus();
            StatusBadgeText.Text = "Çevrildi (geri almak için Ctrl+Z)";
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested) { }
        catch (Exception ex)
        {
            StatusBadgeText.Text = "Çeviri yapılamadı";
            AppDialog.Show(this, ex.Message, "AsiLiKo Çeviri");
        }
        finally
        {
            ToEnglishBtn.IsEnabled = ToTurkishBtn.IsEnabled = OcrTextBox.IsEnabled = ClearBtn.IsEnabled = true;
        }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
