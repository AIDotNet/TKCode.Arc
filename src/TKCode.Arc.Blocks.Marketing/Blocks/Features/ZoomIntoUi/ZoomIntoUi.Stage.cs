using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using TKCode.Arc.DesignTokens;

namespace TKCode.Arc;

/// <summary>
/// Vector product dashboard rendered natively in canonical <c>960 × 560</c> design coordinates under an affine camera
/// transform. All geometries, immutable brushes/pens, and <see cref="TextLayout"/> instances are cached per theme so
/// magnification from 1.0× to 4.8× stays razor-sharp with zero per-frame allocations.
/// </summary>
internal sealed class ZoomIntoUiStage : Control
{
    public const double DesignWidth = 960.0;
    public const double DesignHeight = 560.0;

    internal static readonly Rect ChartCardRect = new(196, 172, 486, 238);
    internal static readonly Rect InsightCardRect = new(696, 172, 246, 238);
    private static readonly Rect PlotRect = new(244, 228, 418, 148);

    private static readonly double[] s_primaryValues = [0.22, 0.28, 0.26, 0.35, 0.42, 0.39, 0.46, 0.55, 0.52, 0.64, 0.90, 0.77, 0.81, 0.85];
    private static readonly double[] s_baselineValues = [0.20, 0.23, 0.25, 0.29, 0.31, 0.34, 0.36, 0.40, 0.43, 0.46, 0.51, 0.53, 0.56, 0.59];
    private const int PeakIndex = 10;

    internal static readonly Point PeakDesignPoint = new(
        PlotRect.X + (PeakIndex / (double)(s_primaryValues.Length - 1)) * PlotRect.Width,
        PlotRect.Y + (1.0 - s_primaryValues[PeakIndex]) * PlotRect.Height);

    internal static readonly double ChartFocusX = ChartCardRect.Center.X / DesignWidth;
    internal static readonly double ChartFocusY = ChartCardRect.Center.Y / DesignHeight;
    internal static readonly double PeakFocusX = PeakDesignPoint.X / DesignWidth;
    internal static readonly double PeakFocusY = PeakDesignPoint.Y / DesignHeight;
    internal static readonly double InsightFocusX = 0.768;
    internal static readonly double InsightFocusY = InsightCardRect.Center.Y / DesignHeight;

    private static readonly double[][] s_sparklines =
    [
        [0.25, 0.34, 0.30, 0.46, 0.58, 0.64, 0.79, 0.92],
        [0.42, 0.46, 0.51, 0.49, 0.60, 0.66, 0.74, 0.84],
        [0.54, 0.58, 0.62, 0.60, 0.69, 0.73, 0.78, 0.86]
    ];

    private static readonly string[] s_navLabels = ["Overview", "Revenue", "Cohorts", "Funnels", "Alerts"];
    private static readonly Geometry[] s_navIcons = [ArcIcons.LayoutGrid, ArcIcons.TrendingUp, ArcIcons.Users, ArcIcons.Filter, ArcIcons.Bell];
    private static readonly string[] s_channelLabels = ["Direct", "Organic", "Partner"];
    private static readonly string[] s_kpiTitles = ["Net MRR", "Active seats", "Net retention"];
    private static readonly string[] s_kpiValues = ["$184.2K", "12,480", "126.4%"];
    private static readonly string[] s_kpiDeltas = ["+18.4%", "+9.2%", "+3.1 pts"];
    private static readonly string[] s_yTicks = ["$16k", "$12k", "$8k", "$4k"];
    private static readonly string[] s_xTicks = ["May 01", "May 05", "May 09", "May 14"];
    private static readonly double[] s_xTickPositions = [0.0, 4.0 / 13.0, 8.0 / 13.0, 1.0];
    private static readonly string[] s_rangeLabels = ["7D", "30D", "90D"];
    private static readonly string[] s_activityCompanies = ["Northstar Labs", "Kestrel Cloud", "Helios Systems"];
    private static readonly string[] s_activityPlans = ["Scale Annual", "Enterprise", "Team +40"];
    private static readonly string[] s_activityAmounts = ["+$2,400/mo", "+$4,800/mo", "+$960/mo"];
    private static readonly string[] s_activityTimes = ["2m ago", "14m ago", "31m ago"];

    public static readonly StyledProperty<double> CameraZoomProperty =
        AvaloniaProperty.Register<ZoomIntoUiStage, double>(nameof(CameraZoom), 1.0);

    public static readonly StyledProperty<double> CameraFocusXProperty =
        AvaloniaProperty.Register<ZoomIntoUiStage, double>(nameof(CameraFocusX), 0.5);

    public static readonly StyledProperty<double> CameraFocusYProperty =
        AvaloniaProperty.Register<ZoomIntoUiStage, double>(nameof(CameraFocusY), 0.5);

    public static readonly StyledProperty<double> FocusLockProperty =
        AvaloniaProperty.Register<ZoomIntoUiStage, double>(nameof(FocusLock), 1.0);

    public static readonly StyledProperty<double> PulsePhaseProperty =
        AvaloniaProperty.Register<ZoomIntoUiStage, double>(nameof(PulsePhase));

    public static readonly StyledProperty<string?> ActiveTargetProperty =
        AvaloniaProperty.Register<ZoomIntoUiStage, string?>(nameof(ActiveTarget));

