using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// Custom visual canvas that owns the pooled <see cref="MoodboardTile"/> controls, arranges each active tile once at its
/// slot size (never on per-frame pans), and draws a subtle drifting spatial dot grid underneath.
/// </summary>
internal sealed class MoodboardCanvasPanel : Control
{
    private const double DotSpacing = 56d;

    private readonly List<MoodboardTile> _tiles = new();
    private Vector _panOffset;
    private IImmutableBrush? _dotBrush;
    private bool _dotBrushResolved;
    private StreamGeometry? _dotGridGeometry;
    private Size _dotGridSize;

    internal InfiniteMoodboard? Owner { get; set; }

    internal void AddTile(MoodboardTile tile)
    {
        _tiles.Add(tile);
        VisualChildren.Add(tile);
        LogicalChildren.Add(tile);
    }

    internal void RemoveTile(MoodboardTile tile)
    {
        _tiles.Remove(tile);
        VisualChildren.Remove(tile);
        LogicalChildren.Remove(tile);
    }

    internal void ClearTiles()
    {
        for (var i = 0; i < _tiles.Count; i++)
        {
            VisualChildren.Remove(_tiles[i]);
            LogicalChildren.Remove(_tiles[i]);
        }
        _tiles.Clear();
    }

    internal void SetPanOffset(Vector panOffset) => _panOffset = panOffset;

    internal void InvalidateThemeCache()
    {
        _dotBrush = null;
        _dotBrushResolved = false;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        for (var i = 0; i < _tiles.Count; i++)
        {
            var tile = _tiles[i];
            if (tile.IsVisible)
            {
                tile.Measure(tile.SlotSize);
            }
        }
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : 640;
        var height = double.IsFinite(availableSize.Height) ? availableSize.Height : 420;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Owner?.OnBoardViewportChanged(finalSize);
        for (var i = 0; i < _tiles.Count; i++)
        {
            var tile = _tiles[i];
            if (tile.IsVisible)
            {
                tile.Arrange(new Rect(0, 0, tile.SlotSize.Width, tile.SlotSize.Height));
            }
        }
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }
        // Full-frame transparent hit target so dragging works cleanly in the gaps between photos.
        context.FillRectangle(Brushes.Transparent, bounds);

        if (!_dotBrushResolved)
        {
            _dotBrushResolved = true;
            var dotColor = Owner?.ReadTokenColor(InfiniteMoodboardTokenKind.CanvasDotColor, Colors.Transparent) ?? Colors.Transparent;
            _dotBrush = dotColor.A > 0 ? new ImmutableSolidColorBrush(dotColor) : null;
        }
        if (_dotBrush is null)
        {
            return;
        }

        EnsureDotGridGeometry(bounds.Size);
        if (_dotGridGeometry is null)
        {
            return;
        }

        var startX = ((_panOffset.X % DotSpacing) + DotSpacing) % DotSpacing;
        var startY = ((_panOffset.Y % DotSpacing) + DotSpacing) % DotSpacing;
        using (context.PushClip(bounds))
        using (context.PushTransform(Matrix.CreateTranslation(startX, startY)))
        {
            context.DrawGeometry(_dotBrush, null, _dotGridGeometry);
        }
    }

    private void EnsureDotGridGeometry(Size size)
    {
        if (_dotGridGeometry is not null &&
            Math.Abs(_dotGridSize.Width - size.Width) < 1.0 &&
            Math.Abs(_dotGridSize.Height - size.Height) < 1.0)
        {
            return;
        }
        _dotGridSize = size;
        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            for (var y = 0d; y < size.Height + DotSpacing; y += DotSpacing)
            {
                for (var x = 0d; x < size.Width + DotSpacing; x += DotSpacing)
                {
                    ctx.BeginFigure(new Point(x - 1, y - 1), isFilled: true);
                    ctx.LineTo(new Point(x + 1, y - 1));
                    ctx.LineTo(new Point(x + 1, y + 1));
                    ctx.LineTo(new Point(x - 1, y + 1));
                    ctx.EndFigure(isClosed: true);
                }
            }
        }
        _dotGridGeometry = geom;
    }
}

