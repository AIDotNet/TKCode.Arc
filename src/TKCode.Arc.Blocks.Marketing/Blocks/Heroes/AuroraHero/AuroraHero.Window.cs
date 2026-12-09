using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Avalonia.Threading;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// Frosted glass bezel stage around <see cref="AuroraProductWindow"/>: catches the rising aurora light along its
/// top rim via <see cref="AuroraGlassRimOverlay"/> and settles smoothly from a slight 3D tilt on load.
/// </summary>
internal sealed class AuroraHeroWindowStage : Panel
{
    private const double PerspectiveDepth = 2200;

    private readonly Rotate3DTransform _tilt = new() { Depth = PerspectiveDepth };
    private readonly MatrixTransform _scale = new();
    private readonly TranslateTransform _rise = new();
    private readonly TransformGroup _transform = new();
    private readonly Panel _bezelHost;
    private readonly Border _glassFrame;
    private readonly AuroraBottomFadeOverlay _bottomFade;
    private double _tiltAmount;
    private double _centerX;
    private bool _isHovered;

    public AuroraHeroWindowStage()
    {
        ClipToBounds = false;
        _transform.Children.Add(_tilt);
        _transform.Children.Add(_scale);
        _transform.Children.Add(_rise);

        ProductWindow = new AuroraProductWindow();
        RimOverlay = new AuroraGlassRimOverlay();
        RimOverlay.Bind(AuroraGlassRimOverlay.RimBaseBrushProperty, RimOverlay.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.GlassRimBase)));
        RimOverlay.Bind(AuroraGlassRimOverlay.RimPeakBrushProperty, RimOverlay.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.GlassRimPeak)));
        ArcTokens.Bind(RimOverlay, AuroraGlassRimOverlay.AccentBrushProperty, ArcDesignTokenKind.Accent);
        ArcTokens.Bind(RimOverlay, AuroraGlassRimOverlay.Series1BrushProperty, ArcDesignTokenKind.Series1);
        RimOverlay.BindCornerRadius(ArcDesignTokenKind.RadiusStep20);

        var innerHost = new Panel
        {
            Children = { ProductWindow }
        };

        var softShadow = new AuroraSoftShadow();

        _glassFrame = new Border
        {
            BorderThickness = new Thickness(1),
            Child = innerHost
        }.BindCornerRadius(ArcDesignTokenKind.RadiusStep20);
        _glassFrame.Bind(Border.PaddingProperty, _glassFrame.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.GlassBezelPadding)));
        _glassFrame.Bind(Border.BackgroundProperty, _glassFrame.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.GlassFrameFill)));
        _glassFrame.Bind(Border.BorderBrushProperty, _glassFrame.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.GlassFrameBorder)));

        // Place rim overlay inside a wrapper sharing the exact bezel transform so the rim tracks the 3D entrance tilt.
        // RenderTransform is attached only while tilted or rising so at-rest rendering avoids 3D perspective overhead.
        _bezelHost = new Panel
        {
            RenderTransformOrigin = new RelativePoint(0.5, 0, RelativeUnit.Relative),
            Children = { softShadow, _glassFrame, RimOverlay }
        };

        _bottomFade = new AuroraBottomFadeOverlay { IsVisible = false };
        _bottomFade.Bind(AuroraBottomFadeOverlay.FadeBrushProperty, _bottomFade.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.SkyTop)));

        Children.Add(_bezelHost);
        Children.Add(_bottomFade);
    }

    internal AuroraProductWindow ProductWindow { get; }

    internal AuroraGlassRimOverlay RimOverlay { get; }

    internal double TiltAngle => _tilt.AngleX;

    internal bool IsHovered => _isHovered;

    internal event Action<bool>? HoverChanged;

    internal void SetTilt(double amount)
    {
        _tiltAmount = Math.Clamp(amount, 0, 1);
        ApplyTransform();
    }

    internal void SetRise(double pixels)
    {
        _rise.Y = pixels;
        SyncBezelTransform();
    }

    internal void SetIntensity(double intensity)
    {
        RimOverlay.Intensity = intensity;
    }

    internal void SetBottomFade(bool enabled)
    {
        _bottomFade.IsVisible = enabled;
    }

    private void ApplyTransform()
    {
        _tilt.AngleX = 16.0 * _tiltAmount;
        var s = 1.0 - 0.045 * _tiltAmount;
        _scale.Matrix = Matrix.CreateTranslation(-_centerX, 0)
            * Matrix.CreateScale(s, s)
            * Matrix.CreateTranslation(_centerX, 0);
        SyncBezelTransform();
    }

    private void SyncBezelTransform()
    {
        var active = _tiltAmount > 1e-4 || Math.Abs(_rise.Y) > 1e-4;
        if (active)
        {
            if (!ReferenceEquals(_bezelHost.RenderTransform, _transform))
            {
                _bezelHost.RenderTransform = _transform;
            }
        }
        else if (_bezelHost.RenderTransform is not null)
        {
            _bezelHost.RenderTransform = null;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BoundsProperty && Bounds.Width > 0)
        {
            ProductWindow.UpdateContainerWidth(Bounds.Width);
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _centerX = finalSize.Width * 0.5;
        _tilt.CenterX = _centerX;
        _tilt.CenterY = 0;
        ApplyTransform();
        return base.ArrangeOverride(finalSize);
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (e.Pointer.Type == PointerType.Touch)
        {
            return;
        }
        SetHovered(true);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        SetHovered(false);
    }

    private void SetHovered(bool hovered)
    {
        if (_isHovered == hovered)
        {
            return;
        }
        _isHovered = hovered;
        HoverChanged?.Invoke(hovered);
    }
}

