using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using AsiLiKo.Module.ScreenCapture.Models;
using WinForms = System.Windows.Forms;

namespace AsiLiKo.Module.ScreenCapture.Services;

public sealed class ScreenCaptureService
{
    private readonly ScreenCaptureSettings _settings;

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    public event Action<Bitmap, string?>? Captured;

    public ScreenCaptureService(ScreenCaptureSettings settings)
    {
        _settings = settings;
    }

    /// <summary>Tüm monitörleri kapsayan ekran görüntüsü alır.</summary>
    public Bitmap CaptureFullScreen()
    {
        var bounds = WinForms.SystemInformation.VirtualScreen;
        var bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.CopyFromScreen(bounds.X, bounds.Y, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
        }

        ProcessCaptureResult(bmp);
        return bmp;
    }

    /// <summary>Aktif olan ön plandaki pencerenin görüntüsünü alır.</summary>
    public Bitmap? CaptureActiveWindow()
    {
        nint hwnd = GetForegroundWindow();
        if (hwnd == nint.Zero) return null;

        if (!GetWindowRect(hwnd, out var rect)) return null;

        int w = Math.Max(10, rect.Width);
        int h = Math.Max(10, rect.Height);

        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.CopyFromScreen(rect.Left, rect.Top, 0, 0, new System.Drawing.Size(w, h), CopyPixelOperation.SourceCopy);
        }

        ProcessCaptureResult(bmp);
        return bmp;
    }

    /// <summary>Belirli bir dikdörtgen alanın görüntüsünü alır ve dosya/pano/toast sürecini işletir.</summary>
    public Bitmap CaptureRegion(Rectangle region)
    {
        if (region.Width <= 0 || region.Height <= 0) return new Bitmap(1, 1);

        var bmp = CaptureRegionOnly(region);
        ProcessCaptureResult(bmp);
        return bmp;
    }

    /// <summary>Yalnızca ham bölge görüntüsü alır (dosyaya kaydetmeden veya toast açmadan, örn. doğrudan OCR için).</summary>
    public Bitmap CaptureRegionOnly(Rectangle region)
    {
        if (region.Width <= 0 || region.Height <= 0) return new Bitmap(1, 1);

        var bmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.CopyFromScreen(region.X, region.Y, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
        }
        return bmp;
    }

    private void ProcessCaptureResult(Bitmap bmp)
    {
        string? savedFilePath = null;

        if (_settings.SaveToFile)
        {
            try
            {
                string targetDir = string.IsNullOrWhiteSpace(_settings.SaveDirectory)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots")
                    : _settings.SaveDirectory;

                Directory.CreateDirectory(targetDir);
                string fileName = $"Ekran_Goruntusu_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png";
                savedFilePath = Path.Combine(targetDir, fileName);
                bmp.Save(savedFilePath, ImageFormat.Png);
            }
            catch { }
        }

        if (_settings.CopyToClipboard)
        {
            System.Windows.Application.Current?.Dispatcher.Invoke(() =>
            {
                try
                {
                    using var ms = new MemoryStream();
                    bmp.Save(ms, ImageFormat.Png);
                    ms.Seek(0, SeekOrigin.Begin);

                    var decoder = new PngBitmapDecoder(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    var frame = decoder.Frames[0];
                    System.Windows.Clipboard.SetImage(frame);
                }
                catch { }
            });
        }

        if (_settings.PlaySound)
        {
            try
            {
                System.Media.SystemSounds.Asterisk.Play();
            }
            catch { }
        }

        Captured?.Invoke(bmp, savedFilePath);
    }
}
