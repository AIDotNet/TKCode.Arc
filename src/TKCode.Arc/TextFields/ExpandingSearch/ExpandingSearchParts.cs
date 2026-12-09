using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaButton = Avalonia.Controls.Button;
using AvaloniaTextBox = Avalonia.Controls.TextBox;

namespace TKCode.Arc;

/// <summary>The bare text box inside an expanded <see cref="ExpandingSearch"/> (no frame of its own).</summary>
internal sealed class ExpandingSearchInput : AvaloniaTextBox
{
    protected override Type StyleKeyOverride => typeof(ExpandingSearchInput);
}

/// <summary>The invisible button that covers the collapsed circle.</summary>
internal sealed class ExpandingSearchTrigger : AvaloniaButton
{
    protected override Type StyleKeyOverride => typeof(ExpandingSearchTrigger);
}

/// <summary>Shared token values resolved once on <see cref="ExpandingSearch"/> so result rows hold zero per-row resource bindings.</summary>
internal sealed class ExpandingSearchPalette
{
    public IBrush? Foreground { get; private set; }
    public IBrush? TextMuted { get; private set; }
    public double TypeSM { get; private set; } = 14;
    public double TypeXS { get; private set; } = 12;
    public FontWeight WeightMedium { get; private set; } = FontWeight.Medium;
    public CornerRadius RowCornerRadius { get; private set; } = new(14);

    public void Refresh(Control host)
    {
        var theme = host.ActualThemeVariant;
        Foreground = host.TryFindResource(ArcDesignTokens.Key(ArcDesignTokenKind.Foreground), theme, out var fg) && fg is IBrush fgBrush
            ? fgBrush
            : null;
        TextMuted = host.TryFindResource(ArcDesignTokens.Key(ArcDesignTokenKind.TextMuted), theme, out var muted) && muted is IBrush mutedBrush
            ? mutedBrush
            : null;
        TypeSM = host.TryFindResource(ArcDesignTokens.Key(ArcDesignTokenKind.TypeSM), theme, out var sm) && sm is double smVal
            ? smVal
            : 14;
        TypeXS = host.TryFindResource(ArcDesignTokens.Key(ArcDesignTokenKind.TypeXS), theme, out var xs) && xs is double xsVal
            ? xsVal
            : 12;
        WeightMedium = host.TryFindResource(ArcDesignTokens.Key(ArcDesignTokenKind.WeightMedium), theme, out var weight) && weight is FontWeight fw
            ? fw
            : FontWeight.Medium;
        RowCornerRadius = ArcTokens.GetCornerRadius(host, ArcDesignTokenKind.RadiusStep20, new CornerRadius(14));
    }
}

/// <summary>One result row: an optional 18px icon, the title with its match in medium weight, and a meta line.</summary>
internal sealed class ExpandingSearchOption : Border
{
    // One platform cursor for every row, not one per row.
    private static readonly Cursor s_hand = new(StandardCursorType.Hand);

    private readonly Border _iconHost;
    private readonly TextBlock _meta;
    private ExpandingSearchPalette? _palette;
    private ArcGlyph? _glyph;
    private ContentControl? _iconContent;
    private Run? _runBefore;
    private Run? _runMatch;
    private Run? _runAfter;
    private bool _active;
    private bool _usingInlines;
    private string? _lastTitle;
    private string? _lastQuery;
    private string? _lastAutomationName;

    public ExpandingSearchOption(ExpandingSearchPalette? palette = null)
    {
        Background = Brushes.Transparent;
        MinHeight = 48;
        Padding = new Thickness(12, 6);
        Cursor = s_hand;

        var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        _iconHost = new Border
        {
            Width = 18,
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false
        };
        DockPanel.SetDock(_iconHost, Dock.Left);
        row.Children.Add(_iconHost);

        var text = new StackPanel();
        Title = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, LineHeight = 14 * 1.4 };
        text.Children.Add(Title);