    static ZoomIntoUiStage()
    {
        AffectsRender<ZoomIntoUiStage>(
            CameraZoomProperty,
            CameraFocusXProperty,
            CameraFocusYProperty,
            FocusLockProperty,
            PulsePhaseProperty,
            ActiveTargetProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<ZoomIntoUiStage>(false);
    }

    public ZoomIntoUiStage()
    {
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        ActualThemeVariantChanged += OnActualThemeVariantChanged;
        ResourcesChanged += OnResourcesChanged;
    }

    public double CameraZoom { get => GetValue(CameraZoomProperty); set => SetValue(CameraZoomProperty, value); }
    public double CameraFocusX { get => GetValue(CameraFocusXProperty); set => SetValue(CameraFocusXProperty, value); }
    public double CameraFocusY { get => GetValue(CameraFocusYProperty); set => SetValue(CameraFocusYProperty, value); }
    public double FocusLock { get => GetValue(FocusLockProperty); set => SetValue(FocusLockProperty, value); }
    public double PulsePhase { get => GetValue(PulsePhaseProperty); set => SetValue(PulsePhaseProperty, value); }
    public string? ActiveTarget { get => GetValue(ActiveTargetProperty); set => SetValue(ActiveTargetProperty, value); }

    private bool _resourcesValid;
    private bool _geometryValid;

    // Cached static vector geometries in design space.
    private StreamGeometry? _primaryLine;
    private StreamGeometry? _primaryArea;
    private StreamGeometry? _baselineLine;
    private readonly StreamGeometry?[] _sparklinePaths = new StreamGeometry?[3];

    // Cached immutable brushes and pens derived solely from ArcTokens.
    private IImmutableBrush? _backdropBrush;
    private IImmutableBrush? _surfaceBrush;
    private IImmutableBrush? _surfaceRaisedBrush;
    private IImmutableBrush? _surfaceMutedBrush;
    private IImmutableBrush? _accentBrush;
    private IImmutableBrush? _accentStrongBrush;
    private IImmutableBrush? _accentSubtleBrush;
    private IImmutableBrush? _accentGlowBrush;
    private IImmutableBrush? _successBrush;
    private IImmutableBrush? _successSubtleBrush;
    private IImmutableBrush? _series1Brush;
    private IImmutableBrush? _series2Brush;
    private IImmutableBrush? _series3Brush;
    private IImmutableBrush? _mutedDotBrush;
    private IImmutableBrush? _areaFillBrush;
    private ImmutablePen? _borderPen;
    private ImmutablePen? _borderSubtlePen;
    private ImmutablePen? _gridPen;
    private ImmutablePen? _accentLinePen;
    private ImmutablePen? _accentThinPen;
    private ImmutablePen? _accentCrosshairPen;
    private ImmutablePen? _baselinePen;
    private ImmutablePen? _sparklineAccentPen;
    private ImmutablePen? _sparklineSuccessPen;
    private ImmutablePen? _iconMutedPen;
    private ImmutablePen? _iconAccentPen;
    private ImmutablePen? _surfaceRingPen;

    // Cached TextLayouts disposed cleanly on theme change / detach.
    private readonly List<TextLayout> _ownedLayouts = new();
    private TextLayout? _brandText;
    private TextLayout? _crumbText;
    private TextLayout? _searchText;
    private TextLayout? _liveText;
    private readonly TextLayout?[] _rangeTexts = new TextLayout?[3];
    private TextLayout? _workspaceHeader;
    private TextLayout? _channelsHeader;
    private readonly TextLayout?[] _navTextLayouts = new TextLayout?[5];
    private readonly TextLayout?[] _channelTextLayouts = new TextLayout?[3];
    private TextLayout? _syncTitleText;
    private TextLayout? _syncSubText;
    private readonly TextLayout?[] _kpiTitleLayouts = new TextLayout?[3];
    private readonly TextLayout?[] _kpiValueLayouts = new TextLayout?[3];
    private readonly TextLayout?[] _kpiDeltaLayouts = new TextLayout?[3];
    private TextLayout? _chartTitleText;
    private TextLayout? _chartSubtitleText;
    private TextLayout? _legendCurrentText;
    private TextLayout? _legendBaselineText;
    private readonly TextLayout?[] _yTickLayouts = new TextLayout?[4];
    private readonly TextLayout?[] _xTickLayouts = new TextLayout?[4];
    private TextLayout? _peakTagText;
    private TextLayout? _peakValueText;
    private TextLayout? _peakDeltaText;
    private TextLayout? _threadTitleText;
    private TextLayout? _threadCountText;
    private TextLayout? _threadPinText;
    private TextLayout? _avatar1Text;
    private TextLayout? _author1Text;
    private TextLayout? _time1Text;
    private TextLayout? _body1Text;
    private TextLayout? _avatar2Text;
    private TextLayout? _author2Text;
    private TextLayout? _time2Text;
    private TextLayout? _body2Text;
    private TextLayout? _replyPlaceholderText;
    private TextLayout? _activityTitleText;
    private TextLayout? _activityBadgeText;
    private readonly TextLayout?[] _activityCompanyLayouts = new TextLayout?[3];
    private readonly TextLayout?[] _activityPlanLayouts = new TextLayout?[3];
    private readonly TextLayout?[] _activityAmountLayouts = new TextLayout?[3];
    private readonly TextLayout?[] _activityTimeLayouts = new TextLayout?[3];

    private void OnActualThemeVariantChanged(object? sender, EventArgs e) => InvalidateThemeResources();

    private void OnResourcesChanged(object? sender, ResourcesChangedEventArgs e) => InvalidateThemeResources();

    private void InvalidateThemeResources()
    {
        _resourcesValid = false;
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        DisposeLayouts();
        _resourcesValid = false;
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }
        EnsureGeometry();
        EnsureResources();

        if (_backdropBrush is not null)
        {
            context.FillRectangle(_backdropBrush, bounds);
        }

        var (scale, tx, ty) = ZoomIntoUiCamera.ComputeFitTransform(
            bounds.Width,
            bounds.Height,
            DesignWidth,
            DesignHeight,
            CameraZoom,
            CameraFocusX,
            CameraFocusY);

        var matrix = new Matrix(scale, 0, 0, scale, tx, ty);
        using (context.PushTransform(matrix))
        {
            DrawWorkspace(context);
        }
    }

