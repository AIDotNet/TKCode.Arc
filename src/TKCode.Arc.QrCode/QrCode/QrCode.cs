using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Localization;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;
using TKCode.Arc.Qr;

namespace TKCode.Arc;

/// <summary>
/// Generates and renders a scannable ISO/IEC 18004 QR Code with Arc tokens, optional centered logo excavation,
/// configurable module and finder geometry, and built-in <see cref="Status"/> overlays (loading, expired, scanned,
/// and error).
/// <para>
/// In <see cref="QrColorScheme.Scannable"/> mode (the default), the symbol maintains dark modules on a light surface in
/// both light and dark themes so every camera and hardware scanner reads it reliably. Switching <see cref="ColorScheme"/>
/// to <see cref="QrColorScheme.Adaptive"/> binds modules and surface to the active theme's foreground and surface tokens.
/// </para>
/// </summary>
[TemplatePart(SurfacePart, typeof(Border))]
[TemplatePart(CanvasPart, typeof(QrCodeCanvas))]
[TemplatePart(OverlayHostPart, typeof(Panel))]
[PseudoClasses(SmallPseudoClass, LargePseudoClass, BorderlessPseudoClass, AdaptivePseudoClass,
    LoadingPseudoClass, ExpiredPseudoClass, ScannedPseudoClass, ErrorPseudoClass, EmptyPseudoClass, HasIconPseudoClass)]
public partial class QrCode : TemplatedControl
{
    public const string SurfacePart = "PART_Surface";
    public const string CanvasPart = "PART_Canvas";
    public const string OverlayHostPart = "PART_OverlayHost";
    public const string RefreshButtonPart = "PART_RefreshButton";

    /// <summary>Set while <see cref="Size"/> is <see cref="ControlSize.Small"/>.</summary>
    public const string SmallPseudoClass = ":small";

    /// <summary>Set while <see cref="Size"/> is <see cref="ControlSize.Large"/>.</summary>
    public const string LargePseudoClass = ":large";

    /// <summary>Set while <see cref="Variant"/> is <see cref="QrCodeVariant.Borderless"/>.</summary>
    public const string BorderlessPseudoClass = ":borderless";

    /// <summary>Set while <see cref="ColorScheme"/> is <see cref="QrColorScheme.Adaptive"/>.</summary>
    public const string AdaptivePseudoClass = ":adaptive";

    /// <summary>Set while <see cref="Status"/> is <see cref="QrCodeStatus.Loading"/>.</summary>
    public const string LoadingPseudoClass = ":loading";

    /// <summary>Set while <see cref="Status"/> is <see cref="QrCodeStatus.Expired"/>.</summary>
    public const string ExpiredPseudoClass = ":expired";

    /// <summary>Set while <see cref="Status"/> is <see cref="QrCodeStatus.Scanned"/>.</summary>
    public const string ScannedPseudoClass = ":scanned";

    /// <summary>Set while <see cref="Status"/> is <see cref="QrCodeStatus.Error"/> or encoding failed.</summary>
    public const string ErrorPseudoClass = ":error";

    /// <summary>Set while <see cref="Value"/> is null or empty.</summary>
    public const string EmptyPseudoClass = ":empty";

    /// <summary>Set while <see cref="IconSource"/> or <see cref="CenterContent"/> is set.</summary>
    public const string HasIconPseudoClass = ":has-icon";

    private const double MinIconScale = 0.10;
    private const double MaxIconScale = 0.30;

    #region Styled & Direct Properties

    /// <summary>Text or URI encoded into the QR code. Null or empty enters the <c>:empty</c> state.</summary>
    public static readonly StyledProperty<string?> ValueProperty =
        AvaloniaProperty.Register<QrCode, string?>(nameof(Value));

    /// <summary>Requested ISO/IEC 18004 error correction level (default <see cref="QrErrorCorrectionLevel.Medium"/>).</summary>
    public static readonly StyledProperty<QrErrorCorrectionLevel> ErrorCorrectionLevelProperty =
        AvaloniaProperty.Register<QrCode, QrErrorCorrectionLevel>(nameof(ErrorCorrectionLevel), QrErrorCorrectionLevel.Medium);

    /// <summary>
    /// When true (the default), upgrades the error correction level automatically if a higher level fits in the same
    /// symbol version, and ensures at least <see cref="QrErrorCorrectionLevel.High"/> when a centered icon is shown.
    /// </summary>
    public static readonly StyledProperty<bool> BoostErrorCorrectionProperty =
        AvaloniaProperty.Register<QrCode, bool>(nameof(BoostErrorCorrection), true);

    /// <summary>Smallest QR code version to use (1–40, default 1).</summary>
    public static readonly StyledProperty<int> MinVersionProperty =
        AvaloniaProperty.Register<QrCode, int>(nameof(MinVersion), QrEncoder.MinVersion);

    /// <summary>Largest QR code version to use (1–40, default 40).</summary>
    public static readonly StyledProperty<int> MaxVersionProperty =
        AvaloniaProperty.Register<QrCode, int>(nameof(MaxVersion), QrEncoder.MaxVersion);

    /// <summary>Quiet zone margin around the symbol in modules (ISO standard: 4; clamped to 0–8).</summary>
    public static readonly StyledProperty<int> QuietZoneModulesProperty =
        AvaloniaProperty.Register<QrCode, int>(nameof(QuietZoneModules), 4);

