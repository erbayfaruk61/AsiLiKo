using System.IO;
using System.Windows;
using AsiLiKo.Contracts;
using AsiLiKo.Core;
using AsiLiKo.Module.Ring.Models;
using AsiLiKo.Module.Ring.Services;

namespace AsiLiKo.Module.Ring.Views;

/// <summary>
/// Ring araçlarını halka olmadan çalıştırır:
/// <c>AsiLiKo.exe --pdf-editor a.pdf [b.pdf…]</c> düzenleyiciyi açar,
/// <c>AsiLiKo.exe --convert PDF_JPG a.pdf</c> bir işlemi çalıştırır (işlem adları halkadakilerle aynı).
/// </summary>
public static class RingCommandLine
{
    public static bool Handles(string[] args) => args.Contains("--pdf-editor") || args.Contains("--convert");

    /// <summary>İşi yapar; bittiğinde (veya pencere kapanınca) <paramref name="done"/> çağrılır.</summary>
    public static async Task RunAsync(string[] args, INotificationService? notifier, Action<string> log, Action done)
    {
        var settings = new SettingsManager().LoadModuleSettings<RingSettings>("ring") ?? new RingSettings();

        int index = Array.IndexOf(args, "--pdf-editor");
        if (index >= 0)
        {
            var files = args.Skip(index + 1).TakeWhile(a => !a.StartsWith("--")).Where(File.Exists).ToList();
            if (files.Count == 0) { done(); return; }
            var editor = new PdfPageEditorWindow(files, settings, notifier);
            editor.Closed += (_, _) => done();
            WindowActivation.ShowInFront(editor);
            return;
        }

        index = Array.IndexOf(args, "--convert");
        string action = index + 1 < args.Length ? args[index + 1] : "";
        var sources = args.Skip(index + 2).TakeWhile(a => !a.StartsWith("--")).ToList();
        try
        {
            string? targetDir = !settings.SaveNextToOriginal && Directory.Exists(settings.CustomSaveDirectory) ? settings.CustomSaveDirectory : null;
            var outputs = await new FileConvertService().ConvertAsync(sources, action,
                new RingConvertOptions(settings.Quality, settings.PdfDpi, targetDir));
            log($"--convert {action}: {string.Join(" | ", outputs)}");
            if (outputs.Count > 0)
            {
                notifier?.ShowInfo("AsiLiKo", $"{System.IO.Path.GetFileName(outputs[0])} hazır.");
                DonutOverlayWindow.OpenInExplorer(outputs[0]); // sağ tıkla çalıştırıldı: sonucu göster
            }
        }
        catch (Exception ex)
        {
            log($"--convert {action} HATA: {ex}");
            notifier?.ShowError("AsiLiKo", ex.Message);
        }
        done();
    }
}
