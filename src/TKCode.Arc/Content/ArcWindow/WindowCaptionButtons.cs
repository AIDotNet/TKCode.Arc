using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaButton = Avalonia.Controls.Button;
using AvaloniaWindow = Avalonia.Controls.Window;

namespace TKCode.Arc;

/// <summary>
/// What minimize and maximize show while the window does not allow them (see
/// <see cref="WindowCaptionButtons.UnavailableCaptionButtons"/>).
/// </summary>
public enum UnavailableCaptionButtonMode
{
    /// <summary>The button stays in place, disabled.</summary>
    Disable,

    /// <summary>The button is hidden; the other buttons close up.</summary>
    Hide
}

/// <summary>The shape of the drawn caption buttons (see <see cref="WindowCaptionButtons.CaptionButtonVariant"/>).</summary>
public enum CaptionButtonVariant
{
    /// <summary>Small rounded buttons with spacing between them, centered in the bar. The default.</summary>
    Round,

    /// <summary>
    /// Flat rectangles as on Windows: each button is as tall as its bar, a fixed width, with no spacing or rounding; the
    /// close button turns solid danger with a white glyph under the pointer.
    /// </summary>
    Rectangle
}

/// <summary>
/// Minimize, maximize / restore and close for a window whose content reaches the top (an <see cref="ArcWindow"/> with
/// <c>IsTitleBarVisible="False"</c>), placed wherever the app draws its own header. The buttons drive the window they are
/// in and follow it: maximize shows restore while the window is maximized and is disabled while the window cannot grow
/// (<c>CanResize</c> or <c>CanMaximize</c> false), minimize while <c>CanMinimize</c> is false; with
/// <see cref="UnavailableCaptionButtons"/> set to <c>Hide</c> they are hidden instead. On Windows they tell the
/// system what they are, so the maximize button opens Snap Layouts, and the system's own tooltips show over them in place
/// of the Arc ones. <see cref="TitleBar"/> draws its own caption buttons
/// with this control; show one set per window.
/// </summary>
[TemplatePart(FullScreenButtonPart, typeof(AvaloniaButton))]
[TemplatePart(FullScreenGlyphPart, typeof(ArcGlyph))]
[TemplatePart(MinimizeButtonPart, typeof(AvaloniaButton))]
[TemplatePart(MaximizeButtonPart, typeof(AvaloniaButton))]
[TemplatePart(CloseButtonPart, typeof(AvaloniaButton))]
[TemplatePart(MaximizeGlyphPart, typeof(ArcGlyph))]
[PseudoClasses(MaximizedPseudoClass, FullScreenPseudoClass, RectanglePseudoClass)]
public class WindowCaptionButtons : TemplatedControl
{
    public const string FullScreenButtonPart = "PART_FullScreenButton";
    public const string FullScreenGlyphPart = "PART_FullScreenGlyph";
    public const string MinimizeButtonPart = "PART_MinimizeButton";
    public const string MaximizeButtonPart = "PART_MaximizeButton";
    public const string CloseButtonPart = "PART_CloseButton";
    public const string MaximizeGlyphPart = "PART_MaximizeGlyph";

    /// <summary>Set while <see cref="CaptionButtonVariant"/> is <c>Rectangle</c>.</summary>
    public const string RectanglePseudoClass = ":rectangle";

    /// <summary>Set while the window is maximized: the maximize button shows restore.</summary>
    public const string MaximizedPseudoClass = ":maximized";

    /// <summary>Set while the window is full screen: the full-screen button shows exit full screen.</summary>
    public const string FullScreenPseudoClass = ":fullscreen";

    // Set while the buttons carry caption roles where the system shows its own tooltips over them (Windows, #191).
    internal const string SystemCaptionTipsPseudoClass = ":system-caption-tips";

    /// <summary>Shows the full-screen toggle button before minimize. False by default.</summary>
    public static readonly StyledProperty<bool> ShowFullScreenButtonProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, bool>(nameof(ShowFullScreenButton));

    /// <summary>Shows the minimize button. True by default.</summary>
    public static readonly StyledProperty<bool> ShowMinimizeButtonProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, bool>(nameof(ShowMinimizeButton), true);

    /// <summary>Shows the maximize / restore button. True by default.</summary>
    public static readonly StyledProperty<bool> ShowMaximizeButtonProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, bool>(nameof(ShowMaximizeButton), true);

