using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

public partial class LogoField
{
    private LogoFieldCanvas? _field;
    private Border? _fieldSurface;
    private Panel? _overlayRoot;
    private Border? _backdrop;
    private PresenceHost? _caseStudyHost;
    private Border? _caseStudyCard;
    private Border? _caseStudyMarkBadge;
    private LogoFieldMark? _caseStudyMark;
    private TextBlock? _caseStudyCompany;
    private Panel? _caseStudyMetricPanel;
    private TextBlock? _caseStudyMetricValue;
    private TextBlock? _caseStudyMetricLabel;
    private Panel? _caseStudyQuotePanel;
    private TextBlock? _caseStudyQuote;
    private TextBlock? _caseStudySummary;
    private Panel? _caseStudyAuthorRow;
    private Avatar? _caseStudyAvatar;
    private TextBlock? _caseStudyAuthorName;
    private TextBlock? _caseStudyAuthorRole;
    private TextBlock? _caseStudyPosition;
    private Border? _caseStudyUrlBadge;
    private TextBlock? _caseStudyUrlText;
    private Button? _closeButton;
    private Button? _previousButton;
    private Button? _nextButton;
    private SiteAnnouncer? _announcer;

    private TranslateTransform? _markFlightTranslate;
    private ScaleTransform? _markFlightScale;
    private MotionValue<Vector>? _markFlight;

    /// <summary>The magnetic grid canvas (internal for tests).</summary>
    internal LogoFieldCanvas? FieldCanvas => _field;

    /// <summary>The screen-reader live region announcer (internal for tests).</summary>
    internal SiteAnnouncer? Announcer => _announcer;

    /// <summary>The close button inside the case study card (internal for tests).</summary>
    internal Button? CloseButton => _closeButton;

    /// <summary>The previous case study button (internal for tests).</summary>
    internal Button? PreviousButton => _previousButton;

    /// <summary>The next case study button (internal for tests).</summary>
    internal Button? NextButton => _nextButton;

    /// <summary>The overlay presence host (internal for tests).</summary>
    internal PresenceHost? CaseStudyHost => _caseStudyHost;

    private void ApplyTemplateParts(INameScope nameScope)
    {
        if (_closeButton is not null)
        {
            _closeButton.Click -= OnCloseButtonClick;
        }
        if (_previousButton is not null)
        {
            _previousButton.Click -= OnPreviousButtonClick;
        }
        if (_nextButton is not null)
        {
            _nextButton.Click -= OnNextButtonClick;
        }
        if (_backdrop is not null)
        {
            _backdrop.PointerPressed -= OnBackdropPointerPressed;
        }
        if (_field is not null)
        {
            _field.FieldPointerEntered -= OnFieldPointerEntered;
            _field.FieldPointerMoved -= OnFieldPointerMoved;
            _field.FieldPointerExited -= OnFieldPointerExited;
            _field.SlotLayoutChanged -= OnFieldSlotLayoutChanged;
            _field.SetTiles([]);
        }

        _field = nameScope.Find<LogoFieldCanvas>(FieldPart);
        _fieldSurface = nameScope.Find<Border>(FieldSurfacePart);
        _overlayRoot = nameScope.Find<Panel>(OverlayRootPart);
        _backdrop = nameScope.Find<Border>(BackdropPart);
        _caseStudyHost = nameScope.Find<PresenceHost>(CaseStudyHostPart);
        _caseStudyCard = nameScope.Find<Border>(CaseStudyCardPart);
        _caseStudyMarkBadge = nameScope.Find<Border>("PART_CaseStudyMarkBadge");
        _caseStudyMark = nameScope.Find<LogoFieldMark>("PART_CaseStudyMark");
        _caseStudyCompany = nameScope.Find<TextBlock>("PART_CaseStudyCompany");
        _caseStudyMetricPanel = nameScope.Find<Panel>("PART_CaseStudyMetricPanel");
        _caseStudyMetricValue = nameScope.Find<TextBlock>("PART_CaseStudyMetricValue");
        _caseStudyMetricLabel = nameScope.Find<TextBlock>("PART_CaseStudyMetricLabel");
        _caseStudyQuotePanel = nameScope.Find<Panel>("PART_CaseStudyQuotePanel");
        _caseStudyQuote = nameScope.Find<TextBlock>("PART_CaseStudyQuote");
        _caseStudySummary = nameScope.Find<TextBlock>("PART_CaseStudySummary");
        _caseStudyAuthorRow = nameScope.Find<Panel>("PART_CaseStudyAuthorRow");
        _caseStudyAvatar = nameScope.Find<Avatar>("PART_CaseStudyAvatar");
        _caseStudyAuthorName = nameScope.Find<TextBlock>("PART_CaseStudyAuthorName");
        _caseStudyAuthorRole = nameScope.Find<TextBlock>("PART_CaseStudyAuthorRole");
        _caseStudyPosition = nameScope.Find<TextBlock>("PART_CaseStudyPosition");
        _caseStudyUrlBadge = nameScope.Find<Border>("PART_CaseStudyUrlBadge");
        _caseStudyUrlText = nameScope.Find<TextBlock>("PART_CaseStudyUrlText");
        _closeButton = nameScope.Find<Button>(CloseButtonPart);
        _previousButton = nameScope.Find<Button>(PreviousButtonPart);
        _nextButton = nameScope.Find<Button>(NextButtonPart);
        _announcer = nameScope.Find<SiteAnnouncer>(AnnouncerPart);

        if (_closeButton is not null)
        {
            _closeButton.Click += OnCloseButtonClick;
            AutomationProperties.SetName(_closeButton, "Close case study");
        }
        if (_previousButton is not null)
        {
            _previousButton.Click += OnPreviousButtonClick;
            AutomationProperties.SetName(_previousButton, "Previous case study");
        }
        if (_nextButton is not null)
        {
            _nextButton.Click += OnNextButtonClick;
            AutomationProperties.SetName(_nextButton, "Next case study");
        }
        if (_backdrop is not null)
        {
            _backdrop.PointerPressed += OnBackdropPointerPressed;
        }
        if (_field is not null)
        {
            _field.FieldPointerEntered += OnFieldPointerEntered;
            _field.FieldPointerMoved += OnFieldPointerMoved;
            _field.FieldPointerExited += OnFieldPointerExited;
            _field.SlotLayoutChanged += OnFieldSlotLayoutChanged;
        }
        if (_caseStudyMarkBadge is not null)
        {
            _markFlightScale = new ScaleTransform(1, 1);
            _markFlightTranslate = new TranslateTransform(0, 0);
            _caseStudyMarkBadge.RenderTransformOrigin = RelativePoint.Center;
            _caseStudyMarkBadge.RenderTransform = new TransformGroup
            {
                Children = { _markFlightScale, _markFlightTranslate }
            };
        }
    }

