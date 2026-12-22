using System.Windows;
using AsiLiKo.Module.Ring.Services;

namespace AsiLiKo.Module.Ring.Views;

/// <summary>Arşiv şifresi sorar: açarken tek alan, şifreli ZIP oluştururken iki alan.</summary>
public partial class PasswordPromptWindow : Window
{
    private const string CreateHint =
        "AES-256 ile şifrelenir. Açmak için 7-Zip veya WinRAR gerekir. Şifre unutulursa dosyalar kurtarılamaz.";

    private readonly bool _create;
    private readonly PasswordRequest _request;

    private PasswordPromptWindow(PasswordRequest request)
    {
        InitializeComponent();
        _create = request.Create;
        _request = request;
        HideNamesCheck.Visibility = _create ? Visibility.Visible : Visibility.Collapsed;
        TitleText.Text = _create ? "Şifreli ZIP oluştur" : "Bu arşiv şifreli";
        FileText.Text = request.FileName;
        ConfirmPanel.Visibility = _create ? Visibility.Visible : Visibility.Collapsed;
        MessageText.Text = _create
            ? CreateHint
            : request.Wrong ? "Şifre yanlış (ya da arşiv bozuk). Tekrar deneyin." : "";
        ContentRendered += (_, _) => { Activate(); if (PasswordInput.IsVisible) PasswordInput.Focus(); };
    }

    /// <summary>Tutan şifrenin kaydedilip kaydedilmeyeceğini sorar ve isteneni kaydeder.</summary>
    public static void OfferToSave(string fileName, string password) => Application.Current.Dispatcher.Invoke(() =>
    {
        var window = new PasswordPromptWindow(new PasswordRequest(fileName, Create: false));
        window.TitleText.Text = "Şifre kaydedilsin mi?";
        window.MessageText.Text = "Sonraki şifreli arşivlerde otomatik denenir. Ring ayarlarından silebilirsiniz.";
        window.PasswordInput.Visibility = Visibility.Collapsed;
        window.CancelButton.Content = "Hayır";
        window.OkButton.Content = "Kaydet";
        window.OkButton.IsEnabled = true;
        if (window.ShowDialog() == true) ArchivePasswords.Add(password);
    });

    /// <summary>Herhangi bir iş parçacığından çağrılabilir. Vazgeçilirse null döner.</summary>
    public static string? Ask(PasswordRequest request) => Application.Current.Dispatcher.Invoke(() =>
    {
        var window = new PasswordPromptWindow(request);
        return window.ShowDialog() == true ? window.PasswordInput.Password : null;
    });

    private void Input_Changed(object sender, RoutedEventArgs e)
    {
        OkButton.IsEnabled = PasswordInput.Password.Length > 0 &&
                             (!_create || PasswordInput.Password == ConfirmInput.Password);

        if (_create)
            MessageText.Text = PasswordInput.Password.Any(c => c > 127)
                ? "Dikkat: Türkçe karakterli şifreyi 7-Zip açamayabilir."
                : CreateHint;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        _request.HideNames = HideNamesCheck.IsChecked == true;
        DialogResult = true;
    }
}
