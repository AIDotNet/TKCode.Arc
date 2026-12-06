using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using TKCode.Arc.Primitives;
using AvaloniaWindow = Avalonia.Controls.Window;

namespace TKCode.Arc;

/// <summary>Scope covered when a <see cref="FullScreenPanel"/> expands.</summary>
public enum FullScreenMode
{
    /// <summary>
    /// Fills the nearest <see cref="ArcOverlayHost"/> (such as an <see cref="ArcWindow"/>'s content area below the
    /// <see cref="TitleBar"/>), falling back to the window's overlay layer.
    /// </summary>
    Content,

    /// <summary>Fills the entire window overlay layer, covering the title bar without changing the OS window state.</summary>
    Window,

    /// <summary>Fills the entire window overlay layer and switches the hosting window to <see cref="WindowState.FullScreen"/>.</summary>
    System
}

/// <summary>
/// A container that can expand any panel, chart, editor or page to fill the content area, the window or the entire
/// screen without recreating its visual content or breaking bindings and state. While expanded, the content stage is
/// temporarily hosted in the target overlay layer and a same-size placeholder holds its place in the surrounding layout.
/// </summary>
[TemplatePart(SlotPart, typeof(Panel))]
[TemplatePart(StagePart, typeof(Border))]
[PseudoClasses(FullScreenPseudoClass)]
public class FullScreenPanel : ContentControl
{
    public const string SlotPart = "PART_Slot";
    public const string StagePart = "PART_Stage";

    /// <summary>Set while <see cref="IsFullScreen"/> is active.</summary>
    public const string FullScreenPseudoClass = ":fullscreen";