    private void RebuildTiles()
    {
        if (_field is null)
        {
            return;
        }
        foreach (var existing in _field.Tiles)
        {
            existing.Activated -= OnTileActivated;
            existing.FocusStateChanged -= OnTileFocusStateChanged;
        }

        var tiles = new List<LogoFieldTile>(_visibleItems.Count);
        var isDark = IsDarkTheme();
        for (var i = 0; i < _visibleItems.Count; i++)
        {
            var item = _visibleItems[i];
            var tile = new LogoFieldTile(item, i);
            tile.ApplyAppearance(ShowBrandColors, isDark, ReferenceEquals(item, SelectedItem));
            tile.Activated += OnTileActivated;
            tile.FocusStateChanged += OnTileFocusStateChanged;
            tiles.Add(tile);
        }

        _field.SetTiles(tiles);
        ResizePhysicsBodies(tiles.Count);
        if (_tabStopIndex < 0 || _tabStopIndex >= tiles.Count || !tiles[_tabStopIndex].IsFocusableTile)
        {
            _tabStopIndex = FindFirstFocusableIndex(tiles);
        }
        UpdateTabStops(_tabStopIndex);
        SyncActiveTileStates();
        UpdateFieldTargets();
    }

    private void RefreshTileAppearances()
    {
        if (_field is null)
        {
            return;
        }
        var isDark = IsDarkTheme();
        var tiles = _field.Tiles;
        for (var i = 0; i < tiles.Count; i++)
        {
            var tile = tiles[i];
            tile.ApplyAppearance(ShowBrandColors, isDark, ReferenceEquals(tile.Item, SelectedItem));
        }
    }

    private void RefreshTileForItem(LogoFieldItem item)
    {
        if (_field is null)
        {
            return;
        }
        var isDark = IsDarkTheme();
        var tiles = _field.Tiles;
        for (var i = 0; i < tiles.Count; i++)
        {
            if (ReferenceEquals(tiles[i].Item, item))
            {
                tiles[i].SyncFromItem(ShowBrandColors, isDark, ReferenceEquals(item, SelectedItem));
                break;
            }
        }
        if (_tabStopIndex < 0 || _tabStopIndex >= tiles.Count || !tiles[_tabStopIndex].IsFocusableTile)
        {
            UpdateTabStops(FindFirstFocusableIndex(tiles));
        }
    }

