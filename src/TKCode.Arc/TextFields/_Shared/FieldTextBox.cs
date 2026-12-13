using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using TKCode.Arc.DesignTokens;
using AvaloniaTextBox = Avalonia.Controls.TextBox;

namespace TKCode.Arc;

/// <summary>
/// Base class of Arc text inputs (Input, Textarea, PasswordField, SearchField, and text-based special inputs).
/// It keeps everything Avalonia's <see cref="AvaloniaTextBox"/> does (caret, selection, IME, undo, clipboard,
/// two-way <c>Text</c>) and adds the field structure on the control itself: <see cref="Label"/>,
/// <see cref="Description"/>, <see cref="ErrorMessage"/>, <see cref="Placeholder"/>, <see cref="Size"/> and
/// <see cref="Prefix"/> / <see cref="Suffix"/> slots. A non-empty error, or a data-validation error from the
/// <c>Text</c> binding, makes the field invalid; an explicit <see cref="ErrorMessage"/> wins over validation text.
/// </summary>
/// <remarks>
/// A derived control's theme composes the shared parts: <see cref="Field"/> (label and message rows) around a
/// <see cref="FieldFrame"/> named <c>PART_Frame</c> that hosts <c>PART_ScrollViewer</c> and
/// <c>PART_TextPresenter</c>. Bind the frame's <c>IsFocusActive</c> to <c>IsFocused</c>, <c>IsInvalid</c>,
/// <c>IsReadOnly</c>, <c>Size</c>, <c>Prefix</c> and <c>Suffix</c>, and the field's <c>ErrorMessage</c> to
/// <see cref="EffectiveErrorMessage"/>.
/// </remarks>
[TemplatePart(FramePart, typeof(FieldFrame))]
[PseudoClasses(InvalidPseudoClass, SmallPseudoClass, MediumPseudoClass, LargePseudoClass)]
public abstract class FieldTextBox : AvaloniaTextBox, IFormErrorSource
{
    public const string FramePart = "PART_Frame";

    /// <summary>Set while <see cref="IsInvalid"/> is true.</summary>
    public const string InvalidPseudoClass = ":invalid";

    /// <summary><see cref="Size"/> as a pseudo-class (the themes select on these, not on the property).</summary>
    public const string SmallPseudoClass = ":small";

    /// <inheritdoc cref="SmallPseudoClass"/>
    public const string MediumPseudoClass = ":medium";

    /// <inheritdoc cref="SmallPseudoClass"/>
    public const string LargePseudoClass = ":large";

    /// <summary>The visible label above the frame; also the accessible name.</summary>
    public static readonly StyledProperty<string?> LabelProperty =
        Field.LabelProperty.AddOwner<FieldTextBox>();

    /// <summary>Helper copy under the frame (rewrites changed words in place; counts roll).</summary>
    public static readonly StyledProperty<string?> DescriptionProperty =
        Field.DescriptionProperty.AddOwner<FieldTextBox>();

    /// <summary>Error copy under the frame; non-empty makes the field invalid.</summary>
    public static readonly StyledProperty<string?> ErrorMessageProperty =
        Field.ErrorMessageProperty.AddOwner<FieldTextBox>();

    /// <summary>Invalid state; always true while an error is shown.</summary>
    public static readonly StyledProperty<bool> IsInvalidProperty =
        AvaloniaProperty.Register<FieldTextBox, bool>(nameof(IsInvalid), coerce: CoerceIsInvalid);

    /// <summary>When false the label is hidden visually but still names the field.</summary>
    public static readonly StyledProperty<bool> IsLabelVisibleProperty =
        Field.IsLabelVisibleProperty.AddOwner<FieldTextBox>(new StyledPropertyMetadata<bool>(coerce: CoerceIsLabelVisible));

    /// <summary>Frame height: Small 36, Medium 44 (default), Large 50.</summary>
    public static readonly StyledProperty<ControlSize> SizeProperty =
        Field.SizeProperty.AddOwner<FieldTextBox>();

    /// <summary>Content before the text (icon, unit, currency).</summary>
    public static readonly StyledProperty<object?> PrefixProperty =
        FieldFrame.PrefixProperty.AddOwner<FieldTextBox>();

