using Lertaro.App.Services;
using Lertaro.Core;
using UserControl = System.Windows.Controls.UserControl;
using Border = System.Windows.Controls.Border;
using TextBlock = System.Windows.Controls.TextBlock;

namespace Lertaro.App;

public partial class StatusBarControl : UserControl
{
    public StatusBarControl()
    {
        InitializeComponent();
        Loaded += (_, _) => RefreshShortcutHints(UserSettings.Load().Hotkeys);
    }

    internal void RefreshShortcutHints(HotkeyPageSettings settings)
    {
        var tr = TranslationManager.Instance;
        ShortcutHints.ItemsSource = new[]
        {
            (Key: "↵", Label: tr["Search_FooterOpen"]),
            (Key: settings.ActionsMenuHotkey, Label: tr["Search_ActionsTitle"]),
            (Key: settings.QuickLookHotkey, Label: tr["Search_FooterPreview"]),
            (Key: settings.OpenFullWindowHotkey, Label: tr["Search_FooterFullWindow"]),
        }.Where(hint => !string.IsNullOrWhiteSpace(hint.Key))
         .Select(hint => $"{HotkeyStringFormat.ToDisplayText(hint.Key)} {hint.Label}").ToArray();
    }

    public Border StatusBarBorder => StatusBar;
    public System.Windows.Shapes.Ellipse StatusDot => DotStatus;
    public TextBlock StatusInfoTextBlock => TxtStatusInfo;
}
