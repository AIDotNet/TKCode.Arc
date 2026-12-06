using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;
using AvaloniaButton = Avalonia.Controls.Button;

namespace TKCode.Arc;

/// <summary>A single radio swatch inside <see cref="GradientMeshSwatchBar"/>.</summary>
internal sealed class GradientMeshSwatchButton : Control
{
    private static readonly Cursor s_handCursor = new(StandardCursorType.Hand);

    private GradientMeshSwatchBar? _bar;
    private int _index;
    private GradientMeshSwatch _swatch = new("Color", Colors.White);
    private bool _isSelected;
    private bool _isHovered;
    private double _hitSize = 26;
    private double _diameter = 20;
    private Color _accentColor = Colors.DodgerBlue;
    private Color _focusRingColor = Colors.DodgerBlue;
    private Color _rimColor = Color.FromArgb(64, 0, 0, 0);

    private IImmutableBrush? _fillBrush;
    private Color _fillColor;
    private ImmutablePen? _rimPen;
    private Color _rimPenColor;
    private ImmutablePen? _accentPen;
    private Color _accentPenColor;
    private ImmutablePen? _focusPen;
    private Color _focusPenColor;

    static GradientMeshSwatchButton()
    {
        FocusableProperty.OverrideDefaultValue<GradientMeshSwatchButton>(true);
        ClipToBoundsProperty.OverrideDefaultValue<GradientMeshSwatchButton>(false);
        FocusAdornerProperty.OverrideDefaultValue<GradientMeshSwatchButton>(null);
    }

    public GradientMeshSwatchButton()
    {
        Width = _hitSize;
        Height = _hitSize;
        Cursor = s_handCursor;
    }

    internal int Index => _index;
    internal bool IsSelected => _isSelected;
    internal GradientMeshSwatch Swatch => _swatch;

    internal void Configure(
        GradientMeshSwatchBar bar,
        int index,
        GradientMeshSwatch swatch,
        bool isSelected,
        bool isTabStop,
        double hitSize,
        double diameter,
        Color accentColor,
        Color focusRingColor,
        Color rimColor)
    {
        _bar = bar;
        _index = index;
        _swatch = swatch;
        _isSelected = isSelected;
        _hitSize = hitSize;
        _diameter = diameter;
        _accentColor = accentColor;
        _focusRingColor = focusRingColor;
        _rimColor = rimColor;

        IsTabStop = isTabStop;
        if (Math.Abs(Width - hitSize) > 0.05)
        {
            Width = hitSize;
            Height = hitSize;
        }
        var label = string.IsNullOrWhiteSpace(swatch.Name) ? swatch.Hex : swatch.Name;
        if (!string.Equals(AutomationProperties.GetName(this), label, StringComparison.Ordinal))
        {
            AutomationProperties.SetName(this, label);
            Tooltip.SetTip(this, label);
        }
        InvalidateVisual();
    }

    internal void SelectFromAutomation() => _bar?.PickIndex(_index, focusMethod: null);

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (e.Pointer.Type != PointerType.Touch)
        {
            _isHovered = true;
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_isHovered)
        {
            _isHovered = false;
            InvalidateVisual();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        e.Handled = true;
        _bar?.PickIndex(_index, NavigationMethod.Pointer);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_bar is null)
        {
            return;
        }
        if (e.Key == Key.Enter || e.Key == Key.Space)
        {
            _bar.PickIndex(_index, NavigationMethod.Tab);
            e.Handled = true;
            return;
        }
        if (_bar.HandleNavigationKey(_index, e.Key))
        {
            e.Handled = true;
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }
        context.FillRectangle(Brushes.Transparent, bounds);
        EnsureBrushes();

        var center = new Point(bounds.Width * 0.5, bounds.Height * 0.5);
        var radius = (_isHovered ? _diameter + 1.5 : _diameter) * 0.5;