    /// <summary>Content after the text (unit, action button).</summary>
    public static readonly StyledProperty<object?> SuffixProperty =
        FieldFrame.SuffixProperty.AddOwner<FieldTextBox>();

    /// <summary>Hint shown while the field is empty (same as <see cref="AvaloniaTextBox.PlaceholderText"/>).</summary>
    public static readonly StyledProperty<string?> PlaceholderProperty =
        AvaloniaProperty.Register<FieldTextBox, string?>(nameof(Placeholder));

    /// <inheritdoc cref="Field.LabelPlacementProperty"/>
    public static readonly AttachedProperty<FormLabelPlacement> LabelPlacementProperty =
        Field.LabelPlacementProperty.AddOwner<FieldTextBox>();

    /// <inheritdoc cref="Field.LabelWidthProperty"/>
    public static readonly AttachedProperty<double> LabelWidthProperty =
        Field.LabelWidthProperty.AddOwner<FieldTextBox>();

    /// <inheritdoc cref="Field.LabelFontWeightProperty"/>
    public static readonly AttachedProperty<FontWeight?> LabelFontWeightProperty =
        Field.LabelFontWeightProperty.AddOwner<FieldTextBox>();

    /// <inheritdoc cref="TextContextMenu.IsEnabledProperty"/>
    public static readonly AttachedProperty<bool> IsDefaultContextMenuEnabledProperty =
        TextContextMenu.IsEnabledProperty.AddOwner<FieldTextBox>();

    /// <summary>
    /// Whether right-click (and the ContextMenu key / Shift+F10) opens the default Cut / Copy / Paste menu (default true).
    /// Inherited, so a window or form can switch it off for every input inside; a <c>ContextMenu</c> or <c>ContextFlyout</c>
    /// set on the input always replaces it.
    /// </summary>
    public bool IsDefaultContextMenuEnabled { get => GetValue(IsDefaultContextMenuEnabledProperty); set => SetValue(IsDefaultContextMenuEnabledProperty, value); }

    /// <summary>Where the label sits: Top (default) or Left of the frame. Inherited from <c>arc:Field.LabelPlacement</c> on a container.</summary>
    public FormLabelPlacement LabelPlacement { get => GetValue(LabelPlacementProperty); set => SetValue(LabelPlacementProperty, value); }

    /// <summary>Width of the left label column; NaN (default) takes the widest left label of the scope, up to 240 px.</summary>
    public double LabelWidth { get => GetValue(LabelWidthProperty); set => SetValue(LabelWidthProperty, value); }

    /// <summary>
    /// Font weight of the visible field label. Set it on a container to apply it to the Arc field labels inside,
    /// or on a single field. Null uses the label's theme weight. This property only styles the label text.
    /// </summary>
    public FontWeight? LabelFontWeight { get => GetValue(LabelFontWeightProperty); set => SetValue(LabelFontWeightProperty, value); }

    /// <summary>The error actually shown: <see cref="ErrorMessage"/>, else the binding's validation message.</summary>
    public static readonly DirectProperty<FieldTextBox, string?> EffectiveErrorMessageProperty =
        AvaloniaProperty.RegisterDirect<FieldTextBox, string?>(nameof(EffectiveErrorMessage), o => o.EffectiveErrorMessage);

    internal static readonly DirectProperty<FieldTextBox, bool> HasVisibleLabelProperty =
        AvaloniaProperty.RegisterDirect<FieldTextBox, bool>(nameof(HasVisibleLabel), o => o.HasVisibleLabel);

