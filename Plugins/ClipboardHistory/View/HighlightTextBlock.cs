using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.ClipboardHistory.View;

/// <summary>
/// A TextBlock that, when <see cref="Query"/> is non-empty, renders its text with the host
/// matcher's highlight mask: matched characters take the accent color. With an empty query it
/// behaves exactly like a plain TextBlock. Rebuilds its runs only when Text or Query changes.
/// </summary>
public sealed class HighlightTextBlock : TextBlock
{
    private bool _rebuilding;
    private bool _hasHighlightRuns;

    public static readonly DependencyProperty QueryProperty = DependencyProperty.Register(
        nameof(Query), typeof(string), typeof(HighlightTextBlock),
        new PropertyMetadata(string.Empty, OnTextChanged));

    static HighlightTextBlock() =>
        // Hook the inherited Text property so XAML binding keeps its normal storage; the hook only
        // re-renders the runs.
        TextProperty.OverrideMetadata(typeof(HighlightTextBlock),
            new FrameworkPropertyMetadata(string.Empty, OnTextChanged));

    public string Query
    {
        get => (string)GetValue(QueryProperty);
        set => SetValue(QueryProperty, value);
    }

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (HighlightTextBlock)d;
        if (control._rebuilding) return;
        if (control.Dispatcher.CheckAccess()) control.Rebuild();
        else control.Dispatcher.BeginInvoke(control.Rebuild);
    }

    private void Rebuild()
    {
        if (_rebuilding) return;
        var text = Text ?? string.Empty;
        var query = Query ?? string.Empty;
        // Fast path: with no active query and no prior highlight runs, let TextBlock render plain
        // Text natively without touching Inlines (prevents virtualized container recycling overhead
        // and avoids TextContainer mutations altogether).
        if (query.Length == 0 && !_hasHighlightRuns) return;
        var mask = query.Length == 0 ? null : FuzzyMatchService.GetHighlightMask(text, query);
        _rebuilding = true;
        try
        {
            Inlines.Clear();
            if (text.Length == 0)
            {
                _hasHighlightRuns = false;
                return;
            }
            if (mask == null)
            {
                _hasHighlightRuns = false;
                Inlines.Add(new Run(text));
                return;
            }
            _hasHighlightRuns = true;
            var highlightBrush = ResolveHighlightBrush();
            foreach (var segment in ClipboardPanelText.Split(text, mask))
            {
                var run = new Run(segment.Text);
                if (segment.Highlighted && highlightBrush != null)
                    run.Foreground = highlightBrush;
                Inlines.Add(run);
            }
        }
        finally
        {
            _rebuilding = false;
        }
    }

    /// <summary>The host theme's AccentBlue, resolved per rebuild so a theme switch applies on the
    /// next refresh; falls back to inherited color when the resource is absent.</summary>
    private static Brush? ResolveHighlightBrush()
    {
        var resource = Application.Current?.TryFindResource("AccentBlue");
        return resource switch
        {
            Brush brush => brush,
            Color color => new SolidColorBrush(color),
            _ => null,
        };
    }
}