    /// <summary>Preset outer dimension: <see cref="ControlSize.Small"/> (128), <see cref="ControlSize.Medium"/> (180, default), or <see cref="ControlSize.Large"/> (240).</summary>
    public static readonly StyledProperty<ControlSize> SizeProperty =
        AvaloniaProperty.Register<QrCode, ControlSize>(nameof(Size), ControlSize.Medium);

    /// <summary>Visual framing: <see cref="QrCodeVariant.Bordered"/> (card frame, default) or <see cref="QrCodeVariant.Borderless"/>.</summary>
    public static readonly StyledProperty<QrCodeVariant> VariantProperty =
        AvaloniaProperty.Register<QrCode, QrCodeVariant>(nameof(Variant), QrCodeVariant.Bordered);

    /// <summary>Geometry of individual data modules: <see cref="QrModuleShape.Square"/> (default), <see cref="QrModuleShape.Rounded"/>, or <see cref="QrModuleShape.Dots"/>.</summary>
    public static readonly StyledProperty<QrModuleShape> ModuleShapeProperty =
        AvaloniaProperty.Register<QrCode, QrModuleShape>(nameof(ModuleShape), QrModuleShape.Square);

    /// <summary>Geometry of the three corner finder patterns (default <see cref="QrFinderShape.Auto"/>).</summary>
    public static readonly StyledProperty<QrFinderShape> FinderShapeProperty =
        AvaloniaProperty.Register<QrCode, QrFinderShape>(nameof(FinderShape), QrFinderShape.Auto);

    /// <summary>Optional brush for the three corner finder patterns; null draws them with <see cref="TemplatedControl.Foreground"/>.</summary>
    public static readonly StyledProperty<IBrush?> FinderBrushProperty =
        AvaloniaProperty.Register<QrCode, IBrush?>(nameof(FinderBrush));

    /// <summary>Default color behavior across light and dark themes (default <see cref="QrColorScheme.Scannable"/>).</summary>
    public static readonly StyledProperty<QrColorScheme> ColorSchemeProperty =
        AvaloniaProperty.Register<QrCode, QrColorScheme>(nameof(ColorScheme), QrColorScheme.Scannable);

    /// <summary>Optional centered logo image loaded asynchronously via <see cref="ArcImage"/>.</summary>
    public static readonly StyledProperty<ImageSource?> IconSourceProperty =
        AvaloniaProperty.Register<QrCode, ImageSource?>(nameof(IconSource));

    /// <summary>Optional custom content centered inside the QR code; takes precedence over <see cref="IconSource"/>.</summary>
    public static readonly StyledProperty<object?> CenterContentProperty =
        AvaloniaProperty.Register<QrCode, object?>(nameof(CenterContent));

    /// <summary>Data template used to display <see cref="CenterContent"/>.</summary>
    public static readonly StyledProperty<IDataTemplate?> CenterContentTemplateProperty =
        AvaloniaProperty.Register<QrCode, IDataTemplate?>(nameof(CenterContentTemplate));

    /// <summary>Centered icon diameter as a fraction of the symbol side length (default 0.22; clamped to 0.10–0.30).</summary>
    public static readonly StyledProperty<double> IconScaleProperty =
        AvaloniaProperty.Register<QrCode, double>(nameof(IconScale), 0.22);

    /// <summary>Padding around the centered icon inside its excavated quiet badge (default 4).</summary>
    public static readonly StyledProperty<double> IconPaddingProperty =
        AvaloniaProperty.Register<QrCode, double>(nameof(IconPadding), 4);

    /// <summary>Operational lifecycle status (default <see cref="QrCodeStatus.Active"/>).</summary>
    public static readonly StyledProperty<QrCodeStatus> StatusProperty =
        AvaloniaProperty.Register<QrCode, QrCodeStatus>(nameof(Status), QrCodeStatus.Active);

    /// <summary>Optional custom content replacing the built-in status overlay when <see cref="Status"/> is not <see cref="QrCodeStatus.Active"/>.</summary>
    public static readonly StyledProperty<object?> StatusContentProperty =
        AvaloniaProperty.Register<QrCode, object?>(nameof(StatusContent));

    /// <summary>Data template used to display <see cref="StatusContent"/>.</summary>
    public static readonly StyledProperty<IDataTemplate?> StatusContentTemplateProperty =
        AvaloniaProperty.Register<QrCode, IDataTemplate?>(nameof(StatusContentTemplate));

    /// <summary>Command executed when the user activates the refresh action in the expired or error overlay.</summary>
    public static readonly StyledProperty<ICommand?> RefreshCommandProperty =
        AvaloniaProperty.Register<QrCode, ICommand?>(nameof(RefreshCommand));

    /// <summary>Parameter passed to <see cref="RefreshCommand"/>.</summary>
    public static readonly StyledProperty<object?> RefreshCommandParameterProperty =
        AvaloniaProperty.Register<QrCode, object?>(nameof(RefreshCommandParameter));

    /// <summary>
    /// Accessible description read by screen readers. Intentionally separate from <see cref="Value"/> so sensitive
    /// payloads (such as 2FA secrets or payment tokens) are never announced verbatim.
    /// </summary>
    public static readonly StyledProperty<string?> AccessibleLabelProperty =
        AvaloniaProperty.Register<QrCode, string?>(nameof(AccessibleLabel));