    /// <summary>Shows the close button. True by default.</summary>
    public static readonly StyledProperty<bool> ShowCloseButtonProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, bool>(nameof(ShowCloseButton), true);

    /// <summary>
    /// What minimize and maximize show while the window does not allow them (<c>CanMinimize</c>, or <c>CanResize</c> and
    /// <c>CanMaximize</c>, false): <c>Disable</c> (the default) keeps them disabled, <c>Hide</c> hides them. Inherited, so it
    /// can be set on the window (<see cref="ArcWindow"/>) or a <see cref="TitleBar"/>.
    /// </summary>
    public static readonly StyledProperty<UnavailableCaptionButtonMode> UnavailableCaptionButtonsProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, UnavailableCaptionButtonMode>(nameof(UnavailableCaptionButtons),
            inherits: true);

    /// <summary>
    /// True draws the buttons without driving the window: they minimize, maximize and close nothing and the system does
    /// not treat them as caption buttons. For previews, such as a mock-up of a window inside a page. False by default.
    /// </summary>
    public static readonly StyledProperty<bool> IsPreviewProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, bool>(nameof(IsPreview));

    /// <summary>
    /// The shape of the buttons: <c>Round</c> (the default) draws small rounded buttons with spacing, <c>Rectangle</c> draws
    /// flat buttons as tall as the control's bar and <c>RectangleButtonWidth</c> wide (46 by default) that touch each other,
    /// as on Windows. Inherited, so it can be set on the window (<see cref="ArcWindow"/>) or a <see cref="TitleBar"/>.
    /// </summary>
    public static readonly StyledProperty<CaptionButtonVariant> CaptionButtonVariantProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, CaptionButtonVariant>(nameof(CaptionButtonVariant),
            inherits: true);

    // Geometry comes from WindowCaptionButtonsToken; a TitleBar passes its own tokens instead (TitleBarTheme).
    internal static readonly StyledProperty<double> ButtonSizeProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, double>(nameof(ButtonSize), 30);

    internal static readonly StyledProperty<double> ButtonSpacingProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, double>(nameof(ButtonSpacing), 4);

    internal static readonly StyledProperty<double> RectangleButtonWidthProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, double>(nameof(RectangleButtonWidth), 46);

    // What the template binds the buttons' size and spacing to: ButtonSize / ButtonSpacing for Round; the Rectangle width,
    // the full height (NaN: stretch) and no spacing for Rectangle.
    internal static readonly StyledProperty<double> ButtonWidthProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, double>(nameof(ButtonWidth), 30);

    internal static readonly StyledProperty<double> ButtonHeightProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, double>(nameof(ButtonHeight), 30);

    internal static readonly StyledProperty<double> ButtonGapProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, double>(nameof(ButtonGap), 4);

    internal static readonly StyledProperty<double> GlyphSizeProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, double>(nameof(GlyphSize), 15);

    internal static readonly StyledProperty<double> MaximizeGlyphSizeProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, double>(nameof(MaximizeGlyphSize), 13);

    internal static readonly StyledProperty<double> RestoreGlyphSizeProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, double>(nameof(RestoreGlyphSize), 14);

    public WindowCaptionButtons()
    {
        SyncShape();
    }

    private static readonly ConditionalWeakTable<AvaloniaWindow, PreFullScreenState> s_preFullScreenStates = new();

    private sealed class PreFullScreenState
    {
        public WindowState Value { get; set; } = WindowState.Normal;
    }

    private AvaloniaWindow? _window;
    private AvaloniaButton? _fullScreen;
    private ArcGlyph? _fullScreenGlyph;
    private AvaloniaButton? _minimize;
    private AvaloniaButton? _maximize;
    private AvaloniaButton? _close;
    private ArcGlyph? _maximizeGlyph;
    private bool _systemShowsCaptionTips = OperatingSystem.IsWindows();

    /// <inheritdoc cref="ShowFullScreenButtonProperty"/>
    public bool ShowFullScreenButton
    {
        get => GetValue(ShowFullScreenButtonProperty);
        set => SetValue(ShowFullScreenButtonProperty, value);
    }

    /// <inheritdoc cref="ShowMinimizeButtonProperty"/>
    public bool ShowMinimizeButton
    {
        get => GetValue(ShowMinimizeButtonProperty);
        set => SetValue(ShowMinimizeButtonProperty, value);
    }