        _meta = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, LineHeight = 12 * 1.4, IsVisible = false };
        text.Children.Add(_meta);

        row.Children.Add(text);
        Child = row;

        if (palette is not null)
        {
            ApplyPalette(palette);
        }
    }

    public ExpandingSearchOption(ExpandingSearchItem item, string query, int index, ExpandingSearchPalette? palette = null)
        : this(palette)
    {
        Bind(item, query, index);
    }

    public ExpandingSearchItem Item { get; private set; } = null!;

    public int Index { get; private set; } = -1;

    public TextBlock Title { get; }

    public Control? Icon { get; private set; }

    public void ApplyPalette(ExpandingSearchPalette palette)
    {
        _palette = palette;
        CornerRadius = palette.RowCornerRadius;
        Title.Foreground = palette.Foreground;
        Title.FontSize = palette.TypeSM;
        _meta.Foreground = palette.TextMuted;
        _meta.FontSize = palette.TypeXS;
        if (_runMatch is not null)
        {
            _runMatch.FontWeight = palette.WeightMedium;
        }
        TextElement.SetForeground(_iconHost, _active ? palette.Foreground : palette.TextMuted);
    }

    public void Bind(ExpandingSearchItem item, string query, int index)
    {
        Item = item;
        Index = index;

        if (item.Icon is { } icon)
        {
            if (_palette is not null)
            {
                TextElement.SetForeground(_iconHost, _active ? _palette.Foreground : _palette.TextMuted);
            }
            if (icon is Geometry geometry)
            {
                _glyph ??= new ArcGlyph { Size = 18, StrokeThickness = 1.75 };
                _glyph.Data = geometry;
                if (_iconContent is not null)
                {
                    _iconContent.Content = null;
                }
                if (!ReferenceEquals(_iconHost.Child, _glyph))
                {
                    _iconHost.Child = _glyph;
                }
                Icon = _glyph;
            }
            else
            {
                _iconContent ??= new ContentControl();
                _iconContent.Content = icon;
                if (!ReferenceEquals(_iconHost.Child, _iconContent))
                {
                    _iconHost.Child = _iconContent;
                }
                Icon = _iconContent;
            }
            _iconHost.IsVisible = true;
        }
        else
        {
            if (_iconContent is not null)
            {
                _iconContent.Content = null;
            }
            _iconHost.IsVisible = false;
            Icon = null;
        }

        var title = item.Title;
        if (!string.Equals(_lastTitle, title, StringComparison.Ordinal) || !string.Equals(_lastQuery, query, StringComparison.Ordinal))
        {
            _lastTitle = title;
            _lastQuery = query;
            SetTitle(title, query);
        }

        var meta = item.Meta;
        if (!string.IsNullOrEmpty(meta))
        {
            if (!string.Equals(_meta.Text, meta, StringComparison.Ordinal))
            {
                _meta.Text = meta;
            }
            _meta.IsVisible = true;
        }
        else
        {
            _meta.IsVisible = false;
            _meta.Text = null;
        }

        var name = meta is null ? title : $"{title}, {meta}";
        if (!string.Equals(_lastAutomationName, name, StringComparison.Ordinal))
        {
            _lastAutomationName = name;
            Avalonia.Automation.AutomationProperties.SetName(this, name);
        }
    }

    public void Release()
    {
        if (_iconContent is not null)
        {
            _iconContent.Content = null;
        }
        SetActive(false);
        Icon = null;
        Index = -1;
    }

    private void SetTitle(string title, string query)
    {
        var at = query.Length > 0 ? ExpandingSearchRanking.IndexOfIgnoreCase(title, query, ExpandingSearchRanking.IsAscii(query)) : -1;
        if (at < 0)
        {
            if (_usingInlines)
            {
                Title.Inlines?.Clear();
                _usingInlines = false;
            }
            if (!string.Equals(Title.Text, title, StringComparison.Ordinal))
            {
                Title.Text = title;
            }
            return;
        }
        if (!_usingInlines)
        {
            Title.Text = null;
            _runBefore ??= new Run();
            _runMatch ??= new Run { FontWeight = _palette?.WeightMedium ?? FontWeight.Medium };
            _runAfter ??= new Run();
            Title.Inlines ??= new InlineCollection();
            Title.Inlines.Clear();
            Title.Inlines.Add(_runBefore);
            Title.Inlines.Add(_runMatch);
            Title.Inlines.Add(_runAfter);
            _usingInlines = true;
        }
        var before = at > 0 ? title[..at] : string.Empty;
        var match = title.Substring(at, query.Length);
        var after = at + query.Length < title.Length ? title[(at + query.Length)..] : string.Empty;
        if (!string.Equals(_runBefore!.Text, before, StringComparison.Ordinal))
        {
            _runBefore.Text = before;
        }
        if (!string.Equals(_runMatch!.Text, match, StringComparison.Ordinal))
        {
            _runMatch.Text = match;
        }
        if (!string.Equals(_runAfter!.Text, after, StringComparison.Ordinal))
        {
            _runAfter.Text = after;
        }
    }

    public void SetActive(bool active)
    {
        if (active != _active)
        {
            _active = active;
            if (_palette is not null && Icon is not null)
            {
                TextElement.SetForeground(_iconHost, active ? _palette.Foreground : _palette.TextMuted);
            }
        }
    }
}