    private void DrawWorkspace(DrawingContext context)
    {
        var frame = new Rect(0, 0, DesignWidth, DesignHeight);
        context.DrawRectangle(_surfaceBrush, _borderPen, new RoundedRect(frame, 14));

        using (context.PushClip(new RoundedRect(frame, 14)))
        {
            DrawTopBar(context);
            DrawSidebar(context);
            DrawKpiRow(context);
            DrawChartCard(context);
            DrawInsightCard(context);
            DrawActivityTable(context);
        }
    }

    private void DrawTopBar(DrawingContext context)
    {
        context.DrawRectangle(_surfaceRaisedBrush, null, new Rect(0, 0, DesignWidth, 44));
        context.DrawLine(_borderSubtlePen!, new Point(0, 44), new Point(DesignWidth, 44));

        // Window traffic dots.
        for (var i = 0; i < 3; i++)
        {
            context.DrawEllipse(_mutedDotBrush, null, new Point(18 + i * 11, 22), 3.2, 3.2);
        }

        // Brand mark + breadcrumb.
        var markRect = new Rect(58, 12, 20, 20);
        context.DrawRectangle(_accentSubtleBrush, _accentThinPen, new RoundedRect(markRect, 6));
        DrawGlyph(context, ArcIcons.Activity, _iconAccentPen!, new Point(62, 16), 12);
        _brandText?.Draw(context, new Point(86, 15));
        _crumbText?.Draw(context, new Point(122, 15));

        // Center search capsule.
        var searchRect = new Rect(336, 10, 240, 24);
        context.DrawRectangle(_surfaceMutedBrush, _borderSubtlePen, new RoundedRect(searchRect, 12));
        DrawGlyph(context, ArcIcons.Search, _iconMutedPen!, new Point(346, 16), 12);
        _searchText?.Draw(context, new Point(364, 15.5));

        // Right live indicator + segmented range pills.
        var liveCenter = new Point(734, 22);
        if (PulsePhase > 0)
        {
            var haloRadius = 3.5 + PulsePhase * 5.0;
            using (context.PushOpacity(0.45 * (1.0 - PulsePhase)))
            {
                context.DrawEllipse(_successBrush, null, liveCenter, haloRadius, haloRadius);
            }
        }
        context.DrawEllipse(_successBrush, null, liveCenter, 3.5, 3.5);
        _liveText?.Draw(context, new Point(743, 15.5));

        var segTray = new Rect(824, 10, 120, 24);
        context.DrawRectangle(_surfaceMutedBrush, _borderSubtlePen, new RoundedRect(segTray, 8));
        var activeSeg = new Rect(864, 12, 40, 20);
        context.DrawRectangle(_surfaceRaisedBrush, _borderSubtlePen, new RoundedRect(activeSeg, 6));
        for (var i = 0; i < 3; i++)
        {
            if (_rangeTexts[i] is { } label)
            {
                var cellX = 824 + i * 40;
                label.Draw(context, new Point(cellX + (40 - label.Width) * 0.5, 16));
            }
        }
    }

    private void DrawSidebar(DrawingContext context)
    {
        context.DrawRectangle(_surfaceMutedBrush, null, new Rect(0, 44, 178, DesignHeight - 44));
        context.DrawLine(_borderSubtlePen!, new Point(178, 44), new Point(178, DesignHeight));

        _workspaceHeader?.Draw(context, new Point(16, 62));

        for (var i = 0; i < s_navLabels.Length; i++)
        {
            var y = 82 + i * 32;
            var active = i == 1;
            var rowRect = new Rect(10, y, 158, 28);
            if (active)
            {
                context.DrawRectangle(_accentSubtleBrush, _accentThinPen, new RoundedRect(rowRect, 8));
            }
            DrawGlyph(context, s_navIcons[i], active ? _iconAccentPen! : _iconMutedPen!, new Point(20, y + 7.5), 13);
            _navTextLayouts[i]?.Draw(context, new Point(40, y + 7));
        }

        context.DrawLine(_borderSubtlePen!, new Point(16, 256), new Point(162, 256));
        _channelsHeader?.Draw(context, new Point(16, 270));

        for (var i = 0; i < s_channelLabels.Length; i++)
        {
            var y = 292 + i * 26;
            var dotBrush = i switch
            {
                0 => _series1Brush,
                1 => _series2Brush,
                _ => _series3Brush
            };
            context.DrawEllipse(dotBrush, null, new Point(22, y + 7), 3.5, 3.5);
            _channelTextLayouts[i]?.Draw(context, new Point(34, y));
        }

        // Bottom sync status card.
        var syncCard = new Rect(12, 488, 154, 54);
        context.DrawRectangle(_surfaceRaisedBrush, _borderSubtlePen, new RoundedRect(syncCard, 10));
        context.DrawEllipse(_successBrush, null, new Point(26, 505), 3.5, 3.5);
        _syncTitleText?.Draw(context, new Point(35, 498));
        _syncSubText?.Draw(context, new Point(22, 518));
    }