    /// <inheritdoc cref="ShowMaximizeButtonProperty"/>
    public bool ShowMaximizeButton
    {
        get => GetValue(ShowMaximizeButtonProperty);
        set => SetValue(ShowMaximizeButtonProperty, value);
    }

    /// <inheritdoc cref="ShowCloseButtonProperty"/>
    public bool ShowCloseButton
    {
        get => GetValue(ShowCloseButtonProperty);
        set => SetValue(ShowCloseButtonProperty, value);
    }

    /// <inheritdoc cref="UnavailableCaptionButtonsProperty"/>
    public UnavailableCaptionButtonMode UnavailableCaptionButtons
    {
        get => GetValue(UnavailableCaptionButtonsProperty);
        set => SetValue(UnavailableCaptionButtonsProperty, value);
    }

    /// <inheritdoc cref="IsPreviewProperty"/>
    public bool IsPreview
    {
        get => GetValue(IsPreviewProperty);
        set => SetValue(IsPreviewProperty, value);
    }

    /// <inheritdoc cref="CaptionButtonVariantProperty"/>
    public CaptionButtonVariant CaptionButtonVariant
    {
        get => GetValue(CaptionButtonVariantProperty);
        set => SetValue(CaptionButtonVariantProperty, value);
    }

    internal double RectangleButtonWidth
    {
        get => GetValue(RectangleButtonWidthProperty);
        set => SetValue(RectangleButtonWidthProperty, value);
    }

    internal double ButtonWidth => GetValue(ButtonWidthProperty);

    internal double ButtonHeight => GetValue(ButtonHeightProperty);

    internal double ButtonGap => GetValue(ButtonGapProperty);

    internal double ButtonSize
    {
        get => GetValue(ButtonSizeProperty);
        set => SetValue(ButtonSizeProperty, value);
    }

    internal double ButtonSpacing
    {
        get => GetValue(ButtonSpacingProperty);
        set => SetValue(ButtonSpacingProperty, value);
    }

    internal double GlyphSize
    {
        get => GetValue(GlyphSizeProperty);
        set => SetValue(GlyphSizeProperty, value);
    }

    internal double MaximizeGlyphSize
    {
        get => GetValue(MaximizeGlyphSizeProperty);
        set => SetValue(MaximizeGlyphSizeProperty, value);
    }

    internal double RestoreGlyphSize
    {
        get => GetValue(RestoreGlyphSizeProperty);
        set => SetValue(RestoreGlyphSizeProperty, value);
    }

    /// <summary>
    /// Whether the system shows its own tooltip over a button that carries a caption role. Windows does (it answers the
    /// non-client hit test with HTMINBUTTON, HTMAXBUTTON or HTCLOSE and shows its localized tooltip there, #191), so the
    /// Arc tooltip stays off for those buttons and only one shows. The seam lets a test take either path on any system.
    /// </summary>
    internal bool SystemShowsCaptionTips
    {
        get => _systemShowsCaptionTips;
        set
        {
            if (_systemShowsCaptionTips != value)
            {
                _systemShowsCaptionTips = value;
                SyncRoles();
            }
        }
    }

    /// <summary>The window the buttons drive, or null (a preview, or not in a window).</summary>
    internal AvaloniaWindow? Window => _window;

    /// <summary>
    /// The buttons of a <see cref="TitleBar"/>'s template: the bar decides which window they drive (only its own window's,
    /// and only while it draws them), so they never look for one themselves.
    /// </summary>
    private bool IsInTitleBar => TemplatedParent is TitleBar;