    /// <summary>The visible label above the frame.</summary>
    public string? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    /// <summary>Helper copy under the frame.</summary>
    public string? Description { get => GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    /// <summary>Error copy under the frame.</summary>
    public string? ErrorMessage { get => GetValue(ErrorMessageProperty); set => SetValue(ErrorMessageProperty, value); }

    /// <summary>Invalid state.</summary>
    public bool IsInvalid { get => GetValue(IsInvalidProperty); set => SetValue(IsInvalidProperty, value); }

    /// <summary>Whether the label is shown.</summary>
    public bool IsLabelVisible { get => GetValue(IsLabelVisibleProperty); set => SetValue(IsLabelVisibleProperty, value); }

    /// <summary>Frame height.</summary>
    public ControlSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    /// <summary>Content before the text.</summary>
    public object? Prefix { get => GetValue(PrefixProperty); set => SetValue(PrefixProperty, value); }

    /// <summary>Content after the text.</summary>
    public object? Suffix { get => GetValue(SuffixProperty); set => SetValue(SuffixProperty, value); }

    /// <summary>Hint shown while the field is empty.</summary>
    public string? Placeholder { get => GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }

    private string? _effectiveError;
    private bool _hasVisibleLabel;

    /// <summary>The error actually shown.</summary>
    public string? EffectiveErrorMessage
    {
        get => _effectiveError;
        private set => SetAndRaise(EffectiveErrorMessageProperty, ref _effectiveError, value);
    }

    internal bool HasVisibleLabel
    {
        get => _hasVisibleLabel;
        private set => SetAndRaise(HasVisibleLabelProperty, ref _hasVisibleLabel, value);
    }

    /// <summary>The frame part of the applied template.</summary>
    protected FieldFrame? Frame { get; private set; }

    internal virtual FieldMessageSwap DefaultMessageSwap => FieldMessageSwap.Words;

    internal virtual VerticalAlignment PlaceholderVerticalAlignment => VerticalAlignment.Center;

    internal virtual TextWrapping PlaceholderTextWrapping => TextWrapping.NoWrap;

    private FieldLayout? _layout;
    private TextPresenter? _textPresenter;
    private Panel? _placeholderHost;
    private TextBlock? _placeholder;
    private IDisposable? _selectionBrushBinding;
    private bool _manageTextBrushes;
    private string? _validationMessage;
    private string? _appliedName;

    private static bool CoerceIsInvalid(AvaloniaObject target, bool value)
    {
        var box = (FieldTextBox)target;
        return value || FormFieldHost.IsInvalid(FormFieldHost.StateOf(box), !string.IsNullOrEmpty(box.ErrorMessage),
                                                !string.IsNullOrEmpty(box._validationMessage));
    }

    // Inside a form item the item draws the label, so the field's own label row stays hidden (it still names the field).
    private static bool CoerceIsLabelVisible(AvaloniaObject target, bool value)
        => value && !FormFieldHost.IsHosted((FieldTextBox)target);

    // Form.IsReadOnly (inherited) makes every text field of the form or section read-only.
    private static bool CoerceIsReadOnly(AvaloniaObject target, bool value)
        => value || ((FieldTextBox)target).GetValue(Form.IsReadOnlyProperty);

    static FieldTextBox()
    {
        IsReadOnlyProperty.OverrideMetadata<FieldTextBox>(new StyledPropertyMetadata<bool>(coerce: CoerceIsReadOnly));
    }

    protected FieldTextBox()
    {
        UpdateSizePseudoClasses();
        AddHandler(ContextRequestedEvent, (_, e) => TextContextMenu.Handle(this, e));
    }

    private void UpdateSizePseudoClasses()
    {
        var size = Size;
        PseudoClasses.Set(SmallPseudoClass, size == ControlSize.Small);
        PseudoClasses.Set(MediumPseudoClass, size == ControlSize.Medium);
        PseudoClasses.Set(LargePseudoClass, size == ControlSize.Large);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        if (_textPresenter is not null)
        {
            _textPresenter.PropertyChanged -= OnTextPresenterPropertyChanged;
        }
        _selectionBrushBinding?.Dispose();
        _selectionBrushBinding = null;
        _placeholder = null;

        base.OnApplyTemplate(e);
        Frame = e.NameScope.Find(FramePart) as FieldFrame;
        _layout = e.NameScope.Find("PART_Layout") as FieldLayout;
        if (_layout is { ManageChrome: true })
        {
            _layout.Size = Size;
            _layout.SyncChrome(Label, HasVisibleLabel, Description, EffectiveErrorMessage, DefaultMessageSwap, inheritLabelFont: true);
        }
        _textPresenter = e.NameScope.Find("PART_TextPresenter") as TextPresenter;
        _placeholderHost = e.NameScope.Find("PART_EditorHost") as Panel;
        _manageTextBrushes = _placeholderHost is not null && e.NameScope.Find("PART_Placeholder") is null;
        if (_manageTextBrushes)
        {
            SyncPlaceholder();
            SyncTextPresenterBrushes();
            SyncSelectionBrush();
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ErrorMessageProperty)
        {
            UpdateEffectiveError();
        }
        else if (change.Property == EffectiveErrorMessageProperty)
        {
            CoerceValue(IsInvalidProperty);
            _layout?.UpdateError(EffectiveErrorMessage);
            UpdateAutomation();
        }
        else if (change.Property == IsInvalidProperty)
        {
            PseudoClasses.Set(InvalidPseudoClass, IsInvalid);
        }
        else if (change.Property == LabelProperty || change.Property == DescriptionProperty)
        {
            if (change.Property == LabelProperty)
            {
                UpdateHasVisibleLabel();
                _layout?.UpdateLabel(Label, HasVisibleLabel);
            }
            else
            {
                _layout?.UpdateDescription(Description);
            }
            UpdateAutomation();
        }
        else if (change.Property == IsLabelVisibleProperty)
        {
            UpdateHasVisibleLabel();
            _layout?.UpdateLabel(Label, HasVisibleLabel);
        }
        else if (change.Property == PlaceholderProperty)
        {
            SetCurrentValue(PlaceholderTextProperty, Placeholder);
        }
        else if (change.Property == PlaceholderTextProperty)
        {
            if (_manageTextBrushes)
            {
                SyncPlaceholder();
            }
        }
        else if (change.Property == TextProperty)
        {
            if (_placeholder is not null)
            {
                UpdatePlaceholderVisibility();
            }
        }
        else if (change.Property == PlaceholderForegroundProperty)
        {
            if (_placeholder is not null)
            {
                SyncPlaceholderForeground();
            }
        }
        else if (change.Property == TextAlignmentProperty)
        {
            if (_placeholder is not null)
            {
                _placeholder.TextAlignment = TextAlignment;
            }
        }
        else if (change.Property == LineHeightProperty)
        {
            if (_placeholder is not null)
            {
                _placeholder.LineHeight = LineHeight;
            }
        }
        else if (change.Property == ForegroundProperty || change.Property == CaretBrushProperty || change.Property == SelectionForegroundBrushProperty)
        {
            if (_manageTextBrushes)
            {
                SyncTextPresenterBrushes();
            }
        }
        else if (change.Property == SelectionBrushProperty || change.Property == IsFocusedProperty
                 || change.Property == SelectionStartProperty || change.Property == SelectionEndProperty)
        {
            if (_manageTextBrushes)
            {
                SyncSelectionBrush();
            }
        }
        else if (change.Property == SizeProperty)
        {
            UpdateSizePseudoClasses();
            if (_layout is { ManageChrome: true })
            {
                _layout.Size = Size;
            }
        }
        else if (change.Property == FormFieldHost.StateProperty)
        {
            CoerceValue(IsLabelVisibleProperty);
            UpdateHasVisibleLabel();
            _layout?.UpdateLabel(Label, HasVisibleLabel);
            UpdateEffectiveError();
            UpdateAutomation();
        }
        else if (change.Property == Form.IsReadOnlyProperty)
        {
            CoerceValue(IsReadOnlyProperty);
        }
    }

    private void OnTextPresenterPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TextPresenter.PreeditTextProperty)
        {
            UpdatePlaceholderVisibility();
        }
    }

    private void SyncPlaceholder()
    {
        if (_placeholderHost is null)
        {
            return;
        }
        var text = PlaceholderText;
        if (_placeholder is null)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }
            _placeholder = new TextBlock
            {
                Name = "PART_Placeholder",
                IsHitTestVisible = false,
                VerticalAlignment = PlaceholderVerticalAlignment,
                TextWrapping = PlaceholderTextWrapping,
                TextAlignment = TextAlignment,
                LineHeight = LineHeight,
                Text = text
            };
            ArcTokens.Bind(_placeholder, TextBlock.ForegroundProperty, ArcDesignTokenKind.TextMuted, BindingPriority.Style);
            SyncPlaceholderForeground();
            if (_textPresenter is not null)
            {
                _textPresenter.PropertyChanged += OnTextPresenterPropertyChanged;
            }
            _placeholder.IsVisible = ShouldShowPlaceholder();
            _placeholderHost.Children.Insert(0, _placeholder);
            return;
        }
        _placeholder.Text = text;
        UpdatePlaceholderVisibility();
    }

    private void SyncPlaceholderForeground()
    {
        if (_placeholder is null)
        {
            return;
        }
        if (PlaceholderForeground is { } brush)
        {
            _placeholder.Foreground = brush;
        }
        else
        {
            _placeholder.ClearValue(TextBlock.ForegroundProperty);
        }
    }

    private bool ShouldShowPlaceholder() =>
        !string.IsNullOrEmpty(PlaceholderText)
        && string.IsNullOrEmpty(Text)
        && string.IsNullOrEmpty(_textPresenter?.PreeditText);

    private void UpdatePlaceholderVisibility()
    {
        if (_placeholder is not null)
        {
            _placeholder.IsVisible = ShouldShowPlaceholder();
        }
    }

    private void SyncTextPresenterBrushes()
    {
        if (_textPresenter is null)
        {
            return;
        }
        var foreground = Foreground;
        _textPresenter.CaretBrush = CaretBrush ?? foreground;
        _textPresenter.SelectionForegroundBrush = SelectionForegroundBrush ?? foreground;
    }

    private void SyncSelectionBrush()
    {
        if (_textPresenter is null)
        {
            return;
        }
        if (SelectionBrush is { } explicitBrush)
        {
            _selectionBrushBinding?.Dispose();
            _selectionBrushBinding = null;
            _textPresenter.SelectionBrush = explicitBrush;
            return;
        }
        if (_selectionBrushBinding is null)
        {
            _textPresenter.ClearValue(TextPresenter.SelectionBrushProperty);
            if (IsFocused || SelectionStart != SelectionEnd)
            {
                _selectionBrushBinding = _textPresenter.Bind(
                    TextPresenter.SelectionBrushProperty,
                    _textPresenter.GetResourceObservable(FieldTextBoxTokens.Key(FieldTextBoxTokenKind.SelectionFill)),
                    BindingPriority.Style);
            }
        }
    }

    protected override void UpdateDataValidation(AvaloniaProperty property, BindingValueType state, Exception? error)
    {
        base.UpdateDataValidation(property, state, error);
        // Text, and the typed value of a derived field (NumberField.Value, DatePicker.SelectedDate, ...): only properties
        // registered with data validation get here. Like DataValidationErrors, the last report wins.
        _validationMessage = state.HasFlag(BindingValueType.DataValidationError) || state.HasFlag(BindingValueType.BindingError)
            ? ValidationText(error)
            : null;
        UpdateEffectiveError();
    }

    private static string? ValidationText(Exception? error) => error switch
    {
        null => null,
        AggregateException aggregate when aggregate.InnerExceptions.Count > 0 => ValidationText(aggregate.InnerExceptions[0]),
        DataValidationException validation when validation.ErrorData is not null => validation.ErrorData.ToString(),
        _ => error.Message
    };

    private void UpdateHasVisibleLabel() =>
        HasVisibleLabel = IsLabelVisible && !string.IsNullOrEmpty(Label);

    private void UpdateEffectiveError()
    {
        // Inside a form item the item shows the error (and decides when), so the field's own error row stays closed.
        EffectiveErrorMessage = FormFieldHost.IsHosted(this) ? null
            : !string.IsNullOrEmpty(ErrorMessage) ? ErrorMessage : _validationMessage;
        CoerceValue(IsInvalidProperty);
    }

    /// <summary>Names the editor after its label and describes it with the description and error.</summary>
    protected virtual void UpdateAutomation()
    {
        var name = AutomationProperties.GetName(this);
        if (string.IsNullOrEmpty(name) || name == _appliedName)
        {
            _appliedName = Label;
            AutomationProperties.SetName(this, Label ?? string.Empty);
        }
        FormFieldHost.SetHelpText(this, FieldText.HelpText(Description, EffectiveErrorMessage));
    }
}