    /// <summary>The currently encoded immutable QR matrix, or <see langword="null"/> when empty or failed.</summary>
    public static readonly DirectProperty<QrCode, QrMatrix?> MatrixProperty =
        AvaloniaProperty.RegisterDirect<QrCode, QrMatrix?>(nameof(Matrix), o => o.Matrix);

    /// <summary>Actual error correction level encoded in <see cref="Matrix"/> (reflects boosting and icon safety upgrade).</summary>
    public static readonly DirectProperty<QrCode, QrErrorCorrectionLevel> ActualErrorCorrectionLevelProperty =
        AvaloniaProperty.RegisterDirect<QrCode, QrErrorCorrectionLevel>(nameof(ActualErrorCorrectionLevel), o => o.ActualErrorCorrectionLevel);

    /// <summary>Encoded QR version (1–40), or 0 when no matrix is available.</summary>
    public static readonly DirectProperty<QrCode, int> VersionProperty =
        AvaloniaProperty.RegisterDirect<QrCode, int>(nameof(Version), o => o.Version);

    /// <summary>Error code from the most recent encoding attempt.</summary>
    public static readonly DirectProperty<QrCode, QrEncodeError> EncodeErrorProperty =
        AvaloniaProperty.RegisterDirect<QrCode, QrEncodeError>(nameof(EncodeError), o => o.EncodeError);

    /// <summary>Raised when the user triggers the refresh action in the expired or error overlay.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> RefreshedEvent =
        RoutedEvent.Register<QrCode, RoutedEventArgs>(nameof(Refreshed), RoutingStrategies.Bubble);

    #endregion

    #region CLR Wrappers & Events

    /// <inheritdoc cref="ValueProperty"/>
    public string? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    /// <inheritdoc cref="ErrorCorrectionLevelProperty"/>
    public QrErrorCorrectionLevel ErrorCorrectionLevel { get => GetValue(ErrorCorrectionLevelProperty); set => SetValue(ErrorCorrectionLevelProperty, value); }

    /// <inheritdoc cref="BoostErrorCorrectionProperty"/>
    public bool BoostErrorCorrection { get => GetValue(BoostErrorCorrectionProperty); set => SetValue(BoostErrorCorrectionProperty, value); }

    /// <inheritdoc cref="MinVersionProperty"/>
    public int MinVersion { get => GetValue(MinVersionProperty); set => SetValue(MinVersionProperty, value); }

    /// <inheritdoc cref="MaxVersionProperty"/>
    public int MaxVersion { get => GetValue(MaxVersionProperty); set => SetValue(MaxVersionProperty, value); }

    /// <inheritdoc cref="QuietZoneModulesProperty"/>
    public int QuietZoneModules { get => GetValue(QuietZoneModulesProperty); set => SetValue(QuietZoneModulesProperty, value); }

    /// <inheritdoc cref="SizeProperty"/>
    public ControlSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    /// <inheritdoc cref="VariantProperty"/>
    public QrCodeVariant Variant { get => GetValue(VariantProperty); set => SetValue(VariantProperty, value); }

    /// <inheritdoc cref="ModuleShapeProperty"/>
    public QrModuleShape ModuleShape { get => GetValue(ModuleShapeProperty); set => SetValue(ModuleShapeProperty, value); }

    /// <inheritdoc cref="FinderShapeProperty"/>
    public QrFinderShape FinderShape { get => GetValue(FinderShapeProperty); set => SetValue(FinderShapeProperty, value); }

    /// <inheritdoc cref="FinderBrushProperty"/>
    public IBrush? FinderBrush { get => GetValue(FinderBrushProperty); set => SetValue(FinderBrushProperty, value); }

    /// <inheritdoc cref="ColorSchemeProperty"/>
    public QrColorScheme ColorScheme { get => GetValue(ColorSchemeProperty); set => SetValue(ColorSchemeProperty, value); }

    /// <inheritdoc cref="IconSourceProperty"/>
    public ImageSource? IconSource { get => GetValue(IconSourceProperty); set => SetValue(IconSourceProperty, value); }

    /// <inheritdoc cref="CenterContentProperty"/>
    public object? CenterContent { get => GetValue(CenterContentProperty); set => SetValue(CenterContentProperty, value); }

    /// <inheritdoc cref="CenterContentTemplateProperty"/>
    public IDataTemplate? CenterContentTemplate { get => GetValue(CenterContentTemplateProperty); set => SetValue(CenterContentTemplateProperty, value); }

    /// <inheritdoc cref="IconScaleProperty"/>
    public double IconScale { get => GetValue(IconScaleProperty); set => SetValue(IconScaleProperty, value); }

    /// <inheritdoc cref="IconPaddingProperty"/>
    public double IconPadding { get => GetValue(IconPaddingProperty); set => SetValue(IconPaddingProperty, value); }

    /// <inheritdoc cref="StatusProperty"/>
    public QrCodeStatus Status { get => GetValue(StatusProperty); set => SetValue(StatusProperty, value); }

    /// <inheritdoc cref="StatusContentProperty"/>
    public object? StatusContent { get => GetValue(StatusContentProperty); set => SetValue(StatusContentProperty, value); }