/// <summary>
/// Overlay panel inside the moodboard frame that lays out the expanded photo card at its exact fitted target rectangle and
/// the floating chrome controls full-bleed above it.
/// </summary>
internal sealed class MoodboardOverlayPanel : Panel
{
    internal InfiniteMoodboard? Owner { get; set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : 640;
        var height = double.IsFinite(availableSize.Height) ? availableSize.Height : 420;
        var frameSize = new Size(width, height);
        var targetRect = Owner?.ComputeExpandedTargetRect(frameSize) ?? new Rect(frameSize);

        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            if (child is MoodboardExpandedCard)
            {
                child.Measure(targetRect.Size);
            }
            else
            {
                child.Measure(frameSize);
            }
        }
        return frameSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var targetRect = Owner?.ComputeExpandedTargetRect(finalSize) ?? new Rect(finalSize);
        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            if (child is MoodboardExpandedCard)
            {
                child.Arrange(targetRect);
            }
            else
            {
                child.Arrange(new Rect(finalSize));
            }
        }
        Owner?.UpdateExpandedTargetRect(targetRect);
        return finalSize;
    }
}

/// <summary>
/// Displays a <see cref="MoodboardItem"/>'s <see cref="ArcImage"/> with smooth fade-in on decode, backed by a cached
/// editorial procedural art composition when <see cref="MoodboardItem.ImageSource"/> is null or still loading.
/// </summary>
internal sealed class MoodboardArtworkView : Control
{
    private static readonly MotionSpec s_imageFade = MotionSpec.Tween(ArcMotionPresets.Standard, ArcEasings.Enter);

    private readonly ArcImage _image;
    private readonly Action<MoodboardItem, double>? _onRatioDiscovered;
    private MotionValue<double>? _imageOpacity;
    private MoodboardItem? _item;
    private int _seed;

    private bool _cacheValid;
    private Color? _cachedAccent;
    private int _cachedSeed;
    private bool _cachedDark;
    private Color _cachedSurface;
    private IImmutableBrush? _baseGradient;
    private IImmutableBrush? _glowBrush;
    private IImmutableBrush? _shapeBrush;
    private IImmutableBrush? _accentShapeBrush;
    private ImmutablePen? _framePen;

    public MoodboardArtworkView(Action<MoodboardItem, double>? onRatioDiscovered)
    {
        _onRatioDiscovered = onRatioDiscovered;
        IsHitTestVisible = false;
        _image = new ArcImage
        {
            Stretch = Stretch.UniformToFill,
            IsHitTestVisible = false,
            Opacity = 0
        };
        _image.PropertyChanged += OnImagePropertyChanged;
        VisualChildren.Add(_image);
        LogicalChildren.Add(_image);
    }

    internal ArcImage Image => _image;

    internal void BindItem(MoodboardItem? item, int fallbackIndex)
    {
        var sameItem = ReferenceEquals(_item, item);
        _item = item;
        var newSeed = item?.StableSeed(fallbackIndex) ?? fallbackIndex;
        var newAccent = item?.AccentColor;
        var newSource = item?.ImageSource;

        if (!sameItem || newSeed != _seed || newAccent != _cachedAccent)
        {
            _seed = newSeed;
            _cacheValid = false;
            InvalidateVisual();
        }

        if (!ReferenceEquals(_image.Source, newSource))
        {
            _image.Source = newSource;
            SyncImageOpacity(animate: false);
        }
        else if (_image.IsImageLoaded && _image.Opacity < 1)
        {
            SyncImageOpacity(animate: false);
        }
    }

    internal void InvalidateArtCache()
    {
        _cacheValid = false;
        InvalidateVisual();
    }