/// <summary>
/// Layered soft elevation shadow behind the frosted glass bezel of <see cref="AuroraHeroWindowStage"/>:
/// draws five cached translucent rounded rectangles instead of running a full-resolution 48–55px BoxShadow
/// Gaussian blur with a Difference clip on every frame.
/// </summary>
internal sealed class AuroraSoftShadow : Control
{
    private static readonly (double OffsetY, double Expand, double RadiusAdd, double LightAlpha, double DarkAlpha)[] s_layers =
    [
        (22, 26, 20, 0.025, 0.085),
        (16, 17, 14, 0.035, 0.115),
        (10, 10, 9,  0.045, 0.145),
        (4,  4,  4,  0.050, 0.165),
        (1,  1,  1,  0.040, 0.120)
    ];

    private readonly IImmutableSolidColorBrush?[] _brushes = new IImmutableSolidColorBrush?[s_layers.Length];
    private bool _brushesBuilt;
    private bool _brushesDark;

    static AuroraSoftShadow()
    {
        IsHitTestVisibleProperty.OverrideDefaultValue<AuroraSoftShadow>(false);
        ClipToBoundsProperty.OverrideDefaultValue<AuroraSoftShadow>(false);
    }

    public AuroraSoftShadow()
    {
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        ActualThemeVariantChanged += (_, _) =>
        {
            _brushesBuilt = false;
            InvalidateVisual();
        };
    }

    private void EnsureBrushes()
    {
        var isDark = ActualThemeVariant == ThemeVariant.Dark;
        if (_brushesBuilt && _brushesDark == isDark)
        {
            return;
        }
        _brushesBuilt = true;
        _brushesDark = isDark;
        for (var i = 0; i < s_layers.Length; i++)
        {
            var alpha = isDark ? s_layers[i].DarkAlpha : s_layers[i].LightAlpha;
            _brushes[i] = new ImmutableSolidColorBrush(Color.FromArgb((byte)Math.Round(alpha * 255), 0, 0, 0));
        }
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }
        EnsureBrushes();
        for (var i = 0; i < s_layers.Length; i++)
        {
            if (_brushes[i] is not { } brush)
            {
                continue;
            }
            var layer = s_layers[i];
            var rect = new Rect(
                -layer.Expand,
                layer.OffsetY - layer.Expand * 0.4,
                size.Width + layer.Expand * 2,
                size.Height + layer.Expand * 1.4);
            var radius = 20 + layer.RadiusAdd;
            context.DrawRectangle(brush, null, rect, radius, radius);
        }
    }
}

/// <summary>
/// Lightweight bottom fade overlay for <see cref="AuroraHeroWindowStage"/>: draws a single cached linear gradient
/// over the bottom strip instead of putting an <see cref="Visual.OpacityMask"/> SaveLayer around the entire window.
/// </summary>
internal sealed class AuroraBottomFadeOverlay : Control
{
    public static readonly StyledProperty<IBrush?> FadeBrushProperty =
        AvaloniaProperty.Register<AuroraBottomFadeOverlay, IBrush?>(nameof(FadeBrush));

    private IImmutableBrush? _cachedBrush;
    private Color _cachedColor;
    private bool _cachedDark;

    static AuroraBottomFadeOverlay()
    {
        IsHitTestVisibleProperty.OverrideDefaultValue<AuroraBottomFadeOverlay>(false);
        AffectsRender<AuroraBottomFadeOverlay>(FadeBrushProperty);
    }

    public AuroraBottomFadeOverlay()
    {
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        ActualThemeVariantChanged += (_, _) =>
        {
            _cachedBrush = null;
            InvalidateVisual();
        };
    }

    public IBrush? FadeBrush { get => GetValue(FadeBrushProperty); set => SetValue(FadeBrushProperty, value); }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }
        var isDark = ActualThemeVariant == ThemeVariant.Dark;
        var color = FadeBrush is ISolidColorBrush solid
            ? solid.Color
            : isDark ? Color.Parse("#060812") : Color.Parse("#F5F7FC");
        if (_cachedBrush is null || _cachedColor != color || _cachedDark != isDark)
        {
            _cachedColor = color;
            _cachedDark = isDark;
            _cachedBrush = new ImmutableLinearGradientBrush(
            [
                new ImmutableGradientStop(0.0, ArcColor.WithOpacity(color, 0)),
                new ImmutableGradientStop(1.0, ArcColor.WithOpacity(color, 0.85))
            ],
                1, null, null, GradientSpreadMethod.Pad,
                new RelativePoint(0.5, 0, RelativeUnit.Relative),
                new RelativePoint(0.5, 1, RelativeUnit.Relative));
        }
        var top = size.Height * 0.84;
        context.FillRectangle(_cachedBrush, new Rect(0, top, size.Width, size.Height - top));
    }
}

/// <summary>
/// Live interactive 3-pane triage product application rendered inside the frosted glass bezel:
/// macOS chrome bar with live routing status + <see cref="AnimatedCounter"/>, workspace &amp; teams sidebar,
/// capped live triage inbox with <see cref="GlidingIndicator"/> selection highlight, and selected-issue detail pane
/// with reading <see cref="Skeleton"/>, <see cref="TextShimmer"/>, and staggered routing reasons.
/// </summary>
internal sealed class AuroraProductWindow : Border
{
    private const double DetailBreakpoint = 860;
    private const double SidebarBreakpoint = 620;
    private const double PulseFrameSeconds = 1d / 20;