    private void DrawKpiRow(DrawingContext context)
    {
        const double gap = 14.0;
        const double cardW = (746.0 - gap * 2) / 3.0;
        for (var i = 0; i < 3; i++)
        {
            var x = 196 + i * (cardW + gap);
            var card = new Rect(x, 60, cardW, 96);
            context.DrawRectangle(_surfaceRaisedBrush, _borderSubtlePen, new RoundedRect(card, 12));

            _kpiTitleLayouts[i]?.Draw(context, new Point(x + 14, 72));
            _kpiValueLayouts[i]?.Draw(context, new Point(x + 14, 94));

            var isAccentBadge = i == 2;
            var badgeBg = isAccentBadge ? _accentSubtleBrush : _successSubtleBrush;
            var deltaText = _kpiDeltaLayouts[i];
            if (deltaText is not null)
            {
                var badgeW = deltaText.Width + 14;
                var badgeRect = new Rect(x + cardW - badgeW - 12, 70, badgeW, 20);
                context.DrawRectangle(badgeBg, null, new RoundedRect(badgeRect, 10));
                deltaText.Draw(context, new Point(badgeRect.X + 7, badgeRect.Y + 3.5));
            }

            if (_sparklinePaths[i] is { } spark)
            {
                var pen = i == 2 ? _sparklineAccentPen : _sparklineSuccessPen;
                using (context.PushTransform(Matrix.CreateTranslation(x + cardW - 76, 114)))
                {
                    context.DrawGeometry(null, pen, spark);
                }
            }
        }
    }

    private void DrawChartCard(DrawingContext context)
    {
        var isChartFocused = string.Equals(ActiveTarget, "chart", StringComparison.OrdinalIgnoreCase);
        context.DrawRectangle(_surfaceRaisedBrush, isChartFocused ? _accentThinPen : _borderSubtlePen, new RoundedRect(ChartCardRect, 12));

        _chartTitleText?.Draw(context, new Point(ChartCardRect.X + 16, ChartCardRect.Y + 13));
        _chartSubtitleText?.Draw(context, new Point(ChartCardRect.X + 16, ChartCardRect.Y + 31));

        // Legend on the top-right of the chart card.
        var legendY = ChartCardRect.Y + 18;
        context.DrawEllipse(_accentBrush, null, new Point(ChartCardRect.Right - 134, legendY + 4), 3.2, 3.2);
        _legendCurrentText?.Draw(context, new Point(ChartCardRect.Right - 126, legendY - 2));
        context.DrawEllipse(_series2Brush, null, new Point(ChartCardRect.Right - 66, legendY + 4), 3.2, 3.2);
        _legendBaselineText?.Draw(context, new Point(ChartCardRect.Right - 58, legendY - 2));

        // Horizontal gridlines and Y-axis ticks.
        for (var i = 0; i < 4; i++)
        {
            var y = PlotRect.Y + (i / 3.0) * PlotRect.Height;
            context.DrawLine(_gridPen!, new Point(PlotRect.X, y), new Point(PlotRect.Right, y));
            if (_yTickLayouts[i] is { } tick)
            {
                tick.Draw(context, new Point(PlotRect.X - tick.Width - 8, y - tick.Height * 0.5));
            }
        }

        // X-axis ticks.
        for (var i = 0; i < 4; i++)
        {
            if (_xTickLayouts[i] is { } tick)
            {
                var tx = PlotRect.X + s_xTickPositions[i] * PlotRect.Width;
                if (i == 3)
                {
                    tx -= tick.Width;
                }
                else if (i > 0)
                {
                    tx -= tick.Width * 0.5;
                }
                tick.Draw(context, new Point(tx, PlotRect.Bottom + 10));
            }
        }

        // Area fill, baseline curve, and primary accent curve.
        if (_primaryArea is not null)
        {
            context.DrawGeometry(_areaFillBrush, null, _primaryArea);
        }
        if (_baselineLine is not null)
        {
            context.DrawGeometry(null, _baselinePen, _baselineLine);
        }
        if (_primaryLine is not null)
        {
            context.DrawGeometry(null, _accentLinePen, _primaryLine);
        }

        // Peak crosshair + glowing data node.
        context.DrawLine(_accentCrosshairPen!, new Point(PeakDesignPoint.X, PlotRect.Y), new Point(PeakDesignPoint.X, PlotRect.Bottom));

        var pulseRadius = 9.0 + PulsePhase * 8.0;
        using (context.PushOpacity(0.32 * (1.0 - PulsePhase * 0.7)))
        {
            context.DrawEllipse(_accentGlowBrush, null, PeakDesignPoint, pulseRadius, pulseRadius);
        }
        context.DrawEllipse(_accentSubtleBrush, _accentThinPen, PeakDesignPoint, 8.5, 8.5);
        context.DrawEllipse(_accentBrush, _surfaceRingPen, PeakDesignPoint, 4.4, 4.4);

        // Micro callout card pinned cleanly beside the peak node (open sky region).
        var calloutRect = new Rect(444, 222, 108, 46);
        context.DrawLine(_accentThinPen!, new Point(calloutRect.Right, PeakDesignPoint.Y), new Point(PeakDesignPoint.X - 8.5, PeakDesignPoint.Y));
        context.DrawRectangle(_surfaceRaisedBrush, _accentThinPen, new RoundedRect(calloutRect, 8));
        _peakTagText?.Draw(context, new Point(calloutRect.X + 8, calloutRect.Y + 6));
        _peakValueText?.Draw(context, new Point(calloutRect.X + 8, calloutRect.Y + 19));
        _peakDeltaText?.Draw(context, new Point(calloutRect.X + 8, calloutRect.Y + 33));
    }

