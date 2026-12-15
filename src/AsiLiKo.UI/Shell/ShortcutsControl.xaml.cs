using System.Windows;
using AsiLiKo.Contracts;
using AsiLiKo.Core;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace AsiLiKo.UI.Shell;

public sealed class ShortcutGroupVm
{
    public required string DisplayName { get; init; }
    public required string IconGlyph { get; init; }
    public System.Windows.Media.Brush? IconBrush { get; init; }
    public required bool IsEnabled { get; init; }
    public required IReadOnlyList<ShortcutInfo> Items { get; init; }
    public string StatusText => IsEnabled ? "Açık" : "Kapalı";
    public Visibility EmptyVisibility => Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>Tüm araçların klavye ve fare kısayollarını tek ekranda listeler.</summary>
public partial class ShortcutsControl : WpfUserControl
{
    public ShortcutsControl(ModuleLoader loader, SettingsManager settings)
    {
        InitializeComponent();

        var enabledIds = settings.Global.EnabledModuleIds;
        GroupsList.ItemsSource = loader.Modules.Values
            .Select(m =>
            {
                IReadOnlyList<ShortcutInfo> items;
                try { items = m.GetShortcutHelp().ToList(); }
                catch { items = []; }

                return new ShortcutGroupVm
                {
                    DisplayName = m.DisplayName,
                    IconGlyph = m.IconGlyph,
                    IconBrush = ModuleVisuals.IconBrush(m),
                    IsEnabled = enabledIds.Contains(m.Id),
                    Items = items
                };
            })
            .Where(g => g.Items.Count > 0) // kısayolu olmayan araçları (ör. göstergeler) listeleme
            .OrderByDescending(g => g.IsEnabled)
            .ToList();
    }
}