    private readonly TextBlock _windowTitleText;
    private readonly TextBlock _workspaceNameText;
    private readonly TextBlock _workspaceMarkText;
    private readonly Border _statusPill;
    private readonly Border _liveDot;
    private readonly TextBlock _statusLabel;
    private readonly StackPanel _statusGroup;
    private readonly AnimatedCounter _routedCounter;
    private readonly TextBlock _inboxCountText;
    private readonly TextBlock _listStateText;
    private readonly Border _sidebar;
    private readonly StackPanel _teamsPanel;
    private readonly Grid _bodyGrid;
    private readonly Panel _listHost;
    private readonly GlidingIndicator _selectionGlow;
    private readonly StackPanel _rowsPanel;
    private readonly Border _detailPane;
    private readonly StackPanel _detailContent;
    private readonly List<AuroraTriageRow> _rows = new();
    private readonly ListKeyboardNavigator _navigator;
    private readonly LiveLoop _pulseLoop;

    private IReadOnlyList<AuroraHeroTriageItem> _items = [];
    private AuroraHeroTriageItem? _selectedItem;
    private string? _highlightedTeam;
    private bool _isSidebarVisible = true;
    private bool _isDetailVisible = true;
    private bool _widthInitialized;
    private bool _isLiveRunning;
    private bool _isPausedByHover;
    private double _pulsePhase;
    private double _pulseSinceDraw;
    private IDisposable? _liveDotBinding;