    private void UpdateTabStops(int activeIndex)
    {
        if (_field is null)
        {
            return;
        }
        var tiles = _field.Tiles;
        var resolved = activeIndex >= 0 && activeIndex < tiles.Count && tiles[activeIndex].IsFocusableTile
            ? activeIndex
            : FindFirstFocusableIndex(tiles);
        _tabStopIndex = resolved;
        for (var i = 0; i < tiles.Count; i++)
        {
            tiles[i].IsTabStop = i == resolved && tiles[i].IsFocusableTile;
        }
    }

    private void UpdateCaseStudyPresentation(LogoFieldItem? oldItem, LogoFieldItem? newItem, bool isInitial)
    {
        var open = newItem is not null;
        var wasOpen = oldItem is not null;

        IsCaseStudyOpen = open;
        PseudoClasses.Set(CaseStudyOpenPseudoClass, open);
        RefreshTileAppearances();
        UpdateFieldBackdropVisuals();
        SyncActiveTileStates();
        UpdateFieldTargets();
        if (open)
        {
            StartPhysicsIfFullMotion();
        }

        if (open && newItem is not null)
        {
            RefreshCaseStudyContent();
            if (_overlayRoot is not null)
            {
                _overlayRoot.IsHitTestVisible = true;
            }
            if (_backdrop is not null)
            {
                _backdrop.IsVisible = true;
            }
            if (_caseStudyHost is not null)
            {
                _caseStudyHost.IsPresent = true;
            }
            if (!isInitial)
            {
                PlayCaseStudyMarkFlight(newItem, wasOpen);
                var announcement = string.IsNullOrWhiteSpace(newItem.MetricValue)
                    ? $"{newItem.Name} case study opened"
                    : $"{newItem.Name} case study opened. {newItem.MetricValue} {newItem.MetricLabel}".Trim();
                _announcer?.Announce(announcement);
                if (!wasOpen && _closeButton is not null)
                {
                    _closeButton.Focus(BlockFocusModality.For(this));
                }
            }
        }
        else
        {
            // Restore focus to the originating logo tile BEFORE hiding the overlay so keyboard modality preserves :focus-visible.
            if (!isInitial && wasOpen)
            {
                var returnItem = _returnFocusItem ?? oldItem;
                if (_backdrop is not null)
                {
                    _backdrop.IsVisible = false;
                }
                if (_overlayRoot is not null)
                {
                    _overlayRoot.IsHitTestVisible = false;
                }
                FocusTileForItem(returnItem, BlockFocusModality.For(this));
                _announcer?.Announce("Case study closed");
            }
            else
            {
                if (_backdrop is not null)
                {
                    _backdrop.IsVisible = false;
                }
                if (_overlayRoot is not null)
                {
                    _overlayRoot.IsHitTestVisible = false;
                }
            }
            if (_caseStudyHost is not null)
            {
                _caseStudyHost.IsPresent = false;
            }
        }
    }

    private void RefreshCaseStudyContent()
    {
        var item = SelectedItem;
        if (item is null)
        {
            return;
        }
        var isDark = IsDarkTheme();
        var useBrand = ShowBrandColors && item.BrandColor.A > 0;
        var foregroundColor = ArcTokens.GetColor(this, ArcDesignTokenKind.Foreground);
        var accentColor = ArcTokens.GetColor(this, ArcDesignTokenKind.AccentStrong);
        var brandInk = useBrand ? item.BrandColor : foregroundColor;

        if (_caseStudyCard is not null)
        {
            AutomationProperties.SetName(_caseStudyCard, $"{item.Name} case study");
        }
        if (_caseStudyMark is not null)
        {
            _caseStudyMark.PathData = item.IconPath;
            _caseStudyMark.Fill = new ImmutableSolidColorBrush(brandInk);
        }
        if (_caseStudyMarkBadge is not null)
        {
            if (useBrand)
            {
                _caseStudyMarkBadge.Background = new ImmutableSolidColorBrush(ArcColor.WithOpacity(item.BrandColor, isDark ? 0.16 : 0.10));
                _caseStudyMarkBadge.BorderBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(item.BrandColor, isDark ? 0.38 : 0.24));
            }
            else
            {
                _caseStudyMarkBadge.ClearValue(Border.BackgroundProperty);
                _caseStudyMarkBadge.ClearValue(Border.BorderBrushProperty);
            }
        }
        if (_caseStudyCompany is not null)
        {
            _caseStudyCompany.Text = item.Name;
        }

