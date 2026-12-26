using System.Windows;
using AsiLiKo.Contracts;
using AsiLiKo.UI.Services;

namespace AsiLiKo.UI.Shell;

public partial class ExternalToolsControl : System.Windows.Controls.UserControl
{
    public ExternalToolsControl()
    {
        InitializeComponent();
        Show(ExternalTool.All);
    }

    public void Show(IEnumerable<ExternalTool> tools)
    {
        var list = tools.ToList();
        // Dosyalar uygulama dışında da değişmiş olabilir: her gösterimde yeniden oku
        foreach (var tool in list) tool.Refresh();
        ToolList.ItemsSource = list;
    }

    private async void Download_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ExternalTool tool })
            await tool.StartDownloadAsync(); // hatayı kendisi gösterir
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ExternalTool tool } &&
            AppDialog.Show(Window.GetWindow(this), $"{tool.Name} kaldırılsın mı? İhtiyaç olunca yeniden indirilebilir.", "AsiLiKo", yesNo: true))
            tool.Remove();
    }
}
