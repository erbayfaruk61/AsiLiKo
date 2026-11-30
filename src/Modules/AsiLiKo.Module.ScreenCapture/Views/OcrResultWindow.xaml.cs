using System.Windows;
using System.Windows.Controls;
using WpfClipboard = System.Windows.Clipboard;

namespace AsiLiKo.Module.ScreenCapture.Views;

public partial class OcrResultWindow : Window
{
    public OcrResultWindow(string initialText)
    {
        InitializeComponent();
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
            StatusBadgeText.Text = "✔ Panoya kopyalandı!";
        }
        catch { }
    }

    private void ClearBtn_Click(object sender, RoutedEventArgs e)
    {
        OcrTextBox.Text = string.Empty;
        StatusBadgeText.Text = "Metin temizlendi";
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