        if (_isSelected && _accentPen is not null)
        {
            context.DrawEllipse(null, _accentPen, center, radius + 3.0, radius + 3.0);
        }
        if (Classes.Contains(":focus-visible") && _focusPen is not null)
        {
            var focusRadius = _isSelected ? radius + 5.5 : radius + 3.5;
            context.DrawEllipse(null, _focusPen, center, focusRadius, focusRadius);
        }
        context.DrawEllipse(_fillBrush, _rimPen, center, radius, radius);
    }

    private void EnsureBrushes()
    {
        if (_fillBrush is null || _fillColor != _swatch.Color)
        {
            _fillColor = _swatch.Color;
            _fillBrush = new ImmutableSolidColorBrush(_swatch.Color);
        }
        if (_rimPen is null || _rimPenColor != _rimColor)
        {
            _rimPenColor = _rimColor;
            _rimPen = new ImmutablePen(new ImmutableSolidColorBrush(_rimColor), 1.0);
        }
        if (_accentPen is null || _accentPenColor != _accentColor)
        {
            _accentPenColor = _accentColor;
            _accentPen = new ImmutablePen(new ImmutableSolidColorBrush(_accentColor), 2.0);
        }
        if (_focusPen is null || _focusPenColor != _focusRingColor)
        {
            _focusPenColor = _focusRingColor;
            _focusPen = new ImmutablePen(new ImmutableSolidColorBrush(_focusRingColor), 2.0);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GradientMeshSwatchAutomationPeer(this);

    private sealed class GradientMeshSwatchAutomationPeer : ControlAutomationPeer, ISelectionItemProvider
    {
        private readonly GradientMeshSwatchButton _button;

        public GradientMeshSwatchAutomationPeer(GradientMeshSwatchButton owner) : base(owner)
        {
            _button = owner;
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.RadioButton;

        public bool IsSelected => _button.IsSelected;

        public ISelectionProvider? SelectionContainer => null;

        public void AddToSelection() => _button.SelectFromAutomation();

        public void RemoveFromSelection()
        {
        }

        public void Select() => _button.SelectFromAutomation();
    }
}

/// <summary>
/// Accessible radiogroup of named color swatches with roving focus via <see cref="ListKeyboardNavigator"/>:
/// Arrow keys, Home, and End move focus and immediately apply the swatch to the active target.
/// </summary>
internal sealed class GradientMeshSwatchBar : WrapPanel
{
    private readonly List<GradientMeshSwatchButton> _buttons = new(12);
    private readonly ListKeyboardNavigator _navigator;
    private Action<GradientMeshSwatch>? _onPick;
    private int _selectedIndex = -1;
    private int _rovingIndex;

    public GradientMeshSwatchBar()
    {
        Orientation = Orientation.Horizontal;
        ItemSpacing = 2;
        LineSpacing = 4;
        ClipToBounds = false;
        _navigator = new ListKeyboardNavigator(
            () => _buttons.Count,
            static _ => true,
            i => i >= 0 && i < _buttons.Count ? _buttons[i].Swatch.Name : null)
        {
            Orientation = NavigationOrientation.Horizontal,
            Wrap = true
        };
    }

    internal IReadOnlyList<GradientMeshSwatchButton> Buttons => _buttons;

    internal void SetCallback(Action<GradientMeshSwatch>? onPick) => _onPick = onPick;

    internal void Sync(
        IReadOnlyList<GradientMeshSwatch> swatches,
        Color targetColor,
        string groupName,
        double hitSize,
        double diameter,
        Color accentColor,
        Color focusRingColor,
        Color rimColor)
    {
        if (!string.Equals(AutomationProperties.GetName(this), groupName, StringComparison.Ordinal))
        {
            AutomationProperties.SetName(this, groupName);
        }

        while (_buttons.Count < swatches.Count)
        {
            var btn = new GradientMeshSwatchButton();
            _buttons.Add(btn);
            Children.Add(btn);
        }
        while (_buttons.Count > swatches.Count)
        {
            var last = _buttons.Count - 1;
            var btn = _buttons[last];
            _buttons.RemoveAt(last);
            Children.Remove(btn);
        }

        _selectedIndex = -1;
        for (var i = 0; i < swatches.Count; i++)
        {
            if (GradientMeshDefaults.SameRgb(swatches[i].Color, targetColor))
            {
                _selectedIndex = i;
                break;
            }
        }
        _rovingIndex = _selectedIndex >= 0 ? _selectedIndex : Math.Clamp(_rovingIndex, 0, Math.Max(0, swatches.Count - 1));

        for (var i = 0; i < swatches.Count; i++)
        {
            _buttons[i].Configure(
                this,
                i,
                swatches[i],
                isSelected: i == _selectedIndex,
                isTabStop: i == _rovingIndex,
                hitSize,
                diameter,
                accentColor,
                focusRingColor,
                rimColor);
        }
    }

    internal void PickIndex(int index, NavigationMethod? focusMethod)
    {
        if ((uint)index >= (uint)_buttons.Count)
        {
            return;
        }
        _rovingIndex = index;
        _selectedIndex = index;
        for (var i = 0; i < _buttons.Count; i++)
        {
            _buttons[i].IsTabStop = i == _rovingIndex;
        }
        if (focusMethod is { } method)
        {
            _buttons[index].Focus(method);
        }
        _onPick?.Invoke(_buttons[index].Swatch);
    }

    internal bool HandleNavigationKey(int current, Key key)
    {
        var mapped = key switch
        {
            Key.Down => Key.Right,
            Key.Up => Key.Left,
            _ => key
        };
        var next = _navigator.Navigate(current, mapped);
        if (next is not { } targetIndex || targetIndex < 0 || targetIndex >= _buttons.Count)
        {
            return false;
        }
        PickIndex(targetIndex, NavigationMethod.Directional);
        return true;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GradientMeshSwatchBarAutomationPeer(this);

    private sealed class GradientMeshSwatchBarAutomationPeer : ControlAutomationPeer
    {
        public GradientMeshSwatchBarAutomationPeer(GradientMeshSwatchBar owner) : base(owner)
        {
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;
    }
}

/// <summary>
/// Floating frosted-glass inspector bar (docked below the canvas on compact widths) giving immediate control over
/// the selected point or base color, 9 curated swatches, custom HSV/hex picker, spread, grain, drift toggle,
/// randomize morph, Copy CSS, Save PNG, and point removal.
/// </summary>
[TemplatePart(GlassPart, typeof(GradientMeshGlassSurface))]
[TemplatePart(TargetButtonPart, typeof(AvaloniaButton))]
[TemplatePart(TargetChipPart, typeof(Border))]
[TemplatePart(TargetLabelPart, typeof(TextBlock))]
[TemplatePart(SwatchesPart, typeof(GradientMeshSwatchBar))]
[TemplatePart(CustomColorButtonPart, typeof(AvaloniaButton))]
[TemplatePart(ColorPopupPart, typeof(ArcPopup))]
[TemplatePart(RemoveButtonPart, typeof(AvaloniaButton))]
[TemplatePart(SpreadGroupPart, typeof(Control))]
[TemplatePart(SpreadSliderPart, typeof(Slider))]
[TemplatePart(SpreadValuePart, typeof(TextBlock))]
[TemplatePart(GrainSliderPart, typeof(Slider))]
[TemplatePart(GrainValuePart, typeof(TextBlock))]
[TemplatePart(AnimateSwitchPart, typeof(Switch))]
[TemplatePart(RandomizeButtonPart, typeof(AvaloniaButton))]
[TemplatePart(CopyCssButtonPart, typeof(AvaloniaButton))]
[TemplatePart(CopyCssGlyphPart, typeof(ArcGlyph))]
[TemplatePart(CopyCssLabelPart, typeof(TextBlock))]
[TemplatePart(SavePngButtonPart, typeof(AvaloniaButton))]
[TemplatePart(SavePngGlyphPart, typeof(ArcGlyph))]
[TemplatePart(SavePngLabelPart, typeof(TextBlock))]
[PseudoClasses(CompactPseudoClass)]
internal sealed class GradientMeshInspector : TemplatedControl
{
    public const string GlassPart = "PART_Glass";
    public const string TargetButtonPart = "PART_TargetButton";
    public const string TargetChipPart = "PART_TargetChip";
    public const string TargetLabelPart = "PART_TargetLabel";
    public const string SwatchesPart = "PART_Swatches";
    public const string CustomColorButtonPart = "PART_CustomColorButton";
    public const string ColorPopupPart = "PART_ColorPopup";
    public const string RemoveButtonPart = "PART_RemoveButton";
    public const string SpreadGroupPart = "PART_SpreadGroup";
    public const string SpreadSliderPart = "PART_SpreadSlider";
    public const string SpreadValuePart = "PART_SpreadValue";
    public const string GrainSliderPart = "PART_GrainSlider";
    public const string GrainValuePart = "PART_GrainValue";
    public const string AnimateSwitchPart = "PART_AnimateSwitch";
    public const string RandomizeButtonPart = "PART_RandomizeButton";
    public const string CopyCssButtonPart = "PART_CopyCssButton";
    public const string CopyCssGlyphPart = "PART_CopyCssGlyph";
    public const string CopyCssLabelPart = "PART_CopyCssLabel";
    public const string SavePngButtonPart = "PART_SavePngButton";
    public const string SavePngGlyphPart = "PART_SavePngGlyph";
    public const string SavePngLabelPart = "PART_SavePngLabel";
    public const string CompactPseudoClass = ":compact";

    private static readonly TimeSpan FeedbackResetDelay = TimeSpan.FromMilliseconds(1900);

    private GradientMesh? _owner;
    private GradientMeshGlassSurface? _glass;
    private AvaloniaButton? _targetButton;
    private Border? _targetChip;
    private TextBlock? _targetLabel;
    private GradientMeshSwatchBar? _swatches;
    private AvaloniaButton? _customColorButton;
    private ArcPopup? _colorPopup;
    private AvaloniaButton? _removeButton;
    private Control? _spreadGroup;
    private Slider? _spreadSlider;
    private TextBlock? _spreadValue;
    private Slider? _grainSlider;
    private TextBlock? _grainValue;
    private Switch? _animateSwitch;
    private AvaloniaButton? _randomizeButton;
    private AvaloniaButton? _copyCssButton;
    private ArcGlyph? _copyCssGlyph;
    private TextBlock? _copyCssLabel;
    private AvaloniaButton? _savePngButton;
    private ArcGlyph? _savePngGlyph;
    private TextBlock? _savePngLabel;

    private GradientMeshColorPad? _colorPad;
    private GradientMeshHueBar? _hueBar;
    private Input? _hexInput;
    private Border? _customPreviewChip;
    private double _pickerHue;
    private double _pickerSat = 0.8;
    private double _pickerVal = 0.9;
    private bool _syncing;
    private bool _isCompact;
    private PausableTimer? _copyTimer;
    private PausableTimer? _saveTimer;

    internal GradientMeshSwatchBar? SwatchBar => _swatches;
    internal Switch? AnimateSwitch => _animateSwitch;
    internal AvaloniaButton? RemoveButton => _removeButton;
    internal AvaloniaButton? RandomizeButton => _randomizeButton;
    internal AvaloniaButton? CopyCssButton => _copyCssButton;
    internal AvaloniaButton? SavePngButton => _savePngButton;
    internal Slider? SpreadSlider => _spreadSlider;
    internal Slider? GrainSlider => _grainSlider;
    internal ArcPopup? ColorPopup => _colorPopup;
    internal TextBlock? CopyCssLabel => _copyCssLabel;
    internal TextBlock? SavePngLabel => _savePngLabel;
    internal TextBlock? TargetLabel => _targetLabel;

    internal void AttachOwner(GradientMesh? owner)
    {
        _owner = owner;
        if (owner is null)
        {
            _copyTimer?.Stop();
            _saveTimer?.Stop();
            if (_colorPopup is not null)
            {
                _colorPopup.IsOpen = false;
            }
        }
        else
        {
            RefreshFromOwner();
        }
    }

    internal void SetCompact(bool compact)
    {
        if (_isCompact == compact)
        {
            return;
        }
        _isCompact = compact;
        PseudoClasses.Set(CompactPseudoClass, compact);
        if (_glass is not null)
        {
            _glass.IsDocked = compact;
        }
    }

    internal void FocusTarget(NavigationMethod method) => _targetButton?.Focus(method);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        DetachPartHandlers();
        base.OnApplyTemplate(e);

        _glass = e.NameScope.Find<GradientMeshGlassSurface>(GlassPart);
        _targetButton = e.NameScope.Find<AvaloniaButton>(TargetButtonPart);
        _targetChip = e.NameScope.Find<Border>(TargetChipPart);
        _targetLabel = e.NameScope.Find<TextBlock>(TargetLabelPart);
        _swatches = e.NameScope.Find<GradientMeshSwatchBar>(SwatchesPart);
        _customColorButton = e.NameScope.Find<AvaloniaButton>(CustomColorButtonPart);
        _colorPopup = e.NameScope.Find<ArcPopup>(ColorPopupPart);
        _removeButton = e.NameScope.Find<AvaloniaButton>(RemoveButtonPart);
        _spreadGroup = e.NameScope.Find<Control>(SpreadGroupPart);
        _spreadSlider = e.NameScope.Find<Slider>(SpreadSliderPart);
        _spreadValue = e.NameScope.Find<TextBlock>(SpreadValuePart);
        _grainSlider = e.NameScope.Find<Slider>(GrainSliderPart);
        _grainValue = e.NameScope.Find<TextBlock>(GrainValuePart);
        _animateSwitch = e.NameScope.Find<Switch>(AnimateSwitchPart);
        _randomizeButton = e.NameScope.Find<AvaloniaButton>(RandomizeButtonPart);
        _copyCssButton = e.NameScope.Find<AvaloniaButton>(CopyCssButtonPart);
        _copyCssGlyph = e.NameScope.Find<ArcGlyph>(CopyCssGlyphPart);
        _copyCssLabel = e.NameScope.Find<TextBlock>(CopyCssLabelPart);
        _savePngButton = e.NameScope.Find<AvaloniaButton>(SavePngButtonPart);
        _savePngGlyph = e.NameScope.Find<ArcGlyph>(SavePngGlyphPart);
        _savePngLabel = e.NameScope.Find<TextBlock>(SavePngLabelPart);

        if (_glass is not null)
        {
            _glass.IsDocked = _isCompact;
        }

        if (_targetButton is not null)
        {
            _targetButton.Click += OnTargetClicked;
        }
        _swatches?.SetCallback(OnSwatchPicked);
        if (_customColorButton is not null)
        {
            _customColorButton.Click += OnCustomColorClicked;
        }
        if (_removeButton is not null)
        {
            _removeButton.Click += OnRemoveClicked;
        }
        if (_spreadSlider is not null)
        {
            _spreadSlider.ValueChanged += OnSpreadSliderChanged;
        }
        if (_grainSlider is not null)
        {
            _grainSlider.ValueChanged += OnGrainSliderChanged;
        }
        if (_animateSwitch is not null)
        {
            _animateSwitch.IsCheckedChanged += OnAnimateSwitchChanged;
        }
        if (_randomizeButton is not null)
        {
            _randomizeButton.Click += OnRandomizeClicked;
        }
        if (_copyCssButton is not null)
        {
            _copyCssButton.Click += OnCopyCssClicked;
        }
        if (_savePngButton is not null)
        {
            _savePngButton.Click += OnSavePngClicked;
        }

        RefreshFromOwner();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _copyTimer?.Stop();
        _saveTimer?.Stop();
        if (_colorPopup is not null)
        {
            _colorPopup.IsOpen = false;
        }
    }

    private void DetachPartHandlers()
    {
        if (_targetButton is not null)
        {
            _targetButton.Click -= OnTargetClicked;
        }
        _swatches?.SetCallback(null);
        if (_customColorButton is not null)
        {
            _customColorButton.Click -= OnCustomColorClicked;
        }
        if (_removeButton is not null)
        {
            _removeButton.Click -= OnRemoveClicked;
        }
        if (_spreadSlider is not null)
        {
            _spreadSlider.ValueChanged -= OnSpreadSliderChanged;
        }
        if (_grainSlider is not null)
        {
            _grainSlider.ValueChanged -= OnGrainSliderChanged;
        }
        if (_animateSwitch is not null)
        {
            _animateSwitch.IsCheckedChanged -= OnAnimateSwitchChanged;
        }
        if (_randomizeButton is not null)
        {
            _randomizeButton.Click -= OnRandomizeClicked;
        }
        if (_copyCssButton is not null)
        {
            _copyCssButton.Click -= OnCopyCssClicked;
        }
        if (_savePngButton is not null)
        {
            _savePngButton.Click -= OnSavePngClicked;
        }
    }

    internal void RefreshFromOwner()
    {
        if (_owner is null)
        {
            return;
        }

        _syncing = true;
        try
        {
            var selected = _owner.SelectedPointIndex;
            var hasPoint = selected >= 0 && selected < _owner.WorkingPointCount;
            var targetColor = hasPoint ? _owner.GetWorkingPoint(selected).Color : _owner.BaseColor;
            var targetName = hasPoint ? $"Point {selected + 1}" : "Base";

            if (_targetLabel is not null)
            {
                _targetLabel.Text = targetName;
            }
            if (_targetChip is not null)
            {
                _targetChip.Background = new ImmutableSolidColorBrush(targetColor);
            }
            if (_targetButton is not null)
            {
                AutomationProperties.SetName(_targetButton, hasPoint
                    ? $"Editing Point {selected + 1}. Activate to switch to Base."
                    : "Editing Base color. Activate to switch to Point 1.");
            }

            var accent = _owner.ResolveAccentColor();
            var focusRing = ArcTokens.GetColor(this, ArcDesignTokenKind.FocusRing);
            var rimColor = ArcColor.WithOpacity(ArcTokens.GetColor(this, ArcDesignTokenKind.Foreground), 0.22);
            var hitSize = _owner.ReadTokenDouble(GradientMeshTokenKind.SwatchHitSize, 26);
            var diameter = _owner.ReadTokenDouble(GradientMeshTokenKind.SwatchDiameter, 20);
            var swatches = _owner.EffectivePalette;

            _swatches?.Sync(
                swatches,
                targetColor,
                $"{targetName} color",
                hitSize,
                diameter,
                accent,
                focusRing,
                rimColor);

            if (_customColorButton is not null)
            {
                AutomationProperties.SetName(_customColorButton, $"Custom color for {targetName}");
                Tooltip.SetTip(_customColorButton, $"Custom color for {targetName}");
            }

            if (_removeButton is not null)
            {
                var canRemove = hasPoint && _owner.WorkingPointCount > GradientMeshDefaults.MinPoints;
                _removeButton.IsVisible = hasPoint;
                _removeButton.IsEnabled = canRemove;
                AutomationProperties.SetName(_removeButton, hasPoint ? $"Remove point {selected + 1}" : "Remove point");
                Tooltip.SetTip(_removeButton, hasPoint ? $"Remove point {selected + 1}" : "Remove point");
            }

            if (_spreadGroup is not null)
            {
                _spreadGroup.IsVisible = hasPoint;
            }
            if (hasPoint)
            {
                var spread = GradientMeshPoint.ClampSpread(_owner.GetWorkingPoint(selected).Spread);
                if (_spreadSlider is not null)
                {
                    _spreadSlider.Value = spread;
                    AutomationProperties.SetName(_spreadSlider, $"Point {selected + 1} spread");
                }
                if (_spreadValue is not null)
                {
                    _spreadValue.Text = string.Create(CultureInfo.InvariantCulture, $"{(int)Math.Round(spread * 100.0)}%");
                }
            }

            var grain = Math.Clamp(_owner.Grain, 0.0, 1.0);
            if (_grainSlider is not null)
            {
                _grainSlider.Value = grain;
                AutomationProperties.SetName(_grainSlider, "Film grain");
            }
            if (_grainValue is not null)
            {
                _grainValue.Text = string.Create(CultureInfo.InvariantCulture, $"{(int)Math.Round(grain * 100.0)}%");
            }

            if (_animateSwitch is not null)
            {
                var fullMotion = ArcMotion.IsFull(_owner);
                _animateSwitch.IsEnabled = fullMotion;
                _animateSwitch.IsChecked = fullMotion && _owner.IsAnimated;
                AutomationProperties.SetName(_animateSwitch, "Drift animation");
                AutomationProperties.SetHelpText(_animateSwitch, fullMotion
                    ? "Toggle seamless 20-second drift loop."
                    : "Disabled while reduced motion is active.");
            }

            SyncColorPopover(targetColor);
        }
        finally
        {
            _syncing = false;
        }
    }

    internal void ShowCopyFeedback(bool succeeded)
    {
        if (_copyCssLabel is not null)
        {
            _copyCssLabel.Text = succeeded ? "Copied" : "Failed";
        }
        if (_copyCssGlyph is not null)
        {
            _copyCssGlyph.Data = succeeded ? ArcIcons.Check : ArcIcons.CircleAlert;
        }
        _copyTimer ??= new PausableTimer(FeedbackResetDelay, ResetCopyFeedback);
        _copyTimer.Restart(FeedbackResetDelay);
    }

    internal void ShowSaveFeedback(bool succeeded)
    {
        if (_savePngLabel is not null)
        {
            _savePngLabel.Text = succeeded ? "Saved" : "Failed";
        }
        if (_savePngGlyph is not null)
        {
            _savePngGlyph.Data = succeeded ? ArcIcons.Check : ArcIcons.CircleAlert;
        }
        _saveTimer ??= new PausableTimer(FeedbackResetDelay, ResetSaveFeedback);
        _saveTimer.Restart(FeedbackResetDelay);
    }

    private void ResetCopyFeedback()
    {
        if (_copyCssLabel is not null)
        {
            _copyCssLabel.Text = "Copy CSS";
        }
        if (_copyCssGlyph is not null)
        {
            _copyCssGlyph.Data = ArcIcons.Copy;
        }
    }

    private void ResetSaveFeedback()
    {
        if (_savePngLabel is not null)
        {
            _savePngLabel.Text = "Save PNG";
        }
        if (_savePngGlyph is not null)
        {
            _savePngGlyph.Data = ArcIcons.Download;
        }
    }

    private void OnTargetClicked(object? sender, RoutedEventArgs e)
    {
        if (_owner is null)
        {
            return;
        }
        if (_owner.SelectedPointIndex >= 0)
        {
            _owner.SelectBase();
        }
        else if (_owner.WorkingPointCount > 0)
        {
            _owner.SelectPoint(0);
        }
    }

    private void OnSwatchPicked(GradientMeshSwatch swatch) => _owner?.ApplyColorToTarget(swatch.Color, swatch.Name);

    private void OnCustomColorClicked(object? sender, RoutedEventArgs e)
    {
        if (_colorPopup is null || _owner is null)
        {
            return;
        }
        EnsureColorPopoverContent();
        var selected = _owner.SelectedPointIndex;
        var current = selected >= 0 && selected < _owner.WorkingPointCount
            ? _owner.GetWorkingPoint(selected).Color
            : _owner.BaseColor;
        SyncColorPopover(current);
        _colorPopup.PlacementTarget = _customColorButton;
        _colorPopup.IsOpen = !_colorPopup.IsOpen;
    }

    private void EnsureColorPopoverContent()
    {
        if (_colorPopup is null || _colorPopup.Surface is not null)
        {
            return;
        }

        _colorPad = new GradientMeshColorPad { Width = 204, Height = 136 };
        _colorPad.SaturationValueChanged += (s, v) =>
        {
            _pickerSat = s;
            _pickerVal = v;
            var c = GradientMeshHsv.ToColor(_pickerHue, _pickerSat, _pickerVal);
            UpdateCustomPopoverDisplay(c, updateInput: true);
            _owner?.ApplyColorToTarget(c, null);
        };

        _hueBar = new GradientMeshHueBar { Width = 204, Height = 14 };
        _hueBar.HueChanged += h =>
        {
            _pickerHue = h;
            _colorPad.SetHsv(_pickerHue, _pickerSat, _pickerVal);
            var c = GradientMeshHsv.ToColor(_pickerHue, _pickerSat, _pickerVal);
            UpdateCustomPopoverDisplay(c, updateInput: true);
            _owner?.ApplyColorToTarget(c, null);
        };

        _customPreviewChip = new Border
        {
            Width = 28,
            Height = 28,
            BorderThickness = new Thickness(1)
        }.BindCornerRadius(ArcDesignTokenKind.RadiusStep8);
        ArcTokens.Bind(_customPreviewChip, Border.BorderBrushProperty, ArcDesignTokenKind.Border);

        _hexInput = new Input
        {
            Size = ControlSize.Small,
            Placeholder = "#FF5F3A",
            IsLabelVisible = false,
            Label = "Hex color",
            Width = 116
        };
        _hexInput.PropertyChanged += (_, args) =>
        {
            if (_syncing || args.Property != Avalonia.Controls.TextBox.TextProperty)
            {
                return;
            }
            if (GradientMeshDefaults.TryParseHex(_hexInput.Text, out var parsed))
            {
                (_pickerHue, _pickerSat, _pickerVal) = GradientMeshHsv.FromColor(parsed, _pickerHue);
                _colorPad.SetHsv(_pickerHue, _pickerSat, _pickerVal);
                _hueBar.SetHue(_pickerHue);
                if (_customPreviewChip is not null)
                {
                    _customPreviewChip.Background = new ImmutableSolidColorBrush(parsed);
                }
                _owner?.ApplyColorToTarget(parsed, null);
            }
        };

        var doneBtn = new Button
        {
            Content = "Done",
            Variant = ButtonVariant.Ghost,
            Size = ControlSize.Small
        };
        doneBtn.Click += (_, _) =>
        {
            if (_colorPopup is not null)
            {
                _colorPopup.IsOpen = false;
            }
        };

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _customPreviewChip, _hexInput, doneBtn }
        };

        var stack = new StackPanel
        {
            Spacing = 10,
            Children = { _colorPad, _hueBar, footer }
        };

        var card = new Border
        {
            Padding = new Thickness(12),
            Child = stack
        }.BindCornerRadius(ArcDesignTokenKind.RadiusPanel);
        ArcTokens.Bind(card, Border.BackgroundProperty, ArcDesignTokenKind.SurfaceRaised);
        ArcTokens.Bind(card, Border.BorderBrushProperty, ArcDesignTokenKind.Border);
        ArcTokens.Bind(card, Border.BorderThicknessProperty, ArcDesignTokenKind.EdgeThickness);

        _colorPopup.RequestedPlacement = PlacementMode.Top;
        _colorPopup.MarginToAnchor = 10;
        _colorPopup.Child = card;
    }

    private void SyncColorPopover(Color color)
    {
        if (_colorPad is null || _hueBar is null)
        {
            return;
        }
        (_pickerHue, _pickerSat, _pickerVal) = GradientMeshHsv.FromColor(color, _pickerHue);
        _colorPad.SetHsv(_pickerHue, _pickerSat, _pickerVal);
        _hueBar.SetHue(_pickerHue);
        UpdateCustomPopoverDisplay(color, updateInput: _hexInput?.IsFocused != true);
    }

    private void UpdateCustomPopoverDisplay(Color color, bool updateInput)
    {
        if (_customPreviewChip is not null)
        {
            _customPreviewChip.Background = new ImmutableSolidColorBrush(color);
        }
        if (updateInput && _hexInput is not null)
        {
            var prev = _syncing;
            _syncing = true;
            try
            {
                _hexInput.Text = GradientMeshDefaults.ToHex(color);
            }
            finally
            {
                _syncing = prev;
            }
        }
    }

    private void OnRemoveClicked(object? sender, RoutedEventArgs e)
    {
        if (_owner is null || _owner.SelectedPointIndex < 0)
        {
            return;
        }
        _owner.RemovePoint(_owner.SelectedPointIndex);
    }

    private void OnSpreadSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_syncing || _owner is null || _owner.SelectedPointIndex < 0)
        {
            return;
        }
        _owner.SetPointSpread(_owner.SelectedPointIndex, e.NewValue);
    }

    private void OnGrainSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_syncing || _owner is null)
        {
            return;
        }
        _owner.ApplyGrainFromInspector(e.NewValue);
    }

    private void OnAnimateSwitchChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncing || _owner is null || _animateSwitch is null)
        {
            return;
        }
        _owner.ApplyAnimatedFromInspector(_animateSwitch.IsChecked == true);
    }

    private void OnRandomizeClicked(object? sender, RoutedEventArgs e) => _owner?.Randomize();

    private async void OnCopyCssClicked(object? sender, RoutedEventArgs e)
    {
        if (_owner is not null)
        {
            await _owner.CopyCssAsync();
        }
    }

    private async void OnSavePngClicked(object? sender, RoutedEventArgs e)
    {
        if (_owner is not null)
        {
            await _owner.SavePngAsync();
        }
    }
}