    /// <inheritdoc cref="StatusContentTemplateProperty"/>
    public IDataTemplate? StatusContentTemplate { get => GetValue(StatusContentTemplateProperty); set => SetValue(StatusContentTemplateProperty, value); }

    /// <inheritdoc cref="RefreshCommandProperty"/>
    public ICommand? RefreshCommand { get => GetValue(RefreshCommandProperty); set => SetValue(RefreshCommandProperty, value); }

    /// <inheritdoc cref="RefreshCommandParameterProperty"/>
    public object? RefreshCommandParameter { get => GetValue(RefreshCommandParameterProperty); set => SetValue(RefreshCommandParameterProperty, value); }

    /// <inheritdoc cref="AccessibleLabelProperty"/>
    public string? AccessibleLabel { get => GetValue(AccessibleLabelProperty); set => SetValue(AccessibleLabelProperty, value); }

    private QrMatrix? _matrix;
    private QrErrorCorrectionLevel _actualErrorCorrectionLevel = QrErrorCorrectionLevel.Medium;
    private int _version;
    private QrEncodeError _encodeError = QrEncodeError.Empty;

    /// <inheritdoc cref="MatrixProperty"/>
    public QrMatrix? Matrix
    {
        get => _matrix;
        private set => SetAndRaise(MatrixProperty, ref _matrix, value);
    }

    /// <inheritdoc cref="ActualErrorCorrectionLevelProperty"/>
    public QrErrorCorrectionLevel ActualErrorCorrectionLevel
    {
        get => _actualErrorCorrectionLevel;
        private set => SetAndRaise(ActualErrorCorrectionLevelProperty, ref _actualErrorCorrectionLevel, value);
    }

    /// <inheritdoc cref="VersionProperty"/>
    public int Version
    {
        get => _version;
        private set => SetAndRaise(VersionProperty, ref _version, value);
    }

    /// <inheritdoc cref="EncodeErrorProperty"/>
    public QrEncodeError EncodeError
    {
        get => _encodeError;
        private set => SetAndRaise(EncodeErrorProperty, ref _encodeError, value);
    }

    /// <inheritdoc cref="RefreshedEvent"/>
    public event EventHandler<RoutedEventArgs>? Refreshed
    {
        add => AddHandler(RefreshedEvent, value);
        remove => RemoveHandler(RefreshedEvent, value);
    }

    /// <summary>Raised whenever <see cref="Matrix"/> or <see cref="EncodeError"/> is recomputed.</summary>
    public event EventHandler<QrCodeEncodedEventArgs>? Encoded;

    #endregion

    private QrCodeCanvas? _canvas;
    private Panel? _overlayHost;
    private Border? _iconHost;
    private ArcImage? _iconImage;
    private ContentPresenter? _centerPresenter;
    private Border? _statusOverlay;
    private ContentPresenter? _statusPresenter;
    private QrCodeRefreshButton? _refreshButton;
    private MotionValue<double>? _overlayMotion;
    private IDisposable? _overlayBrushBinding;
    private bool? _overlayReducedTransparency;
    private QrCodeStatus? _populatedStatus;
    private QrEncodeError _populatedError;
    private object? _populatedContent;
    private IDataTemplate? _populatedTemplate;
    private LanguageTag? _populatedLanguage;
    private string? _lastAccessibleName;
    private bool _hasIcon;
    private bool _isInitializing;
    private bool _pendingReencode;

    static QrCode()
    {
        ClipToBoundsProperty.OverrideDefaultValue<QrCode>(false);
        FocusableProperty.OverrideDefaultValue<QrCode>(false);
    }

    public QrCode()
    {
        UpdatePseudoClasses();
    }

    /// <inheritdoc />
    public override void BeginInit()
    {
        _isInitializing = true;
        base.BeginInit();
    }

