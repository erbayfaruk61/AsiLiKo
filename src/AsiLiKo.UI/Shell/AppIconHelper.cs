using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WpfApp = System.Windows.Application;

namespace AsiLiKo.UI.Shell;

internal static class AppIconHelper
{
    public static Icon? TryLoadDrawingIcon(string fileName = "app.ico")
    {
        try
        {
            var uri = new Uri($"pack://application:,,,/AsiLiKo;component/Assets/{fileName}");
            var streamInfo = WpfApp.GetResourceStream(uri);
            if (streamInfo?.Stream is not null)
                return new Icon(streamInfo.Stream, 32, 32);
        }
        catch { }

        try
        {
            string localIco = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", fileName);
            if (File.Exists(localIco))
                return new Icon(localIco, 32, 32);
        }
        catch { }

        try
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                return Icon.ExtractAssociatedIcon(exePath);
        }
        catch { }

        return null;
    }

    public static ImageSource? TryLoadImageSource(string fileName = "app.ico")
    {
        try
        {
            var uri = new Uri($"pack://application:,,,/AsiLiKo;component/Assets/{fileName}");
            var streamInfo = WpfApp.GetResourceStream(uri);
            if (streamInfo?.Stream is not null)
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.StreamSource = streamInfo.Stream;
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                return bitmap;
            }
        }
        catch { }

        try
        {
            using var ico = TryLoadDrawingIcon(fileName);
            if (ico is not null)
            {
                return Imaging.CreateBitmapSourceFromHIcon(
                    ico.Handle,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
            }
        }
        catch { }

        return null;
    }
}