    /// <summary>Maximizes a normal window and restores a maximized one; does nothing when the window cannot be maximized.</summary>
    internal static void ToggleMaximize(AvaloniaWindow? window)
    {
        if (window is null || !window.CanResize || !window.CanMaximize)
        {
            return;
        }
        window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    /// <summary>
    /// Toggles a window between <see cref="WindowState.FullScreen"/> and its previous non-full-screen state
    /// (<see cref="WindowState.Normal"/> or <see cref="WindowState.Maximized"/>).
    /// </summary>
    internal static void ToggleFullScreen(AvaloniaWindow? window)
    {
        if (window is null)
        {
            return;
        }
        if (window.WindowState == WindowState.FullScreen)
        {
            var restore = s_preFullScreenStates.TryGetValue(window, out var saved)
                ? saved.Value
                : WindowState.Normal;
            if (restore == WindowState.FullScreen || restore == WindowState.Minimized)
            {
                restore = WindowState.Normal;
            }
            window.WindowState = restore;
        }
        else
        {
            RecordNonFullScreenState(window);
            window.WindowState = WindowState.FullScreen;
        }
    }

    internal static void RecordNonFullScreenState(AvaloniaWindow window)
    {
        if (window.WindowState is WindowState.Normal or WindowState.Maximized)
        {
            s_preFullScreenStates.GetOrCreateValue(window).Value = window.WindowState;
        }
    }

    /// <summary>Called by the hosting <see cref="TitleBar"/>: the window to drive, or null for none.</summary>
    internal void Drive(AvaloniaWindow? window) => Attach(IsPreview ? null : window);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        Unhook(_fullScreen, OnFullScreenClick);
        Unhook(_minimize, OnMinimizeClick);
        Unhook(_maximize, OnMaximizeClick);
        Unhook(_close, OnCloseClick);

        _fullScreen = e.NameScope.Find<AvaloniaButton>(FullScreenButtonPart);
        _fullScreenGlyph = e.NameScope.Find<ArcGlyph>(FullScreenGlyphPart);
        _minimize = e.NameScope.Find<AvaloniaButton>(MinimizeButtonPart);
        _maximize = e.NameScope.Find<AvaloniaButton>(MaximizeButtonPart);
        _close = e.NameScope.Find<AvaloniaButton>(CloseButtonPart);
        _maximizeGlyph = e.NameScope.Find<ArcGlyph>(MaximizeGlyphPart);
        Hook(_fullScreen, OnFullScreenClick);
        Hook(_minimize, OnMinimizeClick);
        Hook(_maximize, OnMaximizeClick);
        Hook(_close, OnCloseClick);
        SyncRoles();
        SyncButtons();
        SyncState();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (!IsInTitleBar)
        {
            Attach(FindWindow());
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Attach(null);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsPreviewProperty)
        {
            if (change.GetNewValue<bool>())
            {
                Attach(null);
            }
            else if (!IsInTitleBar)
            {
                Attach(FindWindow());
            }
        }
        else if (change.Property == MaximizeGlyphSizeProperty || change.Property == RestoreGlyphSizeProperty)
        {
            SyncState();
        }
        else if (change.Property == CaptionButtonVariantProperty || change.Property == ButtonSizeProperty
                 || change.Property == ButtonSpacingProperty || change.Property == RectangleButtonWidthProperty)
        {
            SyncShape();
        }
        else if (change.Property == ShowFullScreenButtonProperty || change.Property == ShowMinimizeButtonProperty
                 || change.Property == ShowMaximizeButtonProperty || change.Property == UnavailableCaptionButtonsProperty)
        {
            SyncButtons();
        }
    }

    /// <summary>
    /// Round buttons are <see cref="ButtonSize"/> squares with <see cref="ButtonSpacing"/> between them; Rectangle buttons
    /// are <see cref="RectangleButtonWidth"/> wide, as tall as the bar (no height: they stretch) and touch each other.
    /// </summary>
    private void SyncShape()
    {
        var rectangle = CaptionButtonVariant == CaptionButtonVariant.Rectangle;
        PseudoClasses.Set(RectanglePseudoClass, rectangle);
        SetCurrentValue(ButtonWidthProperty, rectangle ? RectangleButtonWidth : ButtonSize);
        SetCurrentValue(ButtonHeightProperty, rectangle ? double.NaN : ButtonSize);
        SetCurrentValue(ButtonGapProperty, rectangle ? 0 : ButtonSpacing);
    }

    private AvaloniaWindow? FindWindow() => IsPreview ? null : TopLevel.GetTopLevel(this) as AvaloniaWindow;

    private void Attach(AvaloniaWindow? window)
    {
        if (ReferenceEquals(window, _window))
        {
            return;
        }
        _window?.PropertyChanged -= OnWindowPropertyChanged;
        _window = window;
        window?.PropertyChanged += OnWindowPropertyChanged;
        SyncRoles();
        SyncButtons();
        SyncState();
    }