    private void OnImagePropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == ArcImage.IsImageLoadedProperty)
        {
            SyncImageOpacity(animate: _image.IsImageLoaded);
            InvalidateVisual();
        }
        else if (e.Property == ArcImage.CurrentImageProperty)
        {
            if (_item is { AspectRatio: <= 0 } item && _image.CurrentImage is { Size: { Width: > 0, Height: > 0 } size })
            {
                _onRatioDiscovered?.Invoke(item, size.Width / size.Height);
            }
            InvalidateVisual();
        }
    }

    private void SyncImageOpacity(bool animate)
    {
        var target = _image.IsImageLoaded ? 1d : 0d;
        if (!animate || ArcMotion.GetEffectiveLevel(this) == ArcMotionLevel.Off || TopLevel.GetTopLevel(this) is null)
        {
            _imageOpacity?.Jump(target);
            _image.Opacity = target;
            return;
        }
        if (_imageOpacity is null)
        {
            _imageOpacity = new MotionValue<double>(this, _image.Opacity, MotionVectors.Double);
            _imageOpacity.Changed += v =>
            {
                _image.Opacity = Math.Clamp(v, 0, 1);
                if (v >= 0.999)
                {
                    InvalidateVisual();
                }
            };
        }
        _ = _imageOpacity.AnimateTo(target, s_imageFade);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _image.Measure(availableSize);
        return availableSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _image.Arrange(new Rect(finalSize));
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }
        if (_image.IsImageLoaded && _image.Opacity >= 0.999)
        {
            return;
        }

        EnsureArtCache();
        if (_baseGradient is not null)
        {
            context.FillRectangle(_baseGradient, bounds);
        }
        if (_glowBrush is not null)
        {
            context.FillRectangle(_glowBrush, bounds);
        }

        var w = bounds.Width;
        var h = bounds.Height;
        var variant = _seed & 3;
        if (_shapeBrush is not null && _accentShapeBrush is not null)
        {
            switch (variant)
            {
                case 0:
                {
                    var r = Math.Min(w, h) * 0.28;
                    context.DrawEllipse(_shapeBrush, null, new Point(w * 0.68, h * 0.34), r, r);
                    context.DrawRectangle(_accentShapeBrush, null, new RoundedRect(new Rect(w * 0.10, h * 0.66, w * 0.80, h * 0.22), Math.Min(w, h) * 0.06));
                    break;
                }
                case 1:
                {
                    var archW = w * 0.52;
                    var archH = h * 0.64;
                    context.DrawRectangle(_shapeBrush, null, new RoundedRect(new Rect(w * 0.24, h * 0.24, archW, archH), archW * 0.5, archW * 0.5, 4, 4));
                    var orbR = Math.Min(w, h) * 0.14;
                    context.DrawEllipse(_accentShapeBrush, null, new Point(w * 0.74, h * 0.24), orbR, orbR);
                    break;
                }
                case 2:
                {
                    var rOuter = Math.Min(w, h) * 0.34;
                    var rInner = rOuter * 0.55;
                    var center = new Point(w * 0.5, h * 0.48);
                    context.DrawEllipse(_shapeBrush, null, center, rOuter, rOuter);
                    context.DrawEllipse(_accentShapeBrush, null, new Point(w * 0.56, h * 0.44), rInner, rInner);
                    break;
                }
                default:
                {
                    context.DrawRectangle(_shapeBrush, null, new RoundedRect(new Rect(w * 0.12, h * 0.14, w * 0.44, h * 0.72), Math.Min(w, h) * 0.05));
                    var orbR = Math.Min(w, h) * 0.20;
                    context.DrawEllipse(_accentShapeBrush, null, new Point(w * 0.72, h * 0.62), orbR, orbR);
                    break;
                }
            }
        }

        if (_framePen is not null && w > 24 && h > 24)
        {
            var inset = Math.Max(8, Math.Min(w, h) * 0.06);
            context.DrawRectangle(null, _framePen, new RoundedRect(bounds.Deflate(inset), Math.Max(4, inset * 0.45)));
        }
    }

    private void EnsureArtCache()
    {
        var isDark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        var accent = _item?.AccentColor;
        var surface = ArcTokens.GetColor(this, ArcDesignTokenKind.SurfaceMuted);
        if (surface.A == 0)
        {
            surface = ArcPalette.Neutrals(isDark).SurfaceMuted;
        }
        if (_cacheValid && _cachedAccent == accent && _cachedSeed == _seed && _cachedDark == isDark && _cachedSurface == surface)
        {
            return;
        }

        _cachedAccent = accent;
        _cachedSeed = _seed;
        _cachedDark = isDark;
        _cachedSurface = surface;
        _cacheValid = true;

        Color baseColor;
        if (accent.HasValue)
        {
            baseColor = accent.Value;
        }
        else
        {
            var seriesKind = (_seed % 4) switch
            {
                0 => ArcDesignTokenKind.Series1,
                1 => ArcDesignTokenKind.Series2,
                2 => ArcDesignTokenKind.Series3,
                _ => ArcDesignTokenKind.Series4
            };
            var series = ArcTokens.GetColor(this, seriesKind);
            if (series.A == 0)
            {
                var hue = (_seed * 47.0 + 18.0) % 360.0;
                baseColor = Oklch.ToColor(isDark ? 0.56 : 0.66, 0.13, hue);
            }
            else
            {
                var (l, c, h) = Oklch.FromColor(series);
                var shiftedHue = (h + ((_seed >> 3) % 7) * 28.0) % 360.0;
                baseColor = Oklch.ToColor(Math.Clamp(l, isDark ? 0.42 : 0.54, isDark ? 0.68 : 0.78), Math.Clamp(c, 0.07, 0.16), shiftedHue);
            }
        }

        var (bl, bc, bh) = Oklch.FromColor(baseColor);
        var c1 = Oklch.ToColor(
            Math.Clamp(isDark ? bl * 0.72 : bl * 0.92 + 0.06, 0.24, 0.86),
            Math.Clamp(bc * 0.95, 0.04, 0.17),
            bh);
        var c2 = Oklch.ToColor(
            Math.Clamp(isDark ? bl * 0.42 : bl * 0.76, 0.15, 0.72),
            Math.Clamp(bc * 1.05, 0.05, 0.19),
            (bh + 34.0) % 360.0);
        var highlight = Oklch.ToColor(
            Math.Clamp(isDark ? bl + 0.22 : Math.Min(0.95, bl + 0.18), 0.55, 0.96),
            Math.Clamp(bc * 0.72, 0.03, 0.14),
            (bh + 318.0) % 360.0);
        var blendedBase = ArcColor.LerpOklab(c1, surface, isDark ? 0.12 : 0.10);

        var (start, end) = ((_seed >> 2) & 3) switch
        {
            0 => (new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(1, 1, RelativeUnit.Relative)),
            1 => (new RelativePoint(1, 0, RelativeUnit.Relative), new RelativePoint(0, 1, RelativeUnit.Relative)),
            2 => (new RelativePoint(0.15, 0, RelativeUnit.Relative), new RelativePoint(0.85, 1, RelativeUnit.Relative)),
            _ => (new RelativePoint(0, 0.2, RelativeUnit.Relative), new RelativePoint(1, 0.8, RelativeUnit.Relative))
        };

        _baseGradient = new ImmutableLinearGradientBrush(
            [new ImmutableGradientStop(0, blendedBase), new ImmutableGradientStop(1, c2)],
            1, null, null, GradientSpreadMethod.Pad, start, end);

        var gx = 0.22 + ((_seed >> 6) % 56) / 100.0;
        var gy = 0.20 + ((_seed >> 11) % 54) / 100.0;
        _glowBrush = new ImmutableRadialGradientBrush(new RadialGradientBrush
        {
            Center = new RelativePoint(gx, gy, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(gx, gy, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.68, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.68, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(ArcColor.WithOpacity(highlight, isDark ? 0.34 : 0.42), 0),
                new GradientStop(ArcColor.WithOpacity(highlight, 0), 1)
            }
        });

        _shapeBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(highlight, isDark ? 0.16 : 0.22));
        _accentShapeBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(c2, isDark ? 0.30 : 0.24));
        _framePen = new ImmutablePen(new ImmutableSolidColorBrush(ArcColor.WithOpacity(Colors.White, isDark ? 0.14 : 0.26)), 1);
    }
}