    public AuroraProductWindow()
    {
        ClipToBounds = true;
        this.BindCornerRadius(ArcDesignTokenKind.RadiusStep14);
        ArcTokens.Bind(this, BorderThicknessProperty, ArcDesignTokenKind.EdgeThickness);
        ArcTokens.Bind(this, BorderBrushProperty, ArcDesignTokenKind.BorderSubtle);
        Bind(BackgroundProperty, this.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.WindowSurface)));
        Bind(MinHeightProperty, this.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.WindowMinHeight)));
        AutomationProperties.SetControlTypeOverride(this, AutomationControlType.Group);

        _navigator = new ListKeyboardNavigator(
            () => _rows.Count,
            i => i >= 0 && i < _rows.Count && _rows[i].IsInteractive,
            i => i >= 0 && i < _rows.Count ? _rows[i].IssueTitle : null);

        // Chrome bar: traffic lights, product title, live auto-routing status + AnimatedCounter.
        var trafficLights = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 7,
            VerticalAlignment = VerticalAlignment.Center
        };
        for (var i = 0; i < 3; i++)
        {
            var dot = new Border { Width = 10, Height = 10 }.BindCornerRadius(ArcDesignTokenKind.RadiusPill);
            dot.Bind(BackgroundProperty, dot.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.WindowLight)));
            trafficLights.Children.Add(dot);
        }

        _windowTitleText = CreateText(AuroraHeroDefaults.WindowTitle, ArcDesignTokenKind.Foreground, ArcDesignTokenKind.TypeSM, isMedium: true);
        _windowTitleText.VerticalAlignment = VerticalAlignment.Center;
        var slash = CreateText("/", ArcDesignTokenKind.TextMuted, ArcDesignTokenKind.TypeSM);
        slash.VerticalAlignment = VerticalAlignment.Center;
        var viewName = CreateText("Triage", ArcDesignTokenKind.TextSecondary, ArcDesignTokenKind.TypeSM);
        viewName.VerticalAlignment = VerticalAlignment.Center;

        var titleGroup = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16, 0, 0, 0),
            Children = { _windowTitleText, slash, viewName }
        };

        var leftChrome = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { trafficLights, titleGroup }
        };

        _liveDot = new Border
        {
            Width = 7,
            Height = 7,
            VerticalAlignment = VerticalAlignment.Center
        }.BindCornerRadius(ArcDesignTokenKind.RadiusPill);
        _liveDotBinding = ArcTokens.Bind(_liveDot, Border.BackgroundProperty, ArcDesignTokenKind.Success);

        _statusLabel = CreateText("Auto-routing", ArcDesignTokenKind.TextSecondary, ArcDesignTokenKind.TypeXS, isMedium: true);
        _statusLabel.VerticalAlignment = VerticalAlignment.Center;

        _statusPill = new Border
        {
            Padding = new Thickness(9, 4),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { _liveDot, _statusLabel }
            }
        }.BindCornerRadius(ArcDesignTokenKind.RadiusPill);
        ArcTokens.Bind(_statusPill, BackgroundProperty, ArcDesignTokenKind.Surface);
        ArcTokens.Bind(_statusPill, BorderBrushProperty, ArcDesignTokenKind.BorderSubtle);
        ArcTokens.Bind(_statusPill, BorderThicknessProperty, ArcDesignTokenKind.EdgeThickness);

        _routedCounter = new AnimatedCounter
        {
            Value = AuroraHeroDefaults.InitialRoutedToday,
            Label = "Issues routed today",
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 12
        };
        ArcTokens.Bind(_routedCounter, TemplatedControl.ForegroundProperty, ArcDesignTokenKind.Foreground);
        ArcTokens.Bind(_routedCounter, TemplatedControl.FontWeightProperty, ArcDesignTokenKind.WeightMedium);

        var routedSuffix = CreateText("routed today", ArcDesignTokenKind.TextMuted, ArcDesignTokenKind.TypeXS);
        routedSuffix.VerticalAlignment = VerticalAlignment.Center;

        var counterPill = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _routedCounter, routedSuffix }
        };

        _statusGroup = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _statusPill, counterPill }
        };
        DockPanel.SetDock(_statusGroup, Dock.Right);

        var chromeBar = new Border
        {
            Height = 44,
            Padding = new Thickness(16, 0),
            Child = new DockPanel { Children = { _statusGroup, leftChrome } }
        };
        ArcTokens.Bind(chromeBar, BorderThicknessProperty, ArcDesignTokenKind.EdgeThicknessBottom);
        ArcTokens.Bind(chromeBar, BorderBrushProperty, ArcDesignTokenKind.BorderSubtle);
        chromeBar.Bind(BackgroundProperty, chromeBar.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.WindowChromeFill)));

        // Left Sidebar: workspace header, nav items, and live teams roster.
        _workspaceMarkText = CreateText("T", ArcDesignTokenKind.Background, ArcDesignTokenKind.TypeXS, isMedium: true);
        _workspaceMarkText.HorizontalAlignment = HorizontalAlignment.Center;
        _workspaceMarkText.VerticalAlignment = VerticalAlignment.Center;
        var markBox = new Border { Width = 22, Height = 22, Child = _workspaceMarkText }.BindCornerRadius(ArcDesignTokenKind.RadiusStep6);
        ArcTokens.Bind(markBox, BackgroundProperty, ArcDesignTokenKind.Foreground);

        _workspaceNameText = CreateText(AuroraHeroDefaults.WorkspaceName, ArcDesignTokenKind.Foreground, ArcDesignTokenKind.TypeSM, isMedium: true);
        _workspaceNameText.VerticalAlignment = VerticalAlignment.Center;
        _workspaceNameText.Margin = new Thickness(9, 0);
        var chev = CreateGlyph(ArcIcons.ChevronsUpDown, 13, ArcDesignTokenKind.TextMuted);
        DockPanel.SetDock(markBox, Dock.Left);
        DockPanel.SetDock(chev, Dock.Right);
        var workspaceRow = new DockPanel
        {
            Margin = new Thickness(6, 2, 6, 12),
            Children = { markBox, chev, _workspaceNameText }
        };

        _inboxCountText = CreateText("5", ArcDesignTokenKind.TextSecondary, ArcDesignTokenKind.TypeXS, isMedium: true);
        _inboxCountText.VerticalAlignment = VerticalAlignment.Center;
        var navStack = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                BuildNavItem("Triage", ArcIcons.Inbox, isActive: true, trailing: _inboxCountText),
                BuildNavItem("My issues", ArcIcons.CircleDot, isActive: false),
                BuildNavItem("Views", ArcIcons.Layers, isActive: false)
            }
        };

        var teamsHeader = CreateText("Teams", ArcDesignTokenKind.TextMuted, ArcDesignTokenKind.TypeXS, isMedium: true);
        teamsHeader.Margin = new Thickness(8, 18, 8, 6);
        _teamsPanel = new StackPanel { Spacing = 2 };

        _sidebar = new Border
        {
            Padding = new Thickness(12, 14),
            Child = new StackPanel
            {
                Children = { workspaceRow, navStack, teamsHeader, _teamsPanel }
            }
        };
        _sidebar.Bind(WidthProperty, _sidebar.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.SidebarWidth)));
        ArcTokens.Bind(_sidebar, BorderThicknessProperty, ArcDesignTokenKind.EdgeThicknessRight);
        ArcTokens.Bind(_sidebar, BorderBrushProperty, ArcDesignTokenKind.BorderSubtle);
        _sidebar.Bind(BackgroundProperty, _sidebar.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.WindowSidebarFill)));

        // Center Triage List pane.
        var listTitle = CreateText("Incoming triage", ArcDesignTokenKind.Foreground, ArcDesignTokenKind.TypeSM, isMedium: true);
        listTitle.VerticalAlignment = VerticalAlignment.Center;
        _listStateText = CreateText("Live queue", ArcDesignTokenKind.TextMuted, ArcDesignTokenKind.TypeXS);
        _listStateText.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(_listStateText, Dock.Right);
        var listHeader = new Border
        {
            Padding = new Thickness(16, 11),
            Child = new DockPanel { Children = { _listStateText, listTitle } }
        };
        ArcTokens.Bind(listHeader, BorderThicknessProperty, ArcDesignTokenKind.EdgeThicknessBottom);
        ArcTokens.Bind(listHeader, BorderBrushProperty, ArcDesignTokenKind.BorderSubtle);

        _selectionGlow = new GlidingIndicator
        {
            StrokeThickness = 1,
            Spring = ArcSpring.Morph
        }.BindCornerRadius(ArcDesignTokenKind.RadiusStep10);
        _selectionGlow.Bind(GlidingIndicator.FillProperty, _selectionGlow.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.RowSelectedFill)));
        _selectionGlow.Bind(GlidingIndicator.StrokeProperty, _selectionGlow.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.RowSelectedBorder)));

        _rowsPanel = new StackPanel { Spacing = 2 };
        _rowsPanel.SizeChanged += (_, _) => UpdateSelectionGlow(animate: false);

        _listHost = new Panel
        {
            Margin = new Thickness(8, 8, 8, 12),
            Children = { _selectionGlow, _rowsPanel }
        };

        var listPane = new DockPanel();
        DockPanel.SetDock(listHeader, Dock.Top);
        listPane.Children.Add(listHeader);
        listPane.Children.Add(_listHost);

        // Right Detail Pane (visible >= 860px).
        _detailContent = new StackPanel { Spacing = 14 };
        _detailPane = new Border
        {
            Padding = new Thickness(18, 16),
            Child = _detailContent
        };
        _detailPane.Bind(WidthProperty, _detailPane.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.DetailPaneWidth)));
        ArcTokens.Bind(_detailPane, BorderThicknessProperty, ArcDesignTokenKind.EdgeThicknessLeft);
        ArcTokens.Bind(_detailPane, BorderBrushProperty, ArcDesignTokenKind.BorderSubtle);
        _detailPane.Bind(BackgroundProperty, _detailPane.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.WindowDetailFill)));
        AutomationProperties.SetName(_detailPane, "Selected issue");
        AutomationProperties.SetControlTypeOverride(_detailPane, AutomationControlType.Pane);

        _bodyGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto")
        };
        Grid.SetColumn(_sidebar, 0);
        Grid.SetColumn(listPane, 1);
        Grid.SetColumn(_detailPane, 2);
        _bodyGrid.Children.Add(_sidebar);
        _bodyGrid.Children.Add(listPane);
        _bodyGrid.Children.Add(_detailPane);

        var rootDock = new DockPanel();
        DockPanel.SetDock(chromeBar, Dock.Top);
        rootDock.Children.Add(chromeBar);
        rootDock.Children.Add(_bodyGrid);
        Child = rootDock;

        // Subtle pulse on the live status dot (uses Core LiveLoop + ArcBusyPulse, throttled to 20 fps).
        _pulseLoop = new LiveLoop(_liveDot, seconds =>
        {
            _pulseSinceDraw += seconds;
            if (_pulseSinceDraw < PulseFrameSeconds)
            {
                return true;
            }
            _pulsePhase = ArcBusyPulse.Advance(_pulsePhase, _pulseSinceDraw);
            _pulseSinceDraw = 0;
            _liveDot.Opacity = ArcBusyPulse.Opacity(_pulsePhase);
            return true;
        }) { MinimumLevel = ArcMotionLevel.Reduced };
        _pulseLoop.RunningChanged += running =>
        {
            if (!running)
            {
                _pulsePhase = 0;
                _pulseSinceDraw = 0;
                _liveDot.Opacity = 1;
            }
        };

        ActualThemeVariantChanged += (_, _) => RebuildAll(animateTopDrop: false, animateReasons: false);
    }

    internal bool IsSidebarVisible => _isSidebarVisible;

    internal bool IsDetailVisible => _isDetailVisible;

    internal bool IsAutoRoutingBadgeVisible => _statusGroup.IsVisible;

    internal int VisibleRowCount => _rows.Count;

    internal IReadOnlyList<AuroraTriageRow> Rows => _rows;

    internal AnimatedCounter RoutedCounter => _routedCounter;

    internal event Action<AuroraHeroTriageItem>? ItemSelected;

    internal void SetChromeMetadata(string? windowTitle, string? workspaceName)
    {
        var product = string.IsNullOrWhiteSpace(windowTitle) ? AuroraHeroDefaults.WindowTitle : windowTitle.Trim();
        var workspace = string.IsNullOrWhiteSpace(workspaceName) ? AuroraHeroDefaults.WorkspaceName : workspaceName.Trim();
        _windowTitleText.Text = product;
        _workspaceNameText.Text = workspace;
        _workspaceMarkText.Text = workspace.Length > 0 ? char.ToUpperInvariant(workspace[0]).ToString() : "T";
        AutomationProperties.SetName(this, product);
    }

    internal void SetRoutedCount(int count)
    {
        _routedCounter.Value = Math.Max(0, count);
    }

    internal void SetLiveState(bool isRunning, bool isHovered)
    {
        _isLiveRunning = isRunning;
        _isPausedByHover = isHovered;
        if (isHovered)
        {
            _statusLabel.Text = "Paused";
            _listStateText.Text = "Paused on hover";
            SetLiveDotToken(ArcDesignTokenKind.Warning);
            _pulseLoop.Stop();
        }
        else if (isRunning)
        {
            _statusLabel.Text = "Auto-routing";
            _listStateText.Text = "Live queue";
            SetLiveDotToken(ArcDesignTokenKind.Success);
            _pulseLoop.Start();
        }
        else
        {
            _statusLabel.Text = "Auto-routing";
            _listStateText.Text = "Ready";
            SetLiveDotToken(ArcDesignTokenKind.TextMuted);
            _pulseLoop.Stop();
        }
    }

    private void SetLiveDotToken(ArcDesignTokenKind token)
    {
        _liveDotBinding?.Dispose();
        _liveDotBinding = ArcTokens.Bind(_liveDot, Border.BackgroundProperty, token);
    }

    internal void UpdateContainerWidth(double width)
    {
        if (width <= 0)
        {
            return;
        }
        var showDetail = width >= DetailBreakpoint;
        var showSidebar = width >= SidebarBreakpoint;
        var changed = showDetail != _isDetailVisible || showSidebar != _isSidebarVisible;
        if (_widthInitialized && !changed)
        {
            return;
        }
        _widthInitialized = true;
        _isDetailVisible = showDetail;
        _isSidebarVisible = showSidebar;
        _detailPane.IsVisible = showDetail;
        _sidebar.IsVisible = showSidebar;
        _statusGroup.IsVisible = showSidebar;
        if (changed)
        {
            RebuildRows(animateTopDrop: false);
            if (!showDetail)
            {
                _selectionGlow.Hide(animate: false);
            }
            else
            {
                ScheduleSelectionGlow(animate: false);
            }
        }
    }

    internal void SetItems(
        IReadOnlyList<AuroraHeroTriageItem> items,
        AuroraHeroTriageItem? selectedItem,
        IReadOnlyList<AuroraTeamSummary> teams,
        string? highlightedTeam,
        bool animateTopDrop,
        bool animateReasons)
    {
        _items = items;
        _selectedItem = selectedItem;
        _highlightedTeam = highlightedTeam;
        _inboxCountText.Text = items.Count.ToString();
        RebuildRows(animateTopDrop);
        RebuildTeams(teams);
        RebuildDetail(animateReasons);
    }

    internal void UpdateSelection(AuroraHeroTriageItem? selectedItem, bool animateReasons)
    {
        _selectedItem = selectedItem;
        var isDark = ActualThemeVariant == ThemeVariant.Dark;
        for (var i = 0; i < _rows.Count && i < _items.Count; i++)
        {
            var item = _items[i];
            _rows[i].BindItem(item, ReferenceEquals(item, _selectedItem), !_isSidebarVisible, _isDetailVisible, isDark);
        }
        ScheduleSelectionGlow(animate: true);
        RebuildDetail(animateReasons);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SetLiveState(_isLiveRunning, _isPausedByHover);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _pulseLoop.Stop();
        _liveDotBinding?.Dispose();
        _liveDotBinding = null;
    }

    private void RebuildAll(bool animateTopDrop, bool animateReasons)
    {
        RebuildRows(animateTopDrop);
        RebuildDetail(animateReasons);
    }

    private void RebuildRows(bool animateTopDrop)
    {
        var isDark = ActualThemeVariant == ThemeVariant.Dark;
        var compact = !_isSidebarVisible;
        var interactive = _isDetailVisible;
        var count = Math.Min(_items.Count, AuroraHeroDefaults.MaxVisibleRows);

        while (_rows.Count > count)
        {
            var last = _rows[^1];
            last.Activated -= OnRowActivated;
            last.NavigationRequested -= OnRowNavigation;
            _rows.RemoveAt(_rows.Count - 1);
            _rowsPanel.Children.Remove(last);
        }

        while (_rows.Count < count)
        {
            var row = new AuroraTriageRow();
            row.Activated += OnRowActivated;
            row.NavigationRequested += OnRowNavigation;
            _rows.Add(row);
            _rowsPanel.Children.Add(row);
        }

        for (var i = 0; i < count; i++)
        {
            var item = _items[i];
            var isSelected = ReferenceEquals(item, _selectedItem);
            _rows[i].BindItem(item, isSelected, compact, interactive, isDark);
        }

        if (animateTopDrop && _rows.Count > 0)
        {
            _rows[0].PlayDropIn();
        }

        ScheduleSelectionGlow(animate: true);
    }

    private void RebuildTeams(IReadOnlyList<AuroraTeamSummary> teams)
    {
        _teamsPanel.Children.Clear();
        var isDark = ActualThemeVariant == ThemeVariant.Dark;
        for (var i = 0; i < teams.Count; i++)
        {
            var team = teams[i];
            var isHighlighted = !string.IsNullOrEmpty(_highlightedTeam)
                && string.Equals(team.Name, _highlightedTeam, StringComparison.OrdinalIgnoreCase);

            var dot = new Border
            {
                Width = 8,
                Height = 8,
                VerticalAlignment = VerticalAlignment.Center,
                Background = new ImmutableSolidColorBrush(AuroraHeroDefaults.TeamDotColor(team.Hue, isDark))
            }.BindCornerRadius(ArcDesignTokenKind.RadiusPill);

            var nameText = CreateText(team.Name,
                isHighlighted ? ArcDesignTokenKind.Foreground : ArcDesignTokenKind.TextSecondary,
                ArcDesignTokenKind.TypeSM,
                isMedium: isHighlighted);
            nameText.VerticalAlignment = VerticalAlignment.Center;

            var countText = CreateText(team.Count.ToString(),
                isHighlighted ? ArcDesignTokenKind.Accent : ArcDesignTokenKind.TextMuted,
                ArcDesignTokenKind.TypeXS,
                isMedium: isHighlighted);
            countText.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(countText, Dock.Right);

            var left = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 9,
                Children = { dot, nameText }
            };

            var row = new Border
            {
                Padding = new Thickness(8, 5),
                Child = new DockPanel { Children = { countText, left } }
            }.BindCornerRadius(ArcDesignTokenKind.RadiusStep8);
            if (isHighlighted)
            {
                ArcTokens.Bind(row, BackgroundProperty, ArcDesignTokenKind.AccentSubtle);
            }
            _teamsPanel.Children.Add(row);
        }
    }

    private void RebuildDetail(bool animateReasons)
    {
        _detailContent.Children.Clear();
        if (_selectedItem is not { } item)
        {
            _detailContent.Children.Add(CreateText("Select an issue to inspect routing details.", ArcDesignTokenKind.TextMuted, ArcDesignTokenKind.TypeSM));
            return;
        }

        var isDark = ActualThemeVariant == ThemeVariant.Dark;

        if (!item.IsRouted)
        {
            // Analyzing state: shimmering status + reading skeleton.
            var shimmerRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    CreateGlyph(ArcIcons.Sparkles, 14, ArcDesignTokenKind.Accent),
                    CreateShimmer("Routing incoming report...", ArcDesignTokenKind.TypeXS, isMedium: true)
                }
            };
            var title = CreateText(item.Title, ArcDesignTokenKind.Foreground, ArcDesignTokenKind.TypeBase, isMedium: true);
            title.TextWrapping = TextWrapping.Wrap;

            var readingSub = CreateShimmer("Reading stack trace and code owners", ArcDesignTokenKind.TypeXS, isMedium: false);
            var skeleton = new Skeleton
            {
                Lines = 3,
                IsAvatarVisible = true,
                IsLoading = true,
                Label = "Analyzing incoming report"
            };

            _detailContent.Children.Add(shimmerRow);
            _detailContent.Children.Add(title);
            _detailContent.Children.Add(readingSub);
            _detailContent.Children.Add(skeleton);
            return;
        }

        // Routed state: issue key, badges, title, team + owner metadata, and staggered reasons.
        var keyText = CreateText(item.Key, ArcDesignTokenKind.TextMuted, ArcDesignTokenKind.TypeXS, isMedium: true);
        ArcTokens.Bind(keyText, TextBlock.FontFamilyProperty, ArcDesignTokenKind.MonoFontFamily);
        keyText.VerticalAlignment = VerticalAlignment.Center;

        var routedBadge = new Badge
        {
            Tone = BadgeTone.Success,
            Size = BadgeSize.Small,
            Content = item.Status,
            Icon = new ArcGlyph { Data = ArcIcons.Check, Size = 12, StrokeThickness = 2 }
        };

        var priorityBadge = new Badge
        {
            Tone = AuroraHeroDefaults.PriorityTone(item.Priority),
            Size = BadgeSize.Small,
            Content = item.Priority
        };

        var metaHead = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { keyText, routedBadge, priorityBadge }
        };

        var issueTitle = CreateText(item.Title, ArcDesignTokenKind.Foreground, ArcDesignTokenKind.TypeBase, isMedium: true);
        issueTitle.TextWrapping = TextWrapping.Wrap;

        var teamHue = AuroraHeroDefaults.ResolveTeamHue(item.Team);
        var teamDot = new Border
        {
            Width = 8,
            Height = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Background = new ImmutableSolidColorBrush(AuroraHeroDefaults.TeamDotColor(teamHue, isDark))
        }.BindCornerRadius(ArcDesignTokenKind.RadiusPill);
        var teamValue = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 7,
            Children = { teamDot, CreateText(item.Team, ArcDesignTokenKind.Foreground, ArcDesignTokenKind.TypeSM, isMedium: true) }
        };

        var ownerAvatar = new Avatar
        {
            DisplayName = AuroraHeroDefaults.FormatAvatarDisplayName(item),
            Size = AvatarSize.Small
        };
        var ownerLabel = !string.IsNullOrWhiteSpace(item.AssigneeName)
            ? item.AssigneeName
            : item.AssigneeInitials;
        var ownerText = CreateText(ownerLabel, ArcDesignTokenKind.Foreground, ArcDesignTokenKind.TypeSM, isMedium: true);
        ownerText.VerticalAlignment = VerticalAlignment.Center;
        var ownerValue = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { ownerAvatar, ownerText }
        };

        var filedValue = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                CreateGlyph(ArcIcons.Clock, 13, ArcDesignTokenKind.TextMuted),
                CreateText(item.Timestamp, ArcDesignTokenKind.TextSecondary, ArcDesignTokenKind.TypeSM)
            }
        };

        var metaGrid = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                BuildMetaRow("Team", teamValue),
                BuildMetaRow("Owner", ownerValue),
                BuildMetaRow("Filed", filedValue)
            }
        };

        var metaCard = new Border
        {
            Padding = new Thickness(12, 11),
            Child = metaGrid
        }.BindCornerRadius(ArcDesignTokenKind.RadiusStep10);
        ArcTokens.Bind(metaCard, BackgroundProperty, ArcDesignTokenKind.Surface);
        ArcTokens.Bind(metaCard, BorderBrushProperty, ArcDesignTokenKind.BorderSubtle);
        ArcTokens.Bind(metaCard, BorderThicknessProperty, ArcDesignTokenKind.EdgeThickness);

        var reasonsHeader = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                CreateGlyph(ArcIcons.Sparkles, 13, ArcDesignTokenKind.Accent),
                CreateText("Why it routed here", ArcDesignTokenKind.TextSecondary, ArcDesignTokenKind.TypeXS, isMedium: true)
            }
        };

        var reasonsList = new StackPanel { Spacing = 8 };
        var reasons = AuroraHeroDefaults.ResolveReasons(item);
        var fullMotion = animateReasons && ArcMotion.IsFull(this) && VisualRoot is not null;
        var reducedMotion = animateReasons && ArcMotion.GetEffectiveLevel(this) == ArcMotionLevel.Reduced && VisualRoot is not null;

        for (var i = 0; i < reasons.Count; i++)
        {
            var reasonRow = BuildReasonRow(reasons[i]);
            reasonsList.Children.Add(reasonRow);
            if (fullMotion || reducedMotion)
            {
                AnimateReasonLine(reasonRow, i, fullMotion);
            }
        }

        _detailContent.Children.Add(metaHead);
        _detailContent.Children.Add(issueTitle);
        _detailContent.Children.Add(metaCard);
        _detailContent.Children.Add(reasonsHeader);
        _detailContent.Children.Add(reasonsList);
    }

    private void AnimateReasonLine(Control line, int index, bool fullMotion)
    {
        var delay = TimeSpan.FromMilliseconds(index * 65);
        var translate = fullMotion ? new TranslateTransform(0, 8) : null;
        line.Opacity = 0;
        if (translate is not null)
        {
            line.RenderTransform = translate;
        }
        var motion = new MotionValue<double>(line, 0, MotionVectors.Double);
        motion.Changed += v =>
        {
            var clamped = Math.Clamp(v, 0, 1);
            line.Opacity = clamped;
            if (translate is not null)
            {
                if (clamped >= 0.995)
                {
                    line.RenderTransform = null;
                }
                else
                {
                    translate.Y = 8.0 * (1.0 - clamped);
                }
            }
        };
        var spec = fullMotion
            ? MotionSpec.Tween(ArcMotionPresets.Standard, ArcEasings.Enter, delay)
            : MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Standard, delay);
        _ = motion.AnimateTo(1, spec);
    }

    private void OnRowActivated(AuroraTriageRow row)
    {
        if (row.Item is { } item)
        {
            ItemSelected?.Invoke(item);
        }
    }

    private void OnRowNavigation(AuroraTriageRow row, Key key)
    {
        var current = _rows.IndexOf(row);
        if (current < 0)
        {
            return;
        }
        if (_navigator.Navigate(current, key) is { } next && next >= 0 && next < _rows.Count)
        {
            _rows[next].Focus(NavigationMethod.Directional);
            if (_rows[next].Item is { } item)
            {
                ItemSelected?.Invoke(item);
            }
        }
    }

    private void ScheduleSelectionGlow(bool animate)
    {
        if (!_isDetailVisible)
        {
            _selectionGlow.Hide(animate: false);
            return;
        }
        Dispatcher.UIThread.Post(() => UpdateSelectionGlow(animate), DispatcherPriority.Loaded);
    }

    private void UpdateSelectionGlow(bool animate)
    {
        if (!_isDetailVisible || _selectedItem is null)
        {
            _selectionGlow.Hide(animate: false);
            return;
        }
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if (!ReferenceEquals(row.Item, _selectedItem))
            {
                continue;
            }
            if (row.Bounds.Width <= 0 || row.Bounds.Height <= 0)
            {
                return;
            }
            if (row.TranslatePoint(default, _listHost) is { } origin)
            {
                _selectionGlow.MoveTo(new Rect(origin, row.Bounds.Size), animate);
            }
            return;
        }
        _selectionGlow.Hide(animate: false);
    }

    private static Control BuildNavItem(string label, Geometry icon, bool isActive, Control? trailing = null)
    {
        var dock = new DockPanel();
        if (trailing is not null)
        {
            DockPanel.SetDock(trailing, Dock.Right);
            dock.Children.Add(trailing);
        }
        var lead = CreateGlyph(icon, 14, isActive ? ArcDesignTokenKind.Accent : ArcDesignTokenKind.TextMuted);
        var text = CreateText(label, isActive ? ArcDesignTokenKind.Foreground : ArcDesignTokenKind.TextSecondary, ArcDesignTokenKind.TypeSM, isActive);
        text.VerticalAlignment = VerticalAlignment.Center;
        dock.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 9,
            Children = { lead, text }
        });
        var border = new Border
        {
            Padding = new Thickness(8, 6),
            Child = dock
        }.BindCornerRadius(ArcDesignTokenKind.RadiusStep8);
        if (isActive)
        {
            ArcTokens.Bind(border, BackgroundProperty, ArcDesignTokenKind.AccentSubtle);
        }
        return border;
    }

    private static Control BuildMetaRow(string label, Control value)
    {
        var labelText = CreateText(label, ArcDesignTokenKind.TextMuted, ArcDesignTokenKind.TypeXS);
        labelText.Width = 54;
        labelText.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(labelText, Dock.Left);
        return new DockPanel { Children = { labelText, value } };
    }

    private static Control BuildReasonRow(string text)
    {
        var bullet = new Border
        {
            Width = 5,
            Height = 5,
            Margin = new Thickness(0, 6, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        }.BindCornerRadius(ArcDesignTokenKind.RadiusPill);
        ArcTokens.Bind(bullet, BackgroundProperty, ArcDesignTokenKind.Accent);
        DockPanel.SetDock(bullet, Dock.Left);

        var body = CreateText(text, ArcDesignTokenKind.TextSecondary, ArcDesignTokenKind.TypeXS);
        body.TextWrapping = TextWrapping.Wrap;
        body.LineHeight = 18;
        return new DockPanel { Children = { bullet, body } };
    }

    private static TextShimmer CreateShimmer(string text, ArcDesignTokenKind size, bool isMedium)
    {
        var shimmer = new TextShimmer
        {
            Text = text,
            IsActive = true,
            VerticalAlignment = VerticalAlignment.Center
        };
        ArcTokens.Bind(shimmer, TextShimmer.ForegroundProperty, ArcDesignTokenKind.Foreground);
        ArcTokens.Bind(shimmer, TextShimmer.FontSizeProperty, size);
        if (isMedium)
        {
            ArcTokens.Bind(shimmer, TextShimmer.FontWeightProperty, ArcDesignTokenKind.WeightMedium);
        }
        return shimmer;
    }

    private static TextBlock CreateText(string? text, ArcDesignTokenKind foreground, ArcDesignTokenKind size, bool isMedium = false)
    {
        var block = new TextBlock
        {
            Text = text,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        ArcTokens.Bind(block, TextBlock.ForegroundProperty, foreground);
        ArcTokens.Bind(block, TextBlock.FontSizeProperty, size);
        if (isMedium)
        {
            ArcTokens.Bind(block, TextBlock.FontWeightProperty, ArcDesignTokenKind.WeightMedium);
        }
        return block;
    }

    private static ArcGlyph CreateGlyph(Geometry data, double size, ArcDesignTokenKind color)
    {
        var glyph = new ArcGlyph
        {
            Data = data,
            Size = size,
            StrokeThickness = 1.75,
            VerticalAlignment = VerticalAlignment.Center
        };
        ArcTokens.Bind(glyph, ArcGlyph.ForegroundProperty, color);
        return glyph;
    }
}