    /// <summary>
    /// While the buttons drive a window they tell the system what they are: on Windows a press on them is the system's
    /// minimize, maximize or close, and pointing at maximize opens Snap Layouts on Windows 11. Elsewhere the roles let the
    /// press through to the buttons. Buttons that drive nothing have no role, so a preview never acts as the window's.
    /// Where the system shows its own tooltip over a button with a role (<see cref="SystemShowsCaptionTips"/>), the theme's
    /// Arc tooltips are turned off (<see cref="SystemCaptionTipsPseudoClass"/>, read by the theme), so the two never show
    /// together (#191).
    /// </summary>
    private void SyncRoles()
    {
        var driven = _window is not null;
        // Full screen has no native Windows caption role; mark it User so presses never trigger title-bar dragging.
        SetRole(_fullScreen, driven ? WindowDecorationsElementRole.User : WindowDecorationsElementRole.None);
        SetRole(_minimize, driven ? WindowDecorationsElementRole.MinimizeButton : WindowDecorationsElementRole.None);
        SetRole(_maximize, driven ? WindowDecorationsElementRole.MaximizeButton : WindowDecorationsElementRole.None);
        SetRole(_close, driven ? WindowDecorationsElementRole.CloseButton : WindowDecorationsElementRole.None);
        // The theme gives the buttons their Arc tooltips only without this pseudo class.
        PseudoClasses.Set(SystemCaptionTipsPseudoClass, driven && SystemShowsCaptionTips);
    }

    private static void SetRole(AvaloniaButton? button, WindowDecorationsElementRole role)
    {
        if (button is not null)
        {
            WindowDecorationProperties.SetElementRole(button, role);
        }
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == AvaloniaWindow.WindowStateProperty)
        {
            SyncState();
        }
        else if (e.Property == AvaloniaWindow.CanResizeProperty
                 || e.Property == AvaloniaWindow.CanMaximizeProperty
                 || e.Property == AvaloniaWindow.CanMinimizeProperty)
        {
            SyncButtons();
        }
    }

    /// <summary>Maximize shows restore while the window is maximized: glyph here, tooltip and name in the theme.</summary>
    private void SyncState()
    {
        if (_window is not null)
        {
            RecordNonFullScreenState(_window);
        }
        var state = _window?.WindowState ?? WindowState.Normal;
        var maximized = state == WindowState.Maximized;
        var fullScreen = state == WindowState.FullScreen;
        PseudoClasses.Set(MaximizedPseudoClass, maximized);
        PseudoClasses.Set(FullScreenPseudoClass, fullScreen);
        if (_maximizeGlyph is not null)
        {
            _maximizeGlyph.Data = maximized ? ArcIcons.Copy : ArcIcons.Square;
            _maximizeGlyph.Size = maximized ? RestoreGlyphSize : MaximizeGlyphSize;
        }
        if (_fullScreenGlyph is not null)
        {
            _fullScreenGlyph.Data = fullScreen ? ArcIcons.Minimize2 : ArcIcons.Maximize2;
        }
    }

    /// <summary>
    /// The buttons follow what the window allows: a button the window does not allow is disabled, or hidden with
    /// <see cref="UnavailableCaptionButtonMode.Hide"/>. With no window to drive they stay enabled and shown.
    /// </summary>
    private void SyncButtons()
    {
        var window = _window;
        var hide = UnavailableCaptionButtons == UnavailableCaptionButtonMode.Hide;
        var canMinimize = window is null || window.CanMinimize;
        var canMaximize = window is null || (window.CanResize && window.CanMaximize);
        if (_fullScreen is not null)
        {
            _fullScreen.IsVisible = ShowFullScreenButton;
        }
        if (_minimize is not null)
        {
            _minimize.IsEnabled = canMinimize;
            _minimize.IsVisible = ShowMinimizeButton && (canMinimize || !hide);
        }
        if (_maximize is not null)
        {
            _maximize.IsEnabled = canMaximize;
            _maximize.IsVisible = ShowMaximizeButton && (canMaximize || !hide);
        }
    }

    private void OnFullScreenClick(object? sender, RoutedEventArgs e) => ToggleFullScreen(_window);

    private void OnMinimizeClick(object? sender, RoutedEventArgs e)
    {
        _window?.WindowState = WindowState.Minimized;
    }

    private void OnMaximizeClick(object? sender, RoutedEventArgs e) => ToggleMaximize(_window);

    private void OnCloseClick(object? sender, RoutedEventArgs e) => _window?.Close();

    private static void Hook(AvaloniaButton? button, EventHandler<RoutedEventArgs> handler)
    {
        button?.Click += handler;
    }

    private static void Unhook(AvaloniaButton? button, EventHandler<RoutedEventArgs> handler)
    {
        button?.Click -= handler;
    }
}