/// <summary>
/// One pooled photo tile on the infinite canvas: rounded artwork face, hairline rim, resting/raised shadow, keyboard focus
/// ring and zero-layout <see cref="MatrixTransform"/> positioning.
/// </summary>
internal sealed class MoodboardTile : Panel
{
    private static readonly Cursor s_handCursor = new(StandardCursorType.Hand);

    internal static Cursor HandCursor => s_handCursor;

    private readonly Border _card;
    private readonly MoodboardArtworkView _artwork;
    private readonly LazyFocusRing _focusRing;
    private IDisposable? _shadowBinding;
    private bool _hiddenAsExpandedSource;

    static MoodboardTile()
    {
        FocusableProperty.OverrideDefaultValue<MoodboardTile>(true);
        FocusAdornerProperty.OverrideDefaultValue<MoodboardTile>(null);
        ClipToBoundsProperty.OverrideDefaultValue<MoodboardTile>(false);
    }

    public MoodboardTile(InfiniteMoodboard owner)
    {
        Owner = owner;
        Cursor = s_handCursor;
        RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute);
        RenderTransform = Transform;

        _artwork = new MoodboardArtworkView(owner.OnItemRatioDiscovered);
        _card = new Border
        {
            ClipToBounds = true,
            Child = _artwork
        }.BindCornerRadius(ArcDesignTokenKind.RadiusStep14);
        ArcTokens.Bind(_card, Border.BackgroundProperty, ArcDesignTokenKind.SurfaceMuted);
        ArcTokens.Bind(_card, Border.BorderThicknessProperty, ArcDesignTokenKind.EdgeThickness);
        _shadowBinding = ArcTokens.Bind(_card, Border.BoxShadowProperty, ArcDesignTokenKind.ShadowResting);
        _card.Bind(
            Border.BorderBrushProperty,
            _card.GetResourceObservable(InfiniteMoodboardTokens.Key(InfiniteMoodboardTokenKind.TileBorderColor)),
            BindingPriority.Template);

