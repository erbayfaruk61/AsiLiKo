using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AsiLiKo.Contracts;

/// <summary>Uygulama temasıyla uyumlu başlık çubuğu desteği ve ileti penceresi.</summary>
public static class AppDialog
{
    /// <summary>"ChromeWindow" stilindeki küçült/büyüt/kapat düğmelerini bütün pencereler için bağlar.</summary>
    public static void RegisterCaptionCommands()
    {
        Bind(SystemCommands.CloseWindowCommand, SystemCommands.CloseWindow);
        Bind(SystemCommands.MinimizeWindowCommand, SystemCommands.MinimizeWindow);
        Bind(SystemCommands.MaximizeWindowCommand, SystemCommands.MaximizeWindow);
        Bind(SystemCommands.RestoreWindowCommand, SystemCommands.RestoreWindow);

        static void Bind(RoutedCommand command, Action<Window> action) =>
            CommandManager.RegisterClassCommandBinding(typeof(Window),
                new CommandBinding(command, (s, _) => action((Window)s)));
    }

    /// <summary>İleti gösterir. <paramref name="yesNo"/> true ise Evet/Hayır sorar ve Evet için true döner.</summary>
    public static bool Show(Window? owner, string message, string title, bool yesNo = false)
    {
        var window = new Window
        {
            Title = title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            Owner = owner,
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            Topmost = owner == null,
        };
        window.SetResourceReference(FrameworkElement.StyleProperty, "ChromeWindow");

        var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 13 };
        text.SetResourceReference(TextBlock.ForegroundProperty, "BrushText0");

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0),
        };
        Button Add(string label, string style)
        {
            var button = new Button { Content = label, MinWidth = 96, Margin = new Thickness(8, 0, 0, 0) };
            button.SetResourceReference(FrameworkElement.StyleProperty, style);
            buttons.Children.Add(button);
            return button;
        }

        if (yesNo)
        {
            // Varsayılan "Hayır": Enter'a yanlışlıkla basmak veri kaybettirmesin.
            var no = Add("Hayır", "BtnSecondary");
            no.IsCancel = no.IsDefault = true;
            Add("Evet", "BtnAccent").Click += (_, _) => window.DialogResult = true;
        }
        else
        {
            var ok = Add("Tamam", "BtnAccent");
            ok.IsCancel = ok.IsDefault = true;
        }

        window.Content = new StackPanel { Margin = new Thickness(22, 18, 22, 18), Children = { text, buttons } };
        return window.ShowDialog() == true;
    }
}