        var hasMetric = !string.IsNullOrWhiteSpace(item.MetricValue) || !string.IsNullOrWhiteSpace(item.MetricLabel);
        if (_caseStudyMetricPanel is not null)
        {
            _caseStudyMetricPanel.IsVisible = hasMetric;
        }
        if (_caseStudyMetricValue is not null)
        {
            _caseStudyMetricValue.Text = item.MetricValue ?? string.Empty;
            _caseStudyMetricValue.IsVisible = !string.IsNullOrWhiteSpace(item.MetricValue);
            var metricColor = useBrand ? item.BrandColor : accentColor;
            if (metricColor.A > 0)
            {
                _caseStudyMetricValue.Foreground = new ImmutableSolidColorBrush(metricColor);
            }
            else
            {
                _caseStudyMetricValue.ClearValue(TextBlock.ForegroundProperty);
            }
        }
        if (_caseStudyMetricLabel is not null)
        {
            _caseStudyMetricLabel.Text = item.MetricLabel ?? string.Empty;
            _caseStudyMetricLabel.IsVisible = !string.IsNullOrWhiteSpace(item.MetricLabel);
        }

        var hasQuote = !string.IsNullOrWhiteSpace(item.Quote);
        if (_caseStudyQuotePanel is not null)
        {
            _caseStudyQuotePanel.IsVisible = hasQuote;
        }
        if (_caseStudyQuote is not null)
        {
            _caseStudyQuote.Text = hasQuote ? $"“{item.Quote}”" : string.Empty;
        }

        var hasSummary = !string.IsNullOrWhiteSpace(item.Summary);
        if (_caseStudySummary is not null)
        {
            _caseStudySummary.Text = item.Summary ?? string.Empty;
            _caseStudySummary.IsVisible = hasSummary;
        }

        var hasAuthor = !string.IsNullOrWhiteSpace(item.AuthorName);
        if (_caseStudyAuthorRow is not null)
        {
            _caseStudyAuthorRow.IsVisible = hasAuthor;
        }
        if (_caseStudyAvatar is not null)
        {
            _caseStudyAvatar.DisplayName = item.AuthorName;
        }
        if (_caseStudyAuthorName is not null)
        {
            _caseStudyAuthorName.Text = item.AuthorName ?? string.Empty;
        }
        if (_caseStudyAuthorRole is not null)
        {
            _caseStudyAuthorRole.Text = item.AuthorRole ?? string.Empty;
            _caseStudyAuthorRole.IsVisible = !string.IsNullOrWhiteSpace(item.AuthorRole);
        }

        var hasUrl = !string.IsNullOrWhiteSpace(item.Url);
        if (_caseStudyUrlBadge is not null)
        {
            _caseStudyUrlBadge.IsVisible = hasUrl;
        }
        if (_caseStudyUrlText is not null)
        {
            _caseStudyUrlText.Text = hasUrl ? FormatDisplayUrl(item.Url!) : string.Empty;
        }