        Children.Add(_card);
        _focusRing = new LazyFocusRing(
            this,
            InfiniteMoodboardTokens.Key(InfiniteMoodboardTokenKind.FocusRingMargin),
            ArcDesignTokens.Key(ArcDesignTokenKind.RadiusStep17));
        _focusRing.Attach(this);
    }

    internal InfiniteMoodboard Owner { get; }

    internal MatrixTransform Transform { get; } = new();

    internal MoodboardCellGeometry Geometry { get; private set; }

    internal MoodboardItem? Item { get; private set; }

    internal int VisibleIndex { get; private set; }

    internal Size SlotSize => Geometry.WorldRect.Size;

    internal Rect ScreenRect { get; set; }

    internal bool IsTileHovered { get; private set; }

    internal bool IsHiddenAsExpandedSource => _hiddenAsExpandedSource;

    internal void BindCell(MoodboardCellGeometry geometry, MoodboardItem item, int visibleIndex)
    {
        Geometry = geometry;
        Item = item;
        VisibleIndex = visibleIndex;
        IsVisible = true;
        IsHitTestVisible = true;
        Focusable = item.IsEnabled;
        IsTabStop = item.IsEnabled;
        Cursor = item.IsEnabled ? s_handCursor : Cursor.Default;
        _artwork.BindItem(item, visibleIndex);
        AutomationProperties.SetName(this, item.AccessibleName(visibleIndex));
        UpdateVisualOpacity();
    }

    internal void Deactivate()
    {
        Item = null;
        if (IsTileHovered)
        {
            IsTileHovered = false;
            SetShadow(ArcDesignTokenKind.ShadowResting);
        }
        _hiddenAsExpandedSource = false;
        IsVisible = false;
        IsHitTestVisible = false;
        Focusable = false;
        IsTabStop = false;
        _card.Opacity = 1;
    }

    private void SetShadow(ArcDesignTokenKind kind)
    {
        _shadowBinding?.Dispose();
        _shadowBinding = ArcTokens.Bind(_card, Border.BoxShadowProperty, kind);
    }

    internal void SetHiddenAsExpandedSource(bool hidden)
    {
        if (_hiddenAsExpandedSource == hidden)
        {
            return;
        }
        _hiddenAsExpandedSource = hidden;
        UpdateVisualOpacity();
    }

    internal void InvalidateArtwork() => _artwork.InvalidateArtCache();

    private void UpdateVisualOpacity()
    {
        if (_hiddenAsExpandedSource)
        {
            _card.Opacity = 0;
            return;
        }
        _card.Opacity = Item is { IsEnabled: false } ? 0.45 : 1.0;
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (Item is { IsEnabled: true })
        {
            IsTileHovered = true;
            SetShadow(ArcDesignTokenKind.ShadowRaised);
            Owner.UpdateTileTransforms();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (IsTileHovered)
        {
            IsTileHovered = false;
            SetShadow(ArcDesignTokenKind.ShadowResting);
            Owner.UpdateTileTransforms();
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _focusRing.Update();
        Owner.OnTileFocused(this);
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focusRing.Update();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new MoodboardTileAutomationPeer(this);

    private sealed class MoodboardTileAutomationPeer(MoodboardTile owner) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
    }
}

/// <summary>
/// The expanded photo surface inside the moodboard overlay: displays the same artwork as its home tile, morphs smoothly via
/// <see cref="MorphTransform"/> and acts as a focusable button that closes on activation.
/// </summary>
internal sealed class MoodboardExpandedCard : Panel
{
    private readonly Border _card;
    private readonly MoodboardArtworkView _artwork;
    private readonly LazyFocusRing _focusRing;

    static MoodboardExpandedCard()
    {
        FocusableProperty.OverrideDefaultValue<MoodboardExpandedCard>(true);
        FocusAdornerProperty.OverrideDefaultValue<MoodboardExpandedCard>(null);
        ClipToBoundsProperty.OverrideDefaultValue<MoodboardExpandedCard>(false);
    }

    public MoodboardExpandedCard()
    {
        Cursor = MoodboardTile.HandCursor;
        RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute);
        RenderTransform = MorphTransform;

        _artwork = new MoodboardArtworkView(null);
        _card = new Border
        {
            ClipToBounds = true,
            Child = _artwork
        }.BindCornerRadius(ArcDesignTokenKind.RadiusStep16);
        ArcTokens.Bind(_card, Border.BackgroundProperty, ArcDesignTokenKind.SurfaceMuted);
        ArcTokens.Bind(_card, Border.BoxShadowProperty, ArcDesignTokenKind.ShadowFloating);

        Children.Add(_card);
        _focusRing = new LazyFocusRing(
            this,
            InfiniteMoodboardTokens.Key(InfiniteMoodboardTokenKind.FocusRingMargin),
            ArcDesignTokens.Key(ArcDesignTokenKind.RadiusStep19));
        _focusRing.Attach(this);
    }

    internal InfiniteMoodboard? Owner { get; set; }

    internal MatrixTransform MorphTransform { get; } = new();

    internal void BindItem(MoodboardItem? item, int fallbackIndex) => _artwork.BindItem(item, fallbackIndex);

    internal void InvalidateArtwork() => _artwork.InvalidateArtCache();

    internal void SetMorphCornerRadius(double? radius)
    {
        if (radius.HasValue)
        {
            _card.CornerRadius = new CornerRadius(Math.Max(0, radius.Value));
        }
        else
        {
            _card.ClearValue(Border.CornerRadiusProperty);
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _focusRing.Update();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focusRing.Update();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new MoodboardExpandedCardAutomationPeer(this);

    private sealed class MoodboardExpandedCardAutomationPeer(MoodboardExpandedCard owner) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
    }
}