    /// <summary>Whether this panel is currently expanded to full screen (two-way).</summary>
    public static readonly StyledProperty<bool> IsFullScreenProperty =
        AvaloniaProperty.Register<FullScreenPanel, bool>(nameof(IsFullScreen), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Which area is covered while <see cref="IsFullScreen"/> is true (default <see cref="FullScreenMode.Content"/>).</summary>
    public static readonly StyledProperty<FullScreenMode> ModeProperty =
        AvaloniaProperty.Register<FullScreenPanel, FullScreenMode>(nameof(Mode), FullScreenMode.Content);

    /// <summary>When true (default), pressing Escape exits full screen if no inner control handled the key.</summary>
    public static readonly StyledProperty<bool> ExitOnEscapeProperty =
        AvaloniaProperty.Register<FullScreenPanel, bool>(nameof(ExitOnEscape), true);

    /// <summary>Backdrop brush painted behind the content while expanded (defaults to the theme's <c>Background</c> token).</summary>
    public static readonly StyledProperty<IBrush?> FullScreenBackgroundProperty =
        AvaloniaProperty.Register<FullScreenPanel, IBrush?>(nameof(FullScreenBackground));

    /// <summary>Padding around the content while expanded.</summary>
    public static readonly StyledProperty<Thickness> FullScreenPaddingProperty =
        AvaloniaProperty.Register<FullScreenPanel, Thickness>(nameof(FullScreenPadding));

    /// <summary>Raised when the panel enters or exits full screen.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> FullScreenChangedEvent =
        RoutedEvent.Register<FullScreenPanel, RoutedEventArgs>(nameof(FullScreenChanged), RoutingStrategies.Bubble);

    internal static readonly StyledProperty<int> OverlayZIndexProperty =
        AvaloniaProperty.Register<FullScreenPanel, int>(nameof(OverlayZIndex), 1000);

    /// <inheritdoc cref="IsFullScreenProperty"/>
    public bool IsFullScreen
    {
        get => GetValue(IsFullScreenProperty);
        set => SetValue(IsFullScreenProperty, value);
    }

    /// <inheritdoc cref="ModeProperty"/>
    public FullScreenMode Mode
    {
        get => GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    /// <inheritdoc cref="ExitOnEscapeProperty"/>
    public bool ExitOnEscape
    {
        get => GetValue(ExitOnEscapeProperty);
        set => SetValue(ExitOnEscapeProperty, value);
    }

    /// <inheritdoc cref="FullScreenBackgroundProperty"/>
    public IBrush? FullScreenBackground
    {
        get => GetValue(FullScreenBackgroundProperty);
        set => SetValue(FullScreenBackgroundProperty, value);
    }

    /// <inheritdoc cref="FullScreenPaddingProperty"/>
    public Thickness FullScreenPadding
    {
        get => GetValue(FullScreenPaddingProperty);
        set => SetValue(FullScreenPaddingProperty, value);
    }

    internal int OverlayZIndex
    {
        get => GetValue(OverlayZIndexProperty);
        set => SetValue(OverlayZIndexProperty, value);
    }

    /// <summary>Command that toggles <see cref="IsFullScreen"/>.</summary>
    public ICommand ToggleFullScreenCommand { get; }

    /// <inheritdoc cref="FullScreenChangedEvent"/>
    public event EventHandler<RoutedEventArgs>? FullScreenChanged
    {
        add => AddHandler(FullScreenChangedEvent, value);
        remove => RemoveHandler(FullScreenChangedEvent, value);
    }

    private Panel? _slot;
    private Border? _stage;
    private Panel? _overlayHost;
    private Panel? _overlayLayer;
    private TopLevel? _hookedTopLevel;
    private AvaloniaWindow? _systemWindow;
    private WindowState? _savedWindowState;
    private bool _attached;
    private bool _changing;
    private bool _pendingEnter;

    public FullScreenPanel()
    {
        ToggleFullScreenCommand = new OverlayCommand(_ => ToggleFullScreen());
    }

    /// <summary>The overlay host panel currently holding the expanded stage (for tests).</summary>
    internal Panel? OverlayHost => _overlayHost;

    /// <summary>Finds the nearest enclosing <see cref="FullScreenPanel"/> for <paramref name="visual"/>, or null.</summary>
    public static FullScreenPanel? FindAncestor(Visual visual)
    {
        ArgumentNullException.ThrowIfNull(visual);
        return visual.FindAncestorOfType<FullScreenPanel>(includeSelf: true)
               ?? (visual is ILogical logical ? logical.FindLogicalAncestorOfType<FullScreenPanel>(includeSelf: true) : null);
    }

    /// <summary>Expands this panel to full screen.</summary>
    public void EnterFullScreen() => SetCurrentValue(IsFullScreenProperty, true);

    /// <summary>Restores this panel from full screen.</summary>
    public void ExitFullScreen() => SetCurrentValue(IsFullScreenProperty, false);

    /// <summary>Toggles <see cref="IsFullScreen"/>.</summary>
    public void ToggleFullScreen() => SetCurrentValue(IsFullScreenProperty, !IsFullScreen);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        if (_overlayHost is not null)
        {
            LeaveFullScreen(syncProperty: false);
        }
        base.OnApplyTemplate(e);
        _slot = e.NameScope.Find<Panel>(SlotPart);
        _stage = e.NameScope.Find<Border>(StagePart);
        if ((_pendingEnter || IsFullScreen) && _attached)
        {
            ApplyFullScreenState(true);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        if (_pendingEnter || IsFullScreen)
        {
            ApplyFullScreenState(true);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _attached = false;
        if (_overlayHost is not null)
        {
            LeaveFullScreen(syncProperty: true);
        }
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsFullScreenProperty)
        {
            if (!_changing)
            {
                ApplyFullScreenState(change.GetNewValue<bool>());
            }
        }
        else if (change.Property == ModeProperty && _overlayHost is not null)
        {
            // Mode changed while expanded: remount onto the newly requested layer / window state.
            LeaveFullScreen(syncProperty: false);
            ApplyFullScreenState(true);
        }
        else if (change.Property == FullScreenBackgroundProperty && _overlayHost is not null)
        {
            _overlayHost.Background = FullScreenBackground;
        }
        else if (change.Property == FullScreenPaddingProperty && _overlayHost is not null)
        {
            _overlayHost.Margin = default;
            if (_stage is not null)
            {
                _stage.Padding = FullScreenPadding;
            }
        }
    }

    private void ApplyFullScreenState(bool enter)
    {
        if (enter)
        {
            if (!_attached || _slot is null || _stage is null)
            {
                _pendingEnter = true;
                return;
            }
            _pendingEnter = false;
            if (!TryEnterFullScreen())
            {
                SyncIsFullScreen(false);
                return;
            }
        }
        else
        {
            _pendingEnter = false;
            if (!LeaveFullScreen(syncProperty: false))
            {
                return;
            }
        }
        PseudoClasses.Set(FullScreenPseudoClass, _overlayHost is not null);
        RaiseEvent(new RoutedEventArgs(FullScreenChangedEvent, this));
    }

    private bool TryEnterFullScreen()
    {
        if (_overlayHost is not null || _slot is null || _stage is null)
        {
            return false;
        }
        var layer = ResolveOverlayLayer();
        if (layer is null)
        {
            return false;
        }
        var hadFocus = _stage.IsKeyboardFocusWithin;
        var slotSize = _slot.Bounds.Size;
        if (slotSize.Width > 0 && slotSize.Height > 0)
        {
            _slot.MinWidth = slotSize.Width;
            _slot.MinHeight = slotSize.Height;
        }
        _slot.Children.Remove(_stage);
        _stage.Padding = FullScreenPadding;

        var host = new Panel
        {
            Background = FullScreenBackground,
            ZIndex = OverlayZIndex
        };
        host.Children.Add(_stage);
        _overlayHost = host;
        _overlayLayer = layer;
        SizeHost();
        layer.PropertyChanged += OnOverlayLayerPropertyChanged;
        layer.Children.Add(host);

        if (TopLevel.GetTopLevel(this) is { } topLevel)
        {
            _hookedTopLevel = topLevel;
            topLevel.AddHandler(KeyDownEvent, OnTopLevelKeyDown, RoutingStrategies.Bubble);
        }
        if (Mode == FullScreenMode.System)
        {
            EnterSystemFullScreen();
        }
        if (hadFocus && _stage.Focusable)
        {
            _stage.Focus(NavigationMethod.Unspecified);
        }
        return true;
    }

    private bool LeaveFullScreen(bool syncProperty)
    {
        if (_overlayHost is not { } host)
        {
            return false;
        }
        var hadFocus = _stage?.IsKeyboardFocusWithin == true;
        if (_hookedTopLevel is { } topLevel)
        {
            topLevel.RemoveHandler(KeyDownEvent, OnTopLevelKeyDown);
            _hookedTopLevel = null;
        }
        if (_overlayLayer is { } layer)
        {
            layer.PropertyChanged -= OnOverlayLayerPropertyChanged;
            layer.Children.Remove(host);
        }
        host.Children.Clear();
        _overlayHost = null;
        _overlayLayer = null;

        if (_stage is not null && _slot is not null)
        {
            _stage.ClearValue(Border.PaddingProperty);
            _slot.ClearValue(MinWidthProperty);
            _slot.ClearValue(MinHeightProperty);
            _slot.Children.Insert(0, _stage);
            if (hadFocus && _stage.Focusable)
            {
                _stage.Focus(NavigationMethod.Unspecified);
            }
        }
        LeaveSystemFullScreen();
        if (syncProperty && IsFullScreen)
        {
            SyncIsFullScreen(false);
        }
        PseudoClasses.Set(FullScreenPseudoClass, false);
        return true;
    }

    private Panel? ResolveOverlayLayer()
    {
        if (Mode == FullScreenMode.Content)
        {
            return ArcOverlayLayer.Find(this);
        }
        // Window and System modes cover the entire window (including ArcWindow's TitleBar).
        if (TopLevel.GetTopLevel(this) is { } topLevel)
        {
            if (OverlayLayer.GetOverlayLayer(topLevel) is { } topOverlay)
            {
                return topOverlay;
            }
            var manager = topLevel.GetVisualDescendants().OfType<VisualLayerManager>().FirstOrDefault();
            if (manager is not null)
            {
                manager.EnableOverlayLayer = true;
                if (OverlayLayer.GetOverlayLayer(topLevel) is { } enabledOverlay)
                {
                    return enabledOverlay;
                }
            }
        }
        return ArcOverlayLayer.Find(this);
    }

    private void EnterSystemFullScreen()
    {
        if (TopLevel.GetTopLevel(this) is AvaloniaWindow window)
        {
            WindowCaptionButtons.RecordNonFullScreenState(window);
            _savedWindowState = window.WindowState;
            _systemWindow = window;
            window.WindowState = WindowState.FullScreen;
            window.PropertyChanged += OnSystemWindowPropertyChanged;
        }
    }

    private void LeaveSystemFullScreen()
    {
        if (_systemWindow is { } window)
        {
            window.PropertyChanged -= OnSystemWindowPropertyChanged;
            if (_savedWindowState is { } state && window.WindowState == WindowState.FullScreen)
            {
                window.WindowState = state == WindowState.FullScreen ? WindowState.Normal : state;
            }
        }
        _systemWindow = null;
        _savedWindowState = null;
    }

    private void OnSystemWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == AvaloniaWindow.WindowStateProperty && e.GetNewValue<WindowState>() != WindowState.FullScreen)
        {
            if (sender is AvaloniaWindow window)
            {
                window.PropertyChanged -= OnSystemWindowPropertyChanged;
            }
            _systemWindow = null;
            _savedWindowState = null;
            ExitFullScreen();
        }
    }

    private void OnTopLevelKeyDown(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && ExitOnEscape && e.Key == Key.Escape && _overlayHost is not null)
        {
            e.Handled = true;
            ExitFullScreen();
        }
    }

    private void OnOverlayLayerPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == BoundsProperty)
        {
            SizeHost();
        }
    }

    private void SizeHost()
    {
        if (_overlayHost is null || _overlayLayer is null)
        {
            return;
        }
        if (_overlayLayer is Canvas)
        {
            var size = _overlayLayer.Bounds.Size;
            if (size.Width <= 0 || size.Height <= 0)
            {
                size = ArcViewport.GetSize(this) ?? size;
            }
            _overlayHost.Width = size.Width;
            _overlayHost.Height = size.Height;
            Canvas.SetLeft(_overlayHost, 0);
            Canvas.SetTop(_overlayHost, 0);
        }
    }

    private void SyncIsFullScreen(bool value)
    {
        _changing = true;
        try
        {
            SetCurrentValue(IsFullScreenProperty, value);
        }
        finally
        {
            _changing = false;
        }
    }
}