        var stories = CollectCaseStudyItems();
        var pos = stories.IndexOf(item);
        var multiple = stories.Count > 1;
        if (_previousButton is not null)
        {
            _previousButton.IsEnabled = multiple;
        }
        if (_nextButton is not null)
        {
            _nextButton.IsEnabled = multiple;
        }
        if (_caseStudyPosition is not null)
        {
            _caseStudyPosition.IsVisible = stories.Count > 0 && pos >= 0;
            if (pos >= 0)
            {
                _caseStudyPosition.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:00} / {1:00}",
                    pos + 1,
                    stories.Count);
            }
        }
    }

    private void UpdateFieldBackdropVisuals()
    {
        if (_fieldSurface is null)
        {
            return;
        }
        if (IsCaseStudyOpen)
        {
            _fieldSurface.Effect = ArcMotion.IsFull(this) ? ArcBlur.Get(4.0) : null;
        }
        else
        {
            _fieldSurface.Effect = null;
        }
    }

    private void PlayCaseStudyMarkFlight(LogoFieldItem item, bool alreadyOpen)
    {
        if (_caseStudyMarkBadge is null || _markFlightTranslate is null || _markFlightScale is null)
        {
            return;
        }
        if (!ArcMotion.IsFull(this) || TopLevel.GetTopLevel(this) is null)
        {
            _markFlight?.Jump(default);
            _markFlightTranslate.X = 0;
            _markFlightTranslate.Y = 0;
            _markFlightScale.ScaleX = 1;
            _markFlightScale.ScaleY = 1;
            return;
        }

        // Compute an organic starting offset toward the source logo tile so the mark glides smoothly into the card header.
        Vector startOffset = new(0, alreadyOpen ? 8 : 16);
        if (!alreadyOpen && _field is not null && _fieldSurface is not null)
        {
            var tiles = _field.Tiles;
            for (var i = 0; i < tiles.Count; i++)
            {
                if (ReferenceEquals(tiles[i].Item, item))
                {
                    var slotCenter = tiles[i].Slot.Center;
                    var canvasCenter = new Point(_field.Bounds.Width * 0.5, _field.Bounds.Height * 0.5);
                    startOffset = new Vector(
                        Math.Clamp((slotCenter.X - canvasCenter.X) * 0.35, -140, 140),
                        Math.Clamp((slotCenter.Y - canvasCenter.Y) * 0.35, -80, 80));
                    break;
                }
            }
        }

        if (_markFlight is null)
        {
            _markFlight = new MotionValue<Vector>(this, default, MotionVectors.Vector);
            _markFlight.Changed += OnMarkFlightChanged;
        }
        _markFlight.Jump(startOffset);
        _ = _markFlight.AnimateTo(default, MotionSpec.Spring(ArcSpring.Morph));
    }

    private void OnMarkFlightChanged(Vector offset)
    {
        if (_markFlightTranslate is not null)
        {
            _markFlightTranslate.X = offset.X;
            _markFlightTranslate.Y = offset.Y;
        }
        if (_markFlightScale is not null)
        {
            var distance = Math.Sqrt(offset.X * offset.X + offset.Y * offset.Y);
            var scale = 1.0 - Math.Min(0.14, distance / 600.0);
            _markFlightScale.ScaleX = scale;
            _markFlightScale.ScaleY = scale;
        }
    }

    private void NavigateCaseStudy(int delta)
    {
        var stories = CollectCaseStudyItems();
        if (stories.Count < 2)
        {
            return;
        }
        var currentIndex = SelectedItem is not null ? stories.IndexOf(SelectedItem) : 0;
        if (currentIndex < 0)
        {
            currentIndex = 0;
        }
        var nextIndex = ((currentIndex + delta) % stories.Count + stories.Count) % stories.Count;
        var nextItem = stories[nextIndex];
        _returnFocusItem = nextItem;
        SetCurrentValue(SelectedItemProperty, nextItem);
    }

    private List<LogoFieldItem> CollectCaseStudyItems()
    {
        var list = new List<LogoFieldItem>(_visibleItems.Count);
        for (var i = 0; i < _visibleItems.Count; i++)
        {
            var item = _visibleItems[i];
            if (item.IsEnabled && item.HasCaseStudy)
            {
                list.Add(item);
            }
        }
        return list;
    }

    private void FocusTileForItem(LogoFieldItem? item, NavigationMethod method)
    {
        if (_field is null || item is null)
        {
            return;
        }
        var tiles = _field.Tiles;
        for (var i = 0; i < tiles.Count; i++)
        {
            if (ReferenceEquals(tiles[i].Item, item) && tiles[i].IsFocusableTile)
            {
                UpdateTabStops(i);
                tiles[i].Focus(method);
                return;
            }
        }
    }

    private bool IsDarkTheme() => ActualThemeVariant == ThemeVariant.Dark;

    private static string FormatDisplayUrl(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && !string.IsNullOrWhiteSpace(uri.Host))
        {
            return string.IsNullOrEmpty(uri.AbsolutePath) || uri.AbsolutePath == "/"
                ? uri.Host
                : $"{uri.Host}{uri.AbsolutePath}";
        }
        return url;
    }

    private void OnCloseButtonClick(object? sender, RoutedEventArgs e) => CloseCaseStudy();

    private void OnPreviousButtonClick(object? sender, RoutedEventArgs e) => NavigateCaseStudy(-1);

    private void OnNextButtonClick(object? sender, RoutedEventArgs e) => NavigateCaseStudy(1);

    private void OnBackdropPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            CloseCaseStudy();
            e.Handled = true;
        }
    }

    private void OnTileActivated(object? sender, EventArgs e)
    {
        if (sender is LogoFieldTile tile)
        {
            InvokeTile(tile);
        }
    }

    private void OnTileFocusStateChanged(object? sender, bool focused)
    {
        if (sender is LogoFieldTile tile)
        {
            OnTileFocusChanged(tile.Index, focused);
        }
    }

    private void OnFieldSlotLayoutChanged()
    {
        UpdateFieldTargets();
        StartPhysicsIfFullMotion();
    }
}