    /// <inheritdoc />
    public override void EndInit()
    {
        _isInitializing = false;
        base.EndInit();
        if (_pendingReencode)
        {
            _pendingReencode = false;
            Reencode();
        }
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        DetachDynamicParts();
        base.OnApplyTemplate(e);

        _canvas = e.NameScope.Find<QrCodeCanvas>(CanvasPart);
        _overlayHost = e.NameScope.Find<Panel>(OverlayHostPart);

        SyncCanvas();
        SyncIconHost();
        SyncStatusOverlay(animate: false);
        UpdateAccessibleName();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (ArcLanguageManager.Current is { } languages)
        {
            languages.Changed += OnLanguageChanged;
        }
        ResourcesChanged += OnResourcesChanged;
        SyncCanvas();
        SyncStatusOverlay(animate: false);
        UpdateAccessibleName();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (ArcLanguageManager.Current is { } languages)
        {
            languages.Changed -= OnLanguageChanged;
        }
        ResourcesChanged -= OnResourcesChanged;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var arranged = base.ArrangeOverride(finalSize);
        UpdateIconHostSize();
        return arranged;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var prop = change.Property;

        if (prop == ValueProperty || prop == ErrorCorrectionLevelProperty || prop == BoostErrorCorrectionProperty
            || prop == MinVersionProperty || prop == MaxVersionProperty)
        {
            Reencode();
            return;
        }

        if (prop == IconSourceProperty || prop == CenterContentProperty || prop == CenterContentTemplateProperty
            || prop == IconScaleProperty || prop == IconPaddingProperty)
        {
            bool hadIcon = _hasIcon;
            _hasIcon = HasIcon;
            if (hadIcon != _hasIcon && BoostErrorCorrection && ErrorCorrectionLevel < QrErrorCorrectionLevel.High)
            {
                // Adding or removing a centered icon adjusts the target ECC floor to High.
                Reencode();
            }
            else
            {
                UpdatePseudoClasses();
                SyncCanvas();
            }
            SyncIconHost();
            return;
        }

        if (prop == QuietZoneModulesProperty || prop == ModuleShapeProperty || prop == FinderShapeProperty
            || prop == ForegroundProperty || prop == BackgroundProperty || prop == FinderBrushProperty)
        {
            SyncCanvas();
            SyncIconHostBackground();
            return;
        }

        if (prop == SizeProperty || prop == VariantProperty || prop == ColorSchemeProperty)
        {
            UpdatePseudoClasses();
            SyncCanvas();
            SyncIconHostBackground();
            return;
        }

        if (prop == StatusProperty || prop == StatusContentProperty || prop == StatusContentTemplateProperty)
        {
            UpdatePseudoClasses();
            SyncStatusOverlay(animate: prop == StatusProperty && VisualRoot is not null);
            UpdateAccessibleName();
            return;
        }

        if (prop == RefreshCommandProperty || prop == RefreshCommandParameterProperty)
        {
            if (_refreshButton is not null)
            {
                _refreshButton.Command = RefreshCommand;
                _refreshButton.CommandParameter = RefreshCommandParameter;
            }
            return;
        }

        if (prop == AccessibleLabelProperty)
        {
            UpdateAccessibleName();
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new QrCodeAutomationPeer(this);

    private bool HasIcon => CenterContent is not null || IconSource is not null;

    private bool HasEncodeFailure => EncodeError != QrEncodeError.None && EncodeError != QrEncodeError.Empty;

    private QrCodeStatus EffectiveStatus
        => Status != QrCodeStatus.Active ? Status : (HasEncodeFailure ? QrCodeStatus.Error : QrCodeStatus.Active);

    private void Reencode()
    {
        if (_isInitializing)
        {
            _pendingReencode = true;
            return;
        }

        _hasIcon = HasIcon;
        var requestedEcc = ErrorCorrectionLevel;
        if (_hasIcon && BoostErrorCorrection && requestedEcc < QrErrorCorrectionLevel.High)
        {
            requestedEcc = QrErrorCorrectionLevel.High;
        }

        var options = new QrEncodeOptions
        {
            MinVersion = MinVersion,
            MaxVersion = MaxVersion,
            BoostErrorCorrection = BoostErrorCorrection
        };

        var result = QrEncoder.TryEncode(Value, requestedEcc, options);
        EncodeError = result.Error;
        Matrix = result.Matrix;
        Version = result.Matrix?.Version ?? 0;
        ActualErrorCorrectionLevel = result.Matrix?.ErrorCorrectionLevel ?? requestedEcc;

        UpdatePseudoClasses();
        SyncCanvas();
        SyncIconHost();
        SyncStatusOverlay(animate: false);
        UpdateAccessibleName();

        Encoded?.Invoke(this, new QrCodeEncodedEventArgs(result.Matrix, result.Error));
    }

    private void UpdatePseudoClasses()
    {
        var effective = EffectiveStatus;
        PseudoClasses.Set(SmallPseudoClass, Size == ControlSize.Small);
        PseudoClasses.Set(LargePseudoClass, Size == ControlSize.Large);
        PseudoClasses.Set(BorderlessPseudoClass, Variant == QrCodeVariant.Borderless);
        PseudoClasses.Set(AdaptivePseudoClass, ColorScheme == QrColorScheme.Adaptive);
        PseudoClasses.Set(LoadingPseudoClass, effective == QrCodeStatus.Loading);
        PseudoClasses.Set(ExpiredPseudoClass, effective == QrCodeStatus.Expired);
        PseudoClasses.Set(ScannedPseudoClass, effective == QrCodeStatus.Scanned);
        PseudoClasses.Set(ErrorPseudoClass, effective == QrCodeStatus.Error);
        PseudoClasses.Set(EmptyPseudoClass, string.IsNullOrEmpty(Value));
        PseudoClasses.Set(HasIconPseudoClass, HasIcon);
    }

    private void SyncCanvas()
    {
        if (_canvas is null)
        {
            return;
        }
        _canvas.Matrix = Matrix;
        _canvas.QuietZoneModules = QuietZoneModules;
        _canvas.ModuleShape = ModuleShape;
        _canvas.FinderShape = FinderShape;
        _canvas.ModuleBrush = Foreground;
        _canvas.FinderBrush = FinderBrush;
        _canvas.CanvasBackground = Background;
        _canvas.SetIconExcavation(HasIcon && Matrix is not null, IconScale, IconPadding);
    }

    private void SyncIconHost()
    {
        if (_overlayHost is null)
        {
            return;
        }

        bool showIcon = HasIcon && Matrix is not null;
        if (!showIcon)
        {
            if (_centerPresenter is not null)
            {
                // Clear ContentTemplate before Content so user templates are never built with null.
                _centerPresenter.ContentTemplate = null;
                _centerPresenter.Content = null;
            }
            if (_iconImage is not null)
            {
                _iconImage.Source = null;
            }
            if (_iconHost is not null)
            {
                _iconHost.IsVisible = false;
            }
            return;
        }

        if (_iconHost is null)
        {
            _iconHost = new Border
            {
                Name = "PART_IconHost",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = true,
                IsHitTestVisible = false
            }.BindCornerRadius(ArcDesignTokenKind.RadiusStep8);
            // Insert below the status overlay so status overlays cover the icon too.
            _overlayHost.Children.Insert(0, _iconHost);
        }

        _iconHost.Padding = new Thickness(Math.Max(0, IconPadding));
        SyncIconHostBackground();

        if (CenterContent is not null)
        {
            if (_iconImage is not null)
            {
                _iconImage.Source = null;
            }
            _centerPresenter ??= new ContentPresenter
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            // Set Content first, then ContentTemplate, never attaching a template to null content.
            _centerPresenter.ContentTemplate = null;
            _centerPresenter.Content = CenterContent;
            _centerPresenter.ContentTemplate = CenterContentTemplate;
            if (!ReferenceEquals(_iconHost.Child, _centerPresenter))
            {
                _iconHost.Child = _centerPresenter;
            }
        }
        else
        {
            if (_centerPresenter is not null)
            {
                _centerPresenter.ContentTemplate = null;
                _centerPresenter.Content = null;
            }
            _iconImage ??= new ArcImage
            {
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            _iconImage.Source = IconSource;
            if (!ReferenceEquals(_iconHost.Child, _iconImage))
            {
                _iconHost.Child = _iconImage;
            }
        }

        _iconHost.IsVisible = true;
        UpdateIconHostSize();
    }

    private void SyncIconHostBackground()
    {
        if (_iconHost is not null)
        {
            _iconHost.Background = Background;
        }
    }

    private void UpdateIconHostSize()
    {
        if (_iconHost is null || !_iconHost.IsVisible || _canvas is null || Matrix is null)
        {
            return;
        }
        var symRect = _canvas.GetSymbolRect(_canvas.Bounds.Size);
        if (symRect.Width <= 0)
        {
            return;
        }
        double scale = Math.Clamp(IconScale, MinIconScale, MaxIconScale);
        double badgeSide = Math.Round(symRect.Width * scale + Math.Max(0, IconPadding) * 2);
        badgeSide = Math.Clamp(badgeSide, 16, symRect.Width * 0.36);
        if (Math.Abs(_iconHost.Width - badgeSide) > 0.01 || Math.Abs(_iconHost.Height - badgeSide) > 0.01)
        {
            _iconHost.Width = badgeSide;
            _iconHost.Height = badgeSide;
        }
    }

    private void SyncStatusOverlay(bool animate)
    {
        if (_overlayHost is null)
        {
            return;
        }

        var effective = EffectiveStatus;
        bool show = effective != QrCodeStatus.Active;

        if (!show)
        {
            ApplyCanvasBlur(false);
            if (_statusOverlay is null)
            {
                return;
            }
            if (animate && ArcMotion.GetEffectiveLevel(this) != ArcMotionLevel.Off)
            {
                AnimateOverlayOpacity(0, hideOnComplete: true);
            }
            else
            {
                _overlayMotion?.Jump(0);
                ClearStatusOverlayContent();
                _statusOverlay.Opacity = 0;
                _statusOverlay.IsVisible = false;
            }
            return;
        }

        EnsureStatusOverlay();
        PopulateStatusOverlay(effective);
        ApplyCanvasBlur(true);

        _statusOverlay!.IsVisible = true;
        if (animate && ArcMotion.GetEffectiveLevel(this) != ArcMotionLevel.Off)
        {
            AnimateOverlayOpacity(1, hideOnComplete: false);
        }
        else
        {
            _overlayMotion?.Jump(1);
            _statusOverlay.Opacity = 1;
        }
    }

    private void EnsureStatusOverlay()
    {
        if (_statusOverlay is not null || _overlayHost is null)
        {
            return;
        }
        _statusOverlay = new Border
        {
            Name = "PART_StatusOverlay",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Opacity = 0,
            IsVisible = false
        };
        UpdateOverlaySurfaceBrush();
        _statusOverlay.Bind(Decorator.PaddingProperty, _statusOverlay.GetResourceObservable(QrCodeTokenKind.OverlayPadding));
        _overlayHost.Children.Add(_statusOverlay);
    }

    private void UpdateOverlaySurfaceBrush()
    {
        if (_statusOverlay is null)
        {
            return;
        }
        bool reduceTransparency = TryGetReduceTransparency();
        if (_overlayReducedTransparency == reduceTransparency && _overlayBrushBinding is not null)
        {
            return;
        }
        _overlayBrushBinding?.Dispose();
        _overlayReducedTransparency = reduceTransparency;
        _overlayBrushBinding = reduceTransparency
            ? ArcTokens.Bind(_statusOverlay, Border.BackgroundProperty, ArcDesignTokenKind.Surface)
            : _statusOverlay.Bind(Border.BackgroundProperty, _statusOverlay.GetResourceObservable(QrCodeTokenKind.OverlayScrim));
    }

    private void PopulateStatusOverlay(QrCodeStatus status)
    {
        if (_statusOverlay is null)
        {
            return;
        }

        var currentLanguage = ArcLanguageManager.Current?.Language;
        if (_populatedStatus == status
            && _populatedError == EncodeError
            && ReferenceEquals(_populatedContent, StatusContent)
            && ReferenceEquals(_populatedTemplate, StatusContentTemplate)
            && _populatedLanguage == currentLanguage
            && _statusOverlay.Child is not null)
        {
            return;
        }

        _populatedStatus = status;
        _populatedError = EncodeError;
        _populatedContent = StatusContent;
        _populatedTemplate = StatusContentTemplate;
        _populatedLanguage = currentLanguage;

        if (_refreshButton is not null)
        {
            _refreshButton.Click -= OnRefreshButtonClick;
            _refreshButton = null;
        }

        if (StatusContent is not null)
        {
            _statusPresenter ??= new ContentPresenter
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _statusPresenter.ContentTemplate = null;
            _statusPresenter.Content = StatusContent;
            _statusPresenter.ContentTemplate = StatusContentTemplate;
            _statusOverlay.Child = _statusPresenter;
            return;
        }

        if (_statusPresenter is not null)
        {
            _statusPresenter.ContentTemplate = null;
            _statusPresenter.Content = null;
        }

        var panel = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        panel.Bind(StackPanel.SpacingProperty, panel.GetResourceObservable(QrCodeTokenKind.StatusGap));

        switch (status)
        {
            case QrCodeStatus.Loading:
            {
                var spinner = new ArcSpinner
                {
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                spinner.Bind(Layoutable.WidthProperty, spinner.GetResourceObservable(QrCodeTokenKind.StatusIconSize));
                spinner.Bind(Layoutable.HeightProperty, spinner.GetResourceObservable(QrCodeTokenKind.StatusIconSize));
                ArcTokens.Bind(spinner, ArcSpinner.ForegroundProperty, ArcDesignTokenKind.Accent);
                panel.Children.Add(spinner);
                panel.Children.Add(CreateStatusLabel(QrCodeLangResources.Get(QrCodeLangResourceKind.LoadingText)));
                break;
            }
            case QrCodeStatus.Scanned:
            {
                var check = new StrokeDrawGlyph
                {
                    Data = ArcIcons.Check,
                    DrawOnAttach = true,
                    StrokeThickness = 2.2,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                check.Bind(StrokeDrawGlyph.SizeProperty, check.GetResourceObservable(QrCodeTokenKind.StatusIconSize));
                ArcTokens.Bind(check, StrokeDrawGlyph.ForegroundProperty, ArcDesignTokenKind.Success);
                panel.Children.Add(check);
                panel.Children.Add(CreateStatusLabel(QrCodeLangResources.Get(QrCodeLangResourceKind.ScannedText)));
                break;
            }
            case QrCodeStatus.Expired:
            case QrCodeStatus.Error:
            {
                var glyph = new ArcGlyph
                {
                    Data = status == QrCodeStatus.Expired ? ArcIcons.CircleAlert : ArcIcons.TriangleAlert,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                glyph.Bind(ArcGlyph.SizeProperty, glyph.GetResourceObservable(QrCodeTokenKind.StatusIconSize));
                ArcTokens.Bind(glyph, ArcGlyph.ForegroundProperty,
                    status == QrCodeStatus.Expired ? ArcDesignTokenKind.Warning : ArcDesignTokenKind.Danger);
                panel.Children.Add(glyph);

                string message = status == QrCodeStatus.Expired
                    ? QrCodeLangResources.Get(QrCodeLangResourceKind.ExpiredText)
                    : EncodeError == QrEncodeError.DataTooLong
                        ? QrCodeLangResources.Get(QrCodeLangResourceKind.ErrorDataTooLong)
                        : QrCodeLangResources.Get(QrCodeLangResourceKind.ErrorGeneric);
                panel.Children.Add(CreateStatusLabel(message));

                var button = CreateRefreshButton();
                panel.Children.Add(button);
                break;
            }
        }

        _statusOverlay.Child = panel;
    }

    private static TextBlock CreateStatusLabel(string text)
    {
        var label = new TextBlock
        {
            Text = text,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        ArcTokens.Bind(label, TextBlock.ForegroundProperty, ArcDesignTokenKind.Foreground);
        ArcTokens.Bind(label, TextBlock.FontFamilyProperty, ArcDesignTokenKind.BodyFontFamily);
        ArcTokens.Bind(label, TextBlock.FontSizeProperty, ArcDesignTokenKind.TypeXS);
        ArcTokens.Bind(label, TextBlock.FontWeightProperty, ArcDesignTokenKind.WeightMedium);
        return label;
    }

    private QrCodeRefreshButton CreateRefreshButton()
    {
        var label = QrCodeLangResources.Get(QrCodeLangResourceKind.RefreshAction);
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var icon = new ArcGlyph
        {
            Data = ArcIcons.RefreshCw,
            Size = 13,
            VerticalAlignment = VerticalAlignment.Center
        };
        var text = new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center
        };
        content.Children.Add(icon);
        content.Children.Add(text);

        var button = new QrCodeRefreshButton
        {
            Name = RefreshButtonPart,
            HorizontalAlignment = HorizontalAlignment.Center,
            Content = content,
            Command = RefreshCommand,
            CommandParameter = RefreshCommandParameter
        };
        AutomationProperties.SetName(button, label);
        button.Click += OnRefreshButtonClick;
        _refreshButton = button;
        return button;
    }

    private void OnRefreshButtonClick(object? sender, RoutedEventArgs e)
    {
        RaiseEvent(new RoutedEventArgs(RefreshedEvent, this));
    }

    private void ClearStatusOverlayContent()
    {
        _populatedStatus = null;
        _populatedContent = null;
        _populatedTemplate = null;
        _populatedLanguage = null;
        if (_refreshButton is not null)
        {
            _refreshButton.Click -= OnRefreshButtonClick;
            _refreshButton = null;
        }
        if (_statusPresenter is not null)
        {
            _statusPresenter.ContentTemplate = null;
            _statusPresenter.Content = null;
        }
        if (_statusOverlay is not null)
        {
            _statusOverlay.Child = null;
        }
    }

    private void AnimateOverlayOpacity(double target, bool hideOnComplete)
    {
        if (_statusOverlay is null)
        {
            return;
        }
        // MotionValue drives the fade so rapid Active <-> Loading/Expired flips interrupt smoothly and tear down the
        // hidden overlay children only after the exit completes (ControlTheme transitions cannot run a hide callback).
        if (_overlayMotion is null)
        {
            _overlayMotion = new MotionValue<double>(this, _statusOverlay.Opacity, MotionVectors.Double);
            _overlayMotion.Changed += v =>
            {
                if (_statusOverlay is not null)
                {
                    _statusOverlay.Opacity = Math.Clamp(v, 0, 1);
                }
            };
        }
        var duration = ArcMotion.IsFull(this) ? ArcMotionPresets.Fast : ArcMotionPresets.Instant;
        _ = RunOverlayFadeAsync(target, duration, hideOnComplete);
    }

    private async Task RunOverlayFadeAsync(double target, TimeSpan duration, bool hideOnComplete)
    {
        if (_overlayMotion is null)
        {
            return;
        }
        bool completed = await _overlayMotion.AnimateTo(target, MotionSpec.Tween(duration, ArcEasings.Standard));
        if (completed && hideOnComplete && _statusOverlay is not null && EffectiveStatus == QrCodeStatus.Active)
        {
            ClearStatusOverlayContent();
            _statusOverlay.IsVisible = false;
        }
    }

    private void ApplyCanvasBlur(bool blurred)
    {
        if (_canvas is null)
        {
            return;
        }
        if (!blurred || !ArcMotion.IsFull(this) || TryGetReduceTransparency())
        {
            _canvas.Effect = null;
            return;
        }
        _canvas.Effect = ArcBlur.Get(4);
    }

    private bool TryGetReduceTransparency()
        => this.TryFindResource(ArcDesignTokenKind.ReduceTransparency, ActualThemeVariant, out var value)
           && value is bool reduced && reduced;

    private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e)
    {
        if (EffectiveStatus != QrCodeStatus.Active && StatusContent is null && _statusOverlay is not null && _statusOverlay.IsVisible)
        {
            PopulateStatusOverlay(EffectiveStatus);
        }
        UpdateAccessibleName();
    }

    private void OnResourcesChanged(object? sender, ResourcesChangedEventArgs e)
    {
        UpdateOverlaySurfaceBrush();
        ApplyCanvasBlur(EffectiveStatus != QrCodeStatus.Active);
    }

    private void DetachDynamicParts()
    {
        ClearStatusOverlayContent();
        _overlayBrushBinding?.Dispose();
        _overlayBrushBinding = null;
        _overlayReducedTransparency = null;
        if (_centerPresenter is not null)
        {
            _centerPresenter.ContentTemplate = null;
            _centerPresenter.Content = null;
        }
        if (_iconImage is not null)
        {
            _iconImage.Source = null;
        }
        _overlayHost?.Children.Clear();
        _iconHost = null;
        _statusOverlay = null;
        _canvas = null;
        _overlayHost = null;
    }

    private void UpdateAccessibleName()
    {
        string baseName = !string.IsNullOrWhiteSpace(AccessibleLabel)
            ? AccessibleLabel!
            : QrCodeLangResources.Get(QrCodeLangResourceKind.DefaultAccessibleName);

        var status = EffectiveStatus;
        string fullName = status switch
        {
            QrCodeStatus.Loading => $"{baseName} ({QrCodeLangResources.Get(QrCodeLangResourceKind.LoadingText)})",
            QrCodeStatus.Expired => $"{baseName} ({QrCodeLangResources.Get(QrCodeLangResourceKind.ExpiredText)})",
            QrCodeStatus.Scanned => $"{baseName} ({QrCodeLangResources.Get(QrCodeLangResourceKind.ScannedText)})",
            QrCodeStatus.Error => $"{baseName} ({(EncodeError == QrEncodeError.DataTooLong ? QrCodeLangResources.Get(QrCodeLangResourceKind.ErrorDataTooLong) : QrCodeLangResources.Get(QrCodeLangResourceKind.ErrorGeneric))})",
            _ => baseName
        };

        if (!string.Equals(_lastAccessibleName, fullName, StringComparison.Ordinal))
        {
            _lastAccessibleName = fullName;
            AutomationProperties.SetName(this, fullName);
        }
    }

    private sealed class QrCodeAutomationPeer : ControlAutomationPeer
    {
        public QrCodeAutomationPeer(QrCode owner) : base(owner)
        {
        }

        protected override AutomationControlType GetAutomationControlTypeCore()
            => AutomationControlType.Image;
    }
}