    private void DrawInsightCard(DrawingContext context)
    {
        var isInsightFocused = string.Equals(ActiveTarget, "insight", StringComparison.OrdinalIgnoreCase);
        context.DrawRectangle(_surfaceRaisedBrush, isInsightFocused ? _accentThinPen : _borderSubtlePen, new RoundedRect(InsightCardRect, 12));

        _threadTitleText?.Draw(context, new Point(InsightCardRect.X + 14, InsightCardRect.Y + 14));
        if (_threadCountText is not null)
        {
            var countW = _threadCountText.Width + 12;
            var countRect = new Rect(InsightCardRect.Right - countW - 14, InsightCardRect.Y + 12, countW, 18);
            context.DrawRectangle(_accentSubtleBrush, null, new RoundedRect(countRect, 9));
            _threadCountText.Draw(context, new Point(countRect.X + 6, countRect.Y + 2.5));
        }

        // Pinned context reference chip.
        var pinRect = new Rect(InsightCardRect.X + 14, InsightCardRect.Y + 40, InsightCardRect.Width - 28, 24);
        context.DrawRectangle(_surfaceMutedBrush, _borderSubtlePen, new RoundedRect(pinRect, 7));
        context.DrawEllipse(_accentBrush, null, new Point(pinRect.X + 11, pinRect.Center.Y), 3.0, 3.0);
        _threadPinText?.Draw(context, new Point(pinRect.X + 20, pinRect.Y + 5.5));

        // Comment 1.
        DrawComment(context, InsightCardRect.X + 14, InsightCardRect.Y + 74, _series1Brush!, _avatar1Text, _author1Text, _time1Text, _body1Text);

        // Divider + Comment 2.
        var divY = InsightCardRect.Y + 134;
        context.DrawLine(_borderSubtlePen!, new Point(InsightCardRect.X + 14, divY), new Point(InsightCardRect.Right - 14, divY));
        DrawComment(context, InsightCardRect.X + 14, divY + 10, _series2Brush!, _avatar2Text, _author2Text, _time2Text, _body2Text);

        // Reply input bar at bottom of card.
        var replyRect = new Rect(InsightCardRect.X + 14, InsightCardRect.Bottom - 34, InsightCardRect.Width - 28, 22);
        context.DrawRectangle(_surfaceMutedBrush, _borderSubtlePen, new RoundedRect(replyRect, 7));
        _replyPlaceholderText?.Draw(context, new Point(replyRect.X + 9, replyRect.Y + 4.5));
    }

    private void DrawComment(
        DrawingContext context,
        double x,
        double y,
        IBrush avatarBrush,
        TextLayout? initials,
        TextLayout? author,
        TextLayout? time,
        TextLayout? body)
    {
        context.DrawEllipse(avatarBrush, null, new Point(x + 9, y + 9), 9, 9);
        if (initials is not null)
        {
            initials.Draw(context, new Point(x + 9 - initials.Width * 0.5, y + 9 - initials.Height * 0.5));
        }
        author?.Draw(context, new Point(x + 24, y + 1));
        if (time is not null)
        {
            time.Draw(context, new Point(InsightCardRect.Right - 14 - time.Width, y + 2));
        }
        body?.Draw(context, new Point(x + 24, y + 16));
    }

    private void DrawActivityTable(DrawingContext context)
    {
        var tableRect = new Rect(196, 424, 746, 118);
        context.DrawRectangle(_surfaceRaisedBrush, _borderSubtlePen, new RoundedRect(tableRect, 12));

        _activityTitleText?.Draw(context, new Point(tableRect.X + 16, tableRect.Y + 11));
        if (_activityBadgeText is not null)
        {
            var badgeW = _activityBadgeText.Width + 14;
            var badgeRect = new Rect(tableRect.Right - badgeW - 14, tableRect.Y + 9, badgeW, 18);
            context.DrawRectangle(_successSubtleBrush, null, new RoundedRect(badgeRect, 9));
            _activityBadgeText.Draw(context, new Point(badgeRect.X + 7, badgeRect.Y + 2.5));
        }

        context.DrawLine(_borderSubtlePen!, new Point(tableRect.X, tableRect.Y + 34), new Point(tableRect.Right, tableRect.Y + 34));

        for (var i = 0; i < 3; i++)
        {
            var rowY = tableRect.Y + 38 + i * 26;
            if (i > 0)
            {
                context.DrawLine(_borderSubtlePen!, new Point(tableRect.X + 16, rowY - 2), new Point(tableRect.Right - 16, rowY - 2));
            }
            var dotBrush = i switch
            {
                0 => _accentBrush,
                1 => _successBrush,
                _ => _series2Brush
            };
            context.DrawEllipse(dotBrush, null, new Point(tableRect.X + 24, rowY + 11), 3.2, 3.2);
            _activityCompanyLayouts[i]?.Draw(context, new Point(tableRect.X + 36, rowY + 4));

            if (_activityPlanLayouts[i] is { } plan)
            {
                var chipRect = new Rect(tableRect.X + 260, rowY + 2, plan.Width + 14, 18);
                context.DrawRectangle(_surfaceMutedBrush, _borderSubtlePen, new RoundedRect(chipRect, 9));
                plan.Draw(context, new Point(chipRect.X + 7, chipRect.Y + 2.5));
            }

            if (_activityAmountLayouts[i] is { } amount)
            {
                amount.Draw(context, new Point(tableRect.Right - 146 - amount.Width, rowY + 4));
            }

            if (_activityTimeLayouts[i] is { } time)
            {
                time.Draw(context, new Point(tableRect.Right - 16 - time.Width, rowY + 4));
            }
        }
    }

