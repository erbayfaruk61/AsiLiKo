using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

using WpfApp = System.Windows.Application;
using WpfColor = System.Windows.Media.Color;

namespace AsiLiKo.UI.Shell;

public partial class ToastNotificationWindow : Window
{
    private static readonly List<ToastNotificationWindow> ActiveToasts = [];
    private readonly DispatcherTimer _closeTimer;
    private readonly Action? _onClick;

    public ToastNotificationWindow(string title, string message, WpfColor accentColor, int durationMs = 4000, Action? onClick = null)
    {
        InitializeComponent();

        _onClick = onClick;
        TitleText.Text = string.IsNullOrWhiteSpace(title) ? "AsiLiKo" : title;
        MessageText.Text = message;
        AccentBar.BorderBrush = new SolidColorBrush(accentColor);
        LoadAppIcon();

        if (onClick is not null)
        {
            RootBorder.Cursor = System.Windows.Input.Cursors.Hand;
            RootBorder.MouseLeftButtonUp += (_, _) =>
            {
                _closeTimer?.Stop();
                CloseWithFade();
                onClick();
            };
        }

        _closeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(1500, durationMs)) };
        _closeTimer.Tick += (_, _) =>
        {
            _closeTimer.Stop();
            CloseWithFade();
        };

        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    private void LoadAppIcon()
    {
        AppIconImage.Source = AppIconHelper.TryLoadImageSource();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ActiveToasts.Add(this);
        RepositionAll();

        Opacity = 0;
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        _closeTimer.Start();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _closeTimer.Stop();
        ActiveToasts.Remove(this);
        RepositionAll();
    }

    private static void RepositionAll()
    {
        var workArea = SystemParameters.WorkArea;
        double bottomOffset = workArea.Bottom - 12;

        for (int i = ActiveToasts.Count - 1; i >= 0; i--)
        {
            var toast = ActiveToasts[i];
            toast.Left = workArea.Right - toast.ActualWidth - 12;
            toast.Top = bottomOffset - toast.ActualHeight;
            bottomOffset = toast.Top - 8;
        }
    }

    private void CloseWithFade()
    {
        var anim = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200));
        anim.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, anim);
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        _closeTimer.Stop();
        CloseWithFade();
    }
}