    private static void DrawGlyph(DrawingContext context, Geometry geometry, IPen pen, Point origin, double size)
    {
        var scale = size / 24.0;
        using (context.PushTransform(new Matrix(scale, 0, 0, scale, origin.X, origin.Y)))
        {
            context.DrawGeometry(null, pen, geometry);
        }
    }

    private void EnsureGeometry()
    {
        if (_geometryValid)
        {
            return;
        }
        _geometryValid = true;
        _primaryLine = BuildSmoothCurve(PlotRect, s_primaryValues, filledArea: false);
        _primaryArea = BuildSmoothCurve(PlotRect, s_primaryValues, filledArea: true);
        _baselineLine = BuildSmoothCurve(PlotRect, s_baselineValues, filledArea: false);

        var sparkRect = new Rect(0, 0, 62, 26);
        for (var i = 0; i < 3; i++)
        {
            _sparklinePaths[i] = BuildSmoothCurve(sparkRect, s_sparklines[i], filledArea: false);
        }
    }

    private static StreamGeometry BuildSmoothCurve(Rect area, double[] values, bool filledArea)
    {
        var count = values.Length;
        var points = new Point[count];
        for (var i = 0; i < count; i++)
        {
            var x = area.X + (count > 1 ? (i / (double)(count - 1)) * area.Width : 0);
            var y = area.Y + (1.0 - values[i]) * area.Height;
            points[i] = new Point(x, y);
        }

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            if (filledArea)
            {
                ctx.BeginFigure(new Point(points[0].X, area.Bottom), isFilled: true);
                ctx.LineTo(points[0]);
            }
            else
            {
                ctx.BeginFigure(points[0], isFilled: false);
            }

            for (var i = 0; i < count - 1; i++)
            {
                var p0 = points[Math.Max(0, i - 1)];
                var p1 = points[i];
                var p2 = points[i + 1];
                var p3 = points[Math.Min(count - 1, i + 2)];

                var c1 = new Point(p1.X + (p2.X - p0.X) / 6.0, p1.Y + (p2.Y - p0.Y) / 6.0);
                var c2 = new Point(p2.X - (p3.X - p1.X) / 6.0, p2.Y - (p3.Y - p1.Y) / 6.0);
                ctx.CubicBezierTo(c1, c2, p2);
            }

            if (filledArea)
            {
                ctx.LineTo(new Point(points[^1].X, area.Bottom));
                ctx.EndFigure(isClosed: true);
            }
            else
            {
                ctx.EndFigure(isClosed: false);
            }
        }
        return geometry;
    }

    private void EnsureResources()
    {
        if (_resourcesValid)
        {
            return;
        }
        DisposeLayouts();
        _resourcesValid = true;

        var background = ArcTokens.GetColor(this, ArcDesignTokenKind.Background);
        var surface = ArcTokens.GetColor(this, ArcDesignTokenKind.Surface);
        var surfaceRaised = ArcTokens.GetColor(this, ArcDesignTokenKind.SurfaceRaised);
        var surfaceMuted = ArcTokens.GetColor(this, ArcDesignTokenKind.SurfaceMuted);
        var foreground = ArcTokens.GetColor(this, ArcDesignTokenKind.Foreground);
        var textSecondary = ArcTokens.GetColor(this, ArcDesignTokenKind.TextSecondary);
        var textMuted = ArcTokens.GetColor(this, ArcDesignTokenKind.TextMuted);
        var border = ArcTokens.GetColor(this, ArcDesignTokenKind.Border);
        var borderSubtle = ArcTokens.GetColor(this, ArcDesignTokenKind.BorderSubtle);
        var borderStrong = ArcTokens.GetColor(this, ArcDesignTokenKind.BorderStrong);
        var accent = ArcTokens.GetColor(this, ArcDesignTokenKind.Accent);
        var accentStrong = ArcTokens.GetColor(this, ArcDesignTokenKind.AccentStrong);
        var accentSubtle = ArcTokens.GetColor(this, ArcDesignTokenKind.AccentSubtle);
        var accentForeground = ArcTokens.GetColor(this, ArcDesignTokenKind.AccentForeground);
        var success = ArcTokens.GetColor(this, ArcDesignTokenKind.Success);
        var successSubtle = ArcTokens.GetColor(this, ArcDesignTokenKind.SuccessSubtle);
        var series1 = ArcTokens.GetColor(this, ArcDesignTokenKind.Series1);
        var series2 = ArcTokens.GetColor(this, ArcDesignTokenKind.Series2);
        var series3 = ArcTokens.GetColor(this, ArcDesignTokenKind.Series3);

        _backdropBrush = new ImmutableSolidColorBrush(ArcColor.LerpOklab(background, surfaceMuted, 0.45));
        _surfaceBrush = new ImmutableSolidColorBrush(surface);
        _surfaceRaisedBrush = new ImmutableSolidColorBrush(surfaceRaised);
        _surfaceMutedBrush = new ImmutableSolidColorBrush(surfaceMuted);
        _accentBrush = new ImmutableSolidColorBrush(accent);
        _accentStrongBrush = new ImmutableSolidColorBrush(accentStrong);
        _accentSubtleBrush = new ImmutableSolidColorBrush(accentSubtle);
        _accentGlowBrush = new ImmutableSolidColorBrush(Oklch.WithAlpha(accent, 0.35));
        _successBrush = new ImmutableSolidColorBrush(success);
        _successSubtleBrush = new ImmutableSolidColorBrush(successSubtle);
        _series1Brush = new ImmutableSolidColorBrush(series1);
        _series2Brush = new ImmutableSolidColorBrush(series2);
        _series3Brush = new ImmutableSolidColorBrush(series3);
        _mutedDotBrush = new ImmutableSolidColorBrush(borderStrong);

        var fgBrush = new ImmutableSolidColorBrush(foreground);
        var secondaryBrush = new ImmutableSolidColorBrush(textSecondary);
        var mutedBrush = new ImmutableSolidColorBrush(textMuted);
        var onAccentBrush = new ImmutableSolidColorBrush(accentForeground);

        _areaFillBrush = new ImmutableLinearGradientBrush(
            [
                new ImmutableGradientStop(0, Oklch.WithAlpha(accent, 0.24)),
                new ImmutableGradientStop(0.75, Oklch.WithAlpha(accent, 0.05)),
                new ImmutableGradientStop(1, Oklch.WithAlpha(accent, 0.0))
            ],
            1.0,
            startPoint: new RelativePoint(0.5, 0, RelativeUnit.Relative),
            endPoint: new RelativePoint(0.5, 1, RelativeUnit.Relative));

        _borderPen = new ImmutablePen(new ImmutableSolidColorBrush(border), 1.0);
        _borderSubtlePen = new ImmutablePen(new ImmutableSolidColorBrush(borderSubtle), 1.0);
        _gridPen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.WithAlpha(border, 0.65)), 1.0, new ImmutableDashStyle([3.0, 4.0], 0));
        _accentLinePen = new ImmutablePen(_accentBrush, 2.25, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        _accentThinPen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.WithAlpha(accent, 0.55)), 1.0);
        _accentCrosshairPen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.WithAlpha(accent, 0.32)), 1.0, new ImmutableDashStyle([2.5, 3.0], 0));
        _baselinePen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.WithAlpha(series2, 0.55)), 1.5, new ImmutableDashStyle([4.0, 4.0], 0), PenLineCap.Round);
        _sparklineAccentPen = new ImmutablePen(_accentBrush, 1.6, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        _sparklineSuccessPen = new ImmutablePen(_successBrush, 1.6, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        _iconMutedPen = new ImmutablePen(mutedBrush, 1.85, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        _iconAccentPen = new ImmutablePen(_accentStrongBrush, 1.85, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        _surfaceRingPen = new ImmutablePen(_surfaceRaisedBrush, 2.0);

        var bodyFamily = ResolveFont(ArcDesignTokenKind.BodyFontFamily);
        var displayFamily = ResolveFont(ArcDesignTokenKind.DisplayFontFamily);
        var monoFamily = ResolveFont(ArcDesignTokenKind.MonoFontFamily);

        var bodyRegular = new Typeface(bodyFamily, FontStyle.Normal, FontWeight.Normal);
        var bodyMedium = new Typeface(bodyFamily, FontStyle.Normal, FontWeight.Medium);
        var displayMedium = new Typeface(displayFamily, FontStyle.Normal, FontWeight.Medium);
        var monoRegular = new Typeface(monoFamily, FontStyle.Normal, FontWeight.Normal);
        var monoMedium = new Typeface(monoFamily, FontStyle.Normal, FontWeight.Medium);

        _brandText = CacheText("Tidal", bodyMedium, 12.5, fgBrush);
        _crumbText = CacheText("/ Revenue", bodyRegular, 12.0, mutedBrush);
        _searchText = CacheText("Search metrics, cohorts...", bodyRegular, 10.5, mutedBrush);
        _liveText = CacheText("Live · 2s ago", monoRegular, 10.0, secondaryBrush);

        for (var i = 0; i < 3; i++)
        {
            _rangeTexts[i] = CacheText(s_rangeLabels[i], monoMedium, 10.0, i == 1 ? fgBrush : mutedBrush);
        }

        _workspaceHeader = CacheText("WORKSPACE", monoMedium, 9.0, mutedBrush);
        _channelsHeader = CacheText("CHANNELS", monoMedium, 9.0, mutedBrush);

        for (var i = 0; i < s_navLabels.Length; i++)
        {
            _navTextLayouts[i] = CacheText(s_navLabels[i], i == 1 ? bodyMedium : bodyRegular, 11.5, i == 1 ? _accentStrongBrush : secondaryBrush);
        }
        for (var i = 0; i < s_channelLabels.Length; i++)
        {
            _channelTextLayouts[i] = CacheText(s_channelLabels[i], bodyRegular, 11.0, secondaryBrush);
        }

        _syncTitleText = CacheText("Sync healthy", bodyMedium, 11.0, fgBrush);
        _syncSubText = CacheText("99.98% pipeline uptime", monoRegular, 9.5, mutedBrush);

        for (var i = 0; i < 3; i++)
        {
            _kpiTitleLayouts[i] = CacheText(s_kpiTitles[i], bodyRegular, 11.0, secondaryBrush);
            _kpiValueLayouts[i] = CacheText(s_kpiValues[i], displayMedium, 22.0, fgBrush);
            _kpiDeltaLayouts[i] = CacheText(s_kpiDeltas[i], monoMedium, 10.0, i == 2 ? _accentStrongBrush : _successBrush);
        }

        _chartTitleText = CacheText("Daily expansion revenue", bodyMedium, 13.0, fgBrush);
        _chartSubtitleText = CacheText("Trailing 14 days · USD", bodyRegular, 10.0, mutedBrush);
        _legendCurrentText = CacheText("Current", bodyRegular, 10.0, secondaryBrush);
        _legendBaselineText = CacheText("Baseline", bodyRegular, 10.0, mutedBrush);

        for (var i = 0; i < 4; i++)
        {
            _yTickLayouts[i] = CacheText(s_yTicks[i], monoRegular, 9.5, mutedBrush);
            _xTickLayouts[i] = CacheText(s_xTicks[i], monoRegular, 9.5, mutedBrush);
        }

        _peakTagText = CacheText("MAY 11 · BREAKOUT", monoMedium, 8.0, _accentStrongBrush);
        _peakValueText = CacheText("$14,820", monoMedium, 12.0, fgBrush);
        _peakDeltaText = CacheText("+41.6% vs forecast", bodyRegular, 9.0, _successBrush);

        _threadTitleText = CacheText("Linked thread", bodyMedium, 12.5, fgBrush);
        _threadCountText = CacheText("2 notes", monoMedium, 9.5, _accentStrongBrush);
        _threadPinText = CacheText("Pinned to May 11 spike", bodyMedium, 10.0, fgBrush);

        _avatar1Text = CacheText("ML", bodyMedium, 8.5, onAccentBrush);
        _author1Text = CacheText("Maya Lin", bodyMedium, 10.5, fgBrush);
        _time1Text = CacheText("10:14", monoRegular, 9.0, mutedBrush);
        _body1Text = CacheWrappedText("Annual upgrades surged right after seat bundles shipped.", bodyRegular, 10.0, secondaryBrush, 192);

        _avatar2Text = CacheText("DP", bodyMedium, 8.5, onAccentBrush);
        _author2Text = CacheText("Devon Park", bodyMedium, 10.5, fgBrush);
        _time2Text = CacheText("10:19", monoRegular, 9.0, mutedBrush);
        _body2Text = CacheWrappedText("Enterprise expansion added $4.2K MRR in six hours.", bodyRegular, 10.0, secondaryBrush, 192);

        _replyPlaceholderText = CacheText("Reply to thread...", bodyRegular, 10.0, mutedBrush);

        _activityTitleText = CacheText("Recent upgrades", bodyMedium, 12.0, fgBrush);
        _activityBadgeText = CacheText("Live stream", monoMedium, 9.5, _successBrush);
        for (var i = 0; i < 3; i++)
        {
            _activityCompanyLayouts[i] = CacheText(s_activityCompanies[i], bodyMedium, 11.0, fgBrush);
            _activityPlanLayouts[i] = CacheText(s_activityPlans[i], bodyRegular, 9.5, secondaryBrush);
            _activityAmountLayouts[i] = CacheText(s_activityAmounts[i], monoMedium, 10.5, _successBrush);
            _activityTimeLayouts[i] = CacheText(s_activityTimes[i], monoRegular, 9.5, mutedBrush);
        }
    }

    private FontFamily ResolveFont(ArcDesignTokenKind kind)
    {
        if (this.TryFindResource(kind, ActualThemeVariant, out var value) && value is FontFamily font)
        {
            return font;
        }
        return FontFamily.Default;
    }

    private TextLayout CacheText(string text, Typeface typeface, double size, IBrush? brush)
    {
        var layout = new TextLayout(text, typeface, size, brush ?? Brushes.Black);
        _ownedLayouts.Add(layout);
        return layout;
    }

    private TextLayout CacheWrappedText(string text, Typeface typeface, double size, IBrush? brush, double maxWidth)
    {
        var layout = new TextLayout(
            text,
            typeface,
            size,
            brush ?? Brushes.Black,
            TextAlignment.Left,
            TextWrapping.Wrap,
            TextTrimming.CharacterEllipsis,
            null,
            FlowDirection.LeftToRight,
            maxWidth,
            double.PositiveInfinity,
            size * 1.35,
            0,
            2);
        _ownedLayouts.Add(layout);
        return layout;
    }

    private void DisposeLayouts()
    {
        for (var i = 0; i < _ownedLayouts.Count; i++)
        {
            _ownedLayouts[i].Dispose();
        }
        _ownedLayouts.Clear();
        _brandText = null;
        _crumbText = null;
        _searchText = null;
        _liveText = null;
        _workspaceHeader = null;
        _channelsHeader = null;
        _syncTitleText = null;
        _syncSubText = null;
        _chartTitleText = null;
        _chartSubtitleText = null;
        _legendCurrentText = null;
        _legendBaselineText = null;
        _peakTagText = null;
        _peakValueText = null;
        _peakDeltaText = null;
        _threadTitleText = null;
        _threadCountText = null;
        _threadPinText = null;
        _avatar1Text = null;
        _author1Text = null;
        _time1Text = null;
        _body1Text = null;
        _avatar2Text = null;
        _author2Text = null;
        _time2Text = null;
        _body2Text = null;
        _replyPlaceholderText = null;
        _activityTitleText = null;
        _activityBadgeText = null;
        Array.Clear(_rangeTexts);
        Array.Clear(_navTextLayouts);
        Array.Clear(_channelTextLayouts);
        Array.Clear(_kpiTitleLayouts);
        Array.Clear(_kpiValueLayouts);
        Array.Clear(_kpiDeltaLayouts);
        Array.Clear(_yTickLayouts);
        Array.Clear(_xTickLayouts);
        Array.Clear(_activityCompanyLayouts);
        Array.Clear(_activityPlanLayouts);
        Array.Clear(_activityAmountLayouts);
        Array.Clear(_activityTimeLayouts);
    }
}
