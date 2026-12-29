using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;
using AvaloniaTextBox = Avalonia.Controls.TextBox;

namespace TKCode.Arc;

/// <summary>Minimal single-line editor lazily instantiated by <see cref="LazyValueField"/> only while editing.</summary>
internal sealed class LazyValueFieldEditor : AvaloniaTextBox
{
    protected override Type StyleKeyOverride => typeof(LazyValueFieldEditor);
}

/// <summary>
/// A zero-editor-at-rest value field designed for high-density live telemetry and parameter screens (HMI/SCADA/PLC).
/// At rest (<see cref="IsEditing"/> is <c>false</c>), only a lightweight display surface and text block exist in the
/// visual tree — no <see cref="AvaloniaTextBox"/>, no <see cref="ScrollViewer"/>, no validation message host, and no
/// swap animations. Entering edit mode lazily mounts the default editor (or <see cref="EditorTemplate"/>), focuses
/// it, and removes it on commit or cancel.
/// </summary>
[TemplatePart(HostPart, typeof(Panel))]
[TemplatePart(FramePart, typeof(Border))]
[TemplatePart(ContentHostPart, typeof(DockPanel))]
[TemplatePart(ValueTextPart, typeof(TextBlock))]
[PseudoClasses(EditingPseudoClass, DirtyPseudoClass, ReadOnlyPseudoClass, EmptyPseudoClass, InvalidPseudoClass,
    SmallPseudoClass, LargePseudoClass)]
public class LazyValueField : TemplatedControl
{
    /// <summary>Name of the root host panel that holds the frame and lazy keyboard focus ring.</summary>
    public const string HostPart = "PART_Host";

    /// <summary>Name of the visual frame border.</summary>
    public const string FramePart = "PART_Frame";

    /// <summary>Name of the dock panel hosting optional label, optional unit, value display, and the lazy editor.</summary>
    public const string ContentHostPart = "PART_ContentHost";

    /// <summary>Name of the lightweight resting value text block.</summary>
    public const string ValueTextPart = "PART_ValueText";

    /// <summary>Set while an editor is mounted (<see cref="IsEditing"/> is true).</summary>
    public const string EditingPseudoClass = ":editing";

    /// <summary>Set while the field has an uncommitted draft or differs from <see cref="OriginalValue"/>.</summary>
    public const string DirtyPseudoClass = ":dirty";

    /// <summary>Set while <see cref="IsReadOnly"/> is true.</summary>
    public const string ReadOnlyPseudoClass = ":readonly";

    /// <summary>Set while the displayed value is empty and showing <see cref="PlaceholderText"/>.</summary>
    public const string EmptyPseudoClass = ":empty";

    /// <summary>Set while <see cref="IsInvalid"/> is true.</summary>
    public const string InvalidPseudoClass = ":invalid";

    /// <summary>Set while <see cref="Size"/> is <see cref="ControlSize.Small"/>.</summary>
    public const string SmallPseudoClass = ":small";

    /// <summary>Set while <see cref="Size"/> is <see cref="ControlSize.Large"/>.</summary>
    public const string LargePseudoClass = ":large";

    /// <summary>The bound value (two-way). External updates refresh the resting display without clobbering active edits.</summary>
    public static readonly StyledProperty<string?> ValueProperty =
        AvaloniaProperty.Register<LazyValueField, string?>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>
    /// Optional baseline value for dirty tracking in <see cref="LazyValueCommitMode.Immediate"/> mode. When non-null,
    /// <see cref="IsDirty"/> is true whenever the current value differs from <see cref="OriginalValue"/>.
    /// </summary>
    public static readonly StyledProperty<string?> OriginalValueProperty =
        AvaloniaProperty.Register<LazyValueField, string?>(nameof(OriginalValue));

    /// <summary>Optional compact inline label (lazily materialized only when non-empty; also provides the accessible name).</summary>
    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<LazyValueField, string?>(nameof(Label));

    /// <summary>Optional unit or suffix text such as <c>"°C"</c> or <c>"bar"</c> (lazily materialized only when non-empty).</summary>
    public static readonly StyledProperty<string?> UnitProperty =
        AvaloniaProperty.Register<LazyValueField, string?>(nameof(Unit));

    /// <summary>Fallback text shown when the displayed value is null or empty.</summary>
    public static readonly StyledProperty<string?> PlaceholderTextProperty =
        AvaloniaProperty.Register<LazyValueField, string?>(nameof(PlaceholderText));

    /// <summary>When true, disables editing completely and never instantiates an editor.</summary>
    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<LazyValueField, bool>(nameof(IsReadOnly));

    /// <summary>Shows the invalid border state.</summary>
    public static readonly StyledProperty<bool> IsInvalidProperty =
        AvaloniaProperty.Register<LazyValueField, bool>(nameof(IsInvalid));

    /// <summary>Field height and padding preset (<see cref="ControlSize.Small"/>, <see cref="ControlSize.Medium"/>, <see cref="ControlSize.Large"/>).</summary>
    public static readonly StyledProperty<ControlSize> SizeProperty =
        AvaloniaProperty.Register<LazyValueField, ControlSize>(nameof(Size), ControlSize.Medium);

    /// <summary>Controls whether completing an edit writes to <see cref="Value"/> immediately or stages a dirty draft for batch <see cref="Commit"/>.</summary>
    public static readonly StyledProperty<LazyValueCommitMode> CommitModeProperty =
        AvaloniaProperty.Register<LazyValueField, LazyValueCommitMode>(nameof(CommitMode), LazyValueCommitMode.Immediate);

    /// <summary>When true (default), moving focus out of the active editor commits the edit; when false, losing focus cancels it.</summary>
    public static readonly StyledProperty<bool> CommitOnLostFocusProperty =
        AvaloniaProperty.Register<LazyValueField, bool>(nameof(CommitOnLostFocus), true);

    /// <summary>When true (default), entering edit mode selects all text in the default editor.</summary>
    public static readonly StyledProperty<bool> SelectAllOnEditProperty =
        AvaloniaProperty.Register<LazyValueField, bool>(nameof(SelectAllOnEdit), true);

    /// <summary>
    /// Whether external <see cref="Value"/> updates trigger a subtle opacity pulse. Defaults to <c>false</c> so
    /// high-frequency telemetry polling incurs zero animations and zero per-update allocations.
    /// </summary>
    public static readonly StyledProperty<bool> AnimateExternalUpdatesProperty =
        AvaloniaProperty.Register<LazyValueField, bool>(nameof(AnimateExternalUpdates));

    /// <summary>
    /// In <see cref="LazyValueCommitMode.Deferred"/> mode, preserves the user's dirty <see cref="DraftValue"/> when
    /// external polling updates <see cref="Value"/> (default <c>true</c>).
    /// </summary>
    public static readonly StyledProperty<bool> PreserveDirtyOnExternalUpdateProperty =
        AvaloniaProperty.Register<LazyValueField, bool>(nameof(PreserveDirtyOnExternalUpdate), true);

    /// <summary>
    /// Optional custom editor template lazily instantiated while editing. Receives a
    /// <see cref="LazyValueFieldEditContext"/> as its content and <c>DataContext</c>.
    /// </summary>
    public static readonly StyledProperty<IDataTemplate?> EditorTemplateProperty =
        AvaloniaProperty.Register<LazyValueField, IDataTemplate?>(nameof(EditorTemplate));

    /// <summary>Optional formatter applied to the resting display text without mutating <see cref="Value"/>.</summary>
    public static readonly StyledProperty<Func<string?, string>?> ValueFormatterProperty =
        AvaloniaProperty.Register<LazyValueField, Func<string?, string>?>(nameof(ValueFormatter));

    /// <summary>Optional synchronous validator checked before committing an edit; returning <c>false</c> marks <see cref="IsInvalid"/> and rejects the commit.</summary>
    public static readonly StyledProperty<Func<string?, bool>?> ValidatorProperty =
        AvaloniaProperty.Register<LazyValueField, Func<string?, bool>?>(nameof(Validator));

    /// <summary>Horizontal alignment of the resting value text.</summary>
    public static readonly StyledProperty<TextAlignment> ValueTextAlignmentProperty =
        AvaloniaProperty.Register<LazyValueField, TextAlignment>(nameof(ValueTextAlignment), TextAlignment.Left);

    /// <summary>True while the lazy editor is mounted in the visual tree.</summary>
    public static readonly DirectProperty<LazyValueField, bool> IsEditingProperty =
        AvaloniaProperty.RegisterDirect<LazyValueField, bool>(nameof(IsEditing), o => o.IsEditing);

    /// <summary>True when a deferred draft is pending or <see cref="Value"/> differs from <see cref="OriginalValue"/>.</summary>
    public static readonly DirectProperty<LazyValueField, bool> IsDirtyProperty =
        AvaloniaProperty.RegisterDirect<LazyValueField, bool>(nameof(IsDirty), o => o.IsDirty);

    /// <summary>The uncommitted draft value staged in <see cref="LazyValueCommitMode.Deferred"/> mode; null when clean.</summary>
    public static readonly DirectProperty<LazyValueField, string?> DraftValueProperty =
        AvaloniaProperty.RegisterDirect<LazyValueField, string?>(nameof(DraftValue), o => o.DraftValue);

    /// <summary>The formatted text currently rendered at rest.</summary>
    public static readonly DirectProperty<LazyValueField, string> DisplayTextProperty =
        AvaloniaProperty.RegisterDirect<LazyValueField, string>(nameof(DisplayText), o => o.DisplayText);

    /// <summary>Raised whenever <see cref="Value"/> changes (programmatically or from user commit).</summary>
    public static readonly RoutedEvent<LazyValueChangedEventArgs> ValueChangedEvent =
        RoutedEvent.Register<LazyValueField, LazyValueChangedEventArgs>(nameof(ValueChanged), RoutingStrategies.Bubble);

    /// <summary>Raised when an edit or deferred draft is committed to <see cref="Value"/>.</summary>
    public static readonly RoutedEvent<LazyValueCommittedEventArgs> ValueCommittedEvent =
        RoutedEvent.Register<LazyValueField, LazyValueCommittedEventArgs>(nameof(ValueCommitted), RoutingStrategies.Bubble);

    /// <summary>Raised when the field enters edit mode and mounts its editor.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> EditStartedEvent =
        RoutedEvent.Register<LazyValueField, RoutedEventArgs>(nameof(EditStarted), RoutingStrategies.Bubble);

    /// <summary>Raised when an active edit is canceled.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> EditCanceledEvent =
        RoutedEvent.Register<LazyValueField, RoutedEventArgs>(nameof(EditCanceled), RoutingStrategies.Bubble);

    private Panel? _host;
    private DockPanel? _contentHost;
    private TextBlock? _valueText;
    private TextBlock? _labelText;
    private TextBlock? _unitText;
    private LazyValueFieldEditor? _editor;
    private ContentPresenter? _templateHost;
    private LazyValueFieldEditContext? _editContext;
    private ConcentricFocusRing? _focusRing;
    private MotionValue<double>? _updatePulse;

    private bool _isEditing;
    private bool _isDirty;
    private string? _draftValue;
    private string _displayText = string.Empty;
    private NavigationMethod _editNavigationMethod = NavigationMethod.Tab;
    private bool _closingEditor;
    private bool _syncingValue;
    private bool _validatorInvalid;

    static LazyValueField()
    {
        FocusableProperty.OverrideDefaultValue<LazyValueField>(true);
        ClipToBoundsProperty.OverrideDefaultValue<LazyValueField>(false);
    }

    /// <summary>Initializes a new <see cref="LazyValueField"/>.</summary>
    public LazyValueField()
    {
        UpdateSizePseudoClasses();
        RefreshDisplayText();
    }

    /// <inheritdoc cref="ValueProperty"/>
    public string? Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <inheritdoc cref="OriginalValueProperty"/>
    public string? OriginalValue
    {
        get => GetValue(OriginalValueProperty);
        set => SetValue(OriginalValueProperty, value);
    }

    /// <inheritdoc cref="LabelProperty"/>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc cref="UnitProperty"/>
    public string? Unit
    {
        get => GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    /// <inheritdoc cref="PlaceholderTextProperty"/>
    public string? PlaceholderText
    {
        get => GetValue(PlaceholderTextProperty);
        set => SetValue(PlaceholderTextProperty, value);
    }

    /// <inheritdoc cref="IsReadOnlyProperty"/>
    public bool IsReadOnly
    {
        get => GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    /// <inheritdoc cref="IsInvalidProperty"/>
    public bool IsInvalid
    {
        get => GetValue(IsInvalidProperty);
        set => SetValue(IsInvalidProperty, value);
    }

    /// <inheritdoc cref="SizeProperty"/>
    public ControlSize Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <inheritdoc cref="CommitModeProperty"/>
    public LazyValueCommitMode CommitMode
    {
        get => GetValue(CommitModeProperty);
        set => SetValue(CommitModeProperty, value);
    }

    /// <inheritdoc cref="CommitOnLostFocusProperty"/>
    public bool CommitOnLostFocus
    {
        get => GetValue(CommitOnLostFocusProperty);
        set => SetValue(CommitOnLostFocusProperty, value);
    }

    /// <inheritdoc cref="SelectAllOnEditProperty"/>
    public bool SelectAllOnEdit
    {
        get => GetValue(SelectAllOnEditProperty);
        set => SetValue(SelectAllOnEditProperty, value);
    }

    /// <inheritdoc cref="AnimateExternalUpdatesProperty"/>
    public bool AnimateExternalUpdates
    {
        get => GetValue(AnimateExternalUpdatesProperty);
        set => SetValue(AnimateExternalUpdatesProperty, value);
    }

    /// <inheritdoc cref="PreserveDirtyOnExternalUpdateProperty"/>
    public bool PreserveDirtyOnExternalUpdate
    {
        get => GetValue(PreserveDirtyOnExternalUpdateProperty);
        set => SetValue(PreserveDirtyOnExternalUpdateProperty, value);
    }

    /// <inheritdoc cref="EditorTemplateProperty"/>
    public IDataTemplate? EditorTemplate
    {
        get => GetValue(EditorTemplateProperty);
        set => SetValue(EditorTemplateProperty, value);
    }

    /// <inheritdoc cref="ValueFormatterProperty"/>
    public Func<string?, string>? ValueFormatter
    {
        get => GetValue(ValueFormatterProperty);
        set => SetValue(ValueFormatterProperty, value);
    }

    /// <inheritdoc cref="ValidatorProperty"/>
    public Func<string?, bool>? Validator
    {
        get => GetValue(ValidatorProperty);
        set => SetValue(ValidatorProperty, value);
    }

    /// <inheritdoc cref="ValueTextAlignmentProperty"/>
    public TextAlignment ValueTextAlignment
    {
        get => GetValue(ValueTextAlignmentProperty);
        set => SetValue(ValueTextAlignmentProperty, value);
    }

    /// <inheritdoc cref="IsEditingProperty"/>
    public bool IsEditing
    {
        get => _isEditing;
        private set
        {
            if (SetAndRaise(IsEditingProperty, ref _isEditing, value))
            {
                PseudoClasses.Set(EditingPseudoClass, value);
                if (_focusRing is not null)
                {
                    _focusRing.IsAllowed = !value;
                    _focusRing.Update();
                }
            }
        }
    }

    /// <inheritdoc cref="IsDirtyProperty"/>
    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            if (SetAndRaise(IsDirtyProperty, ref _isDirty, value))
            {
                PseudoClasses.Set(DirtyPseudoClass, value);
            }
        }
    }

    /// <inheritdoc cref="DraftValueProperty"/>
    public string? DraftValue
    {
        get => _draftValue;
        private set => SetAndRaise(DraftValueProperty, ref _draftValue, value);
    }

    /// <inheritdoc cref="DisplayTextProperty"/>
    public string DisplayText
    {
        get => _displayText;
        private set => SetAndRaise(DisplayTextProperty, ref _displayText, value);
    }

    /// <inheritdoc cref="ValueChangedEvent"/>
    public event EventHandler<LazyValueChangedEventArgs>? ValueChanged
    {
        add => AddHandler(ValueChangedEvent, value);
        remove => RemoveHandler(ValueChangedEvent, value);
    }

    /// <inheritdoc cref="ValueCommittedEvent"/>
    public event EventHandler<LazyValueCommittedEventArgs>? ValueCommitted
    {
        add => AddHandler(ValueCommittedEvent, value);
        remove => RemoveHandler(ValueCommittedEvent, value);
    }

    /// <inheritdoc cref="EditStartedEvent"/>
    public event EventHandler<RoutedEventArgs>? EditStarted
    {
        add => AddHandler(EditStartedEvent, value);
        remove => RemoveHandler(EditStartedEvent, value);
    }

    /// <inheritdoc cref="EditCanceledEvent"/>
    public event EventHandler<RoutedEventArgs>? EditCanceled
    {
        add => AddHandler(EditCanceledEvent, value);
        remove => RemoveHandler(EditCanceledEvent, value);
    }

    /// <summary>Enters edit mode by lazily instantiating and focusing the editor.</summary>
    /// <returns><c>true</c> if edit mode started; <c>false</c> when read-only, disabled, or already editing.</returns>
    public bool BeginEdit() => BeginEditCore(NavigationMethod.Tab);

    /// <summary>
    /// Finishes the active edit session and unmounts the editor. In <see cref="LazyValueCommitMode.Immediate"/> mode
    /// this writes directly to <see cref="Value"/>; in <see cref="LazyValueCommitMode.Deferred"/> mode it updates
    /// <see cref="DraftValue"/> and <see cref="IsDirty"/> without mutating <see cref="Value"/>.
    /// </summary>
    /// <returns><c>true</c> if editing completed; <c>false</c> if not editing or <see cref="Validator"/> rejected the value.</returns>
    public bool CommitEdit() => CommitEditCore(restoreFocus: false);

    /// <summary>Cancels the active edit session, unmounts the editor, and restores the resting display.</summary>
    public void CancelEdit() => CancelEditCore(restoreFocus: false);

    /// <summary>
    /// Commits any active edit and any pending <see cref="LazyValueCommitMode.Deferred"/> draft into
    /// <see cref="Value"/>, clears <see cref="IsDirty"/>, and raises <see cref="ValueCommitted"/>.
    /// </summary>
    /// <returns><c>true</c> if a value was committed; <c>false</c> if nothing was pending or validation failed.</returns>
    public bool Commit()
    {
        if (IsEditing)
        {
            if (!TryReadActiveEditorValue(out var activeValue, out var shouldWrite))
            {
                return false;
            }
            if (!ValidateCandidate(activeValue))
            {
                return false;
            }
            UnmountEditor(restoreFocus: false);
            ClearValidatorInvalid();
            if (!shouldWrite)
            {
                DraftValue = null;
                UpdateDirtyState();
                RefreshDisplayText();
                return true;
            }
            return ApplyCommittedValue(activeValue);
        }

        if (CommitMode == LazyValueCommitMode.Deferred && IsDirty)
        {
            var draft = _draftValue;
            if (!ValidateCandidate(draft))
            {
                return false;
            }
            ClearValidatorInvalid();
            return ApplyCommittedValue(draft);
        }

        return false;
    }

    /// <summary>
    /// Cancels any active edit, discards any pending deferred draft (or restores <see cref="OriginalValue"/> in
    /// immediate mode), clears <see cref="IsDirty"/>, and refreshes the resting display.
    /// </summary>
    public void Revert()
    {
        if (IsEditing)
        {
            UnmountEditor(restoreFocus: false);
        }
        ClearValidatorInvalid();
        DraftValue = null;
        if (CommitMode == LazyValueCommitMode.Immediate && OriginalValue is not null)
        {
            SetValueInternal(OriginalValue);
        }
        IsDirty = false;
        RefreshDisplayText();
    }

    /// <summary>Clears <see cref="IsDirty"/> and adopts the current <see cref="Value"/> as clean.</summary>
    public void ResetDirty()
    {
        DraftValue = null;
        if (OriginalValue is not null)
        {
            SetCurrentValue(OriginalValueProperty, Value);
        }
        IsDirty = false;
        RefreshDisplayText();
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (IsEditing)
        {
            UnmountEditor(restoreFocus: false);
        }
        DetachOptionalParts();

        _host = e.NameScope.Find<Panel>(HostPart);
        _contentHost = e.NameScope.Find<DockPanel>(ContentHostPart);
        _valueText = e.NameScope.Find<TextBlock>(ValueTextPart);

        _focusRing ??= new ConcentricFocusRing(
            this,
            LazyValueFieldTokens.Key(LazyValueFieldTokenKind.FocusRingMargin),
            () => CornerRadius);
        _focusRing.IsAllowed = !IsEditing;
        _focusRing.Attach(_host);

        SyncLabelPart();
        SyncUnitPart();
        RefreshDisplayText();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (IsEditing)
        {
            UnmountEditor(restoreFocus: false);
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _focusRing?.Update();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focusRing?.Update();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Handled || IsEditing || IsReadOnly || !IsEnabled)
        {
            return;
        }
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            e.Handled = true;
            BeginEditCore(NavigationMethod.Pointer);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || IsEditing || IsReadOnly || !IsEnabled)
        {
            return;
        }
        if (e.Key is Key.Enter or Key.F2 or Key.Space)
        {
            e.Handled = true;
            BeginEditCore(NavigationMethod.Tab);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ValueProperty)
        {
            var oldValue = change.GetOldValue<string?>();
            var newValue = change.GetNewValue<string?>();
            RaiseEvent(new LazyValueChangedEventArgs(ValueChangedEvent, oldValue, newValue));

            if (!_syncingValue)
            {
                OnExternalValueChanged();
            }
        }
        else if (change.Property == OriginalValueProperty)
        {
            UpdateDirtyState();
        }
        else if (change.Property == LabelProperty)
        {
            SyncLabelPart();
        }
        else if (change.Property == UnitProperty)
        {
            SyncUnitPart();
        }
        else if (change.Property == PlaceholderTextProperty || change.Property == ValueFormatterProperty)
        {
            RefreshDisplayText();
        }
        else if (change.Property == IsReadOnlyProperty)
        {
            var ro = IsReadOnly;
            PseudoClasses.Set(ReadOnlyPseudoClass, ro);
            if (ro && IsEditing)
            {
                CancelEditCore(restoreFocus: false);
            }
        }
        else if (change.Property == IsInvalidProperty)
        {
            PseudoClasses.Set(InvalidPseudoClass, IsInvalid);
        }
        else if (change.Property == SizeProperty)
        {
            UpdateSizePseudoClasses();
        }
        else if (change.Property == CommitModeProperty)
        {
            if (CommitMode == LazyValueCommitMode.Immediate && _draftValue is not null)
            {
                DraftValue = null;
            }
            UpdateDirtyState();
            RefreshDisplayText();
        }
        else if (change.Property == CornerRadiusProperty)
        {
            _focusRing?.SyncRadius();
        }
        else if (change.Property == IsVisibleProperty)
        {
            if (!IsVisible && IsEditing)
            {
                UnmountEditor(restoreFocus: false);
            }
        }
        else if (change.Property == DataContextProperty)
        {
            // When hosted in a virtualized panel that recycles containers across items, clear transient edit state.
            if (change.OldValue is not null && !ReferenceEquals(change.OldValue, change.NewValue))
            {
                if (IsEditing)
                {
                    UnmountEditor(restoreFocus: false);
                }
                ClearValidatorInvalid();
                DraftValue = null;
                UpdateDirtyState();
                RefreshDisplayText();
            }
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new LazyValueFieldAutomationPeer(this);

    private bool BeginEditCore(NavigationMethod navigationMethod)
    {
        if (IsEditing || IsReadOnly || !IsEnabled)
        {
            return false;
        }
        if (_contentHost is null)
        {
            ApplyTemplate();
            if (_contentHost is null)
            {
                return false;
            }
        }

        _editNavigationMethod = navigationMethod;
        var initialText = EffectiveRawValue() ?? string.Empty;
        if (_valueText is not null)
        {
            _valueText.IsVisible = false;
        }

        if (EditorTemplate is { } template)
        {
            MountTemplateEditor(template, initialText, navigationMethod);
        }
        else
        {
            MountDefaultEditor(initialText, navigationMethod);
        }

        IsEditing = true;
        RaiseEvent(new RoutedEventArgs(EditStartedEvent));
        return true;
    }

    private void MountDefaultEditor(string initialText, NavigationMethod navigationMethod)
    {
        var editor = new LazyValueFieldEditor
        {
            Text = initialText,
            PlaceholderText = PlaceholderText,
            TextAlignment = ValueTextAlignment,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        editor.AddHandler(KeyDownEvent, OnDefaultEditorKeyDown, RoutingStrategies.Tunnel);
        editor.LostFocus += OnEditorLostFocus;

        _editor = editor;
        _contentHost!.Children.Add(editor);

        editor.Focus(navigationMethod);
        if (SelectAllOnEdit && !string.IsNullOrEmpty(initialText))
        {
            editor.SelectAll();
        }
    }

    private void MountTemplateEditor(IDataTemplate template, string initialText, NavigationMethod navigationMethod)
    {
        var context = new LazyValueFieldEditContext(this, DataContext, initialText);
        var host = new ContentPresenter
        {
            VerticalContentAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        // Set content before template so FuncDataTemplate<T> never receives null.
        host.ContentTemplate = null;
        host.Content = context;
        host.ContentTemplate = template;
        host.AddHandler(KeyDownEvent, OnTemplateHostKeyDown, RoutingStrategies.Bubble);
        host.AddHandler(LostFocusEvent, OnEditorLostFocus, RoutingStrategies.Bubble);

        _editContext = context;
        _templateHost = host;
        _contentHost!.Children.Add(host);

        host.UpdateLayout();
        var focusTarget = host.GetVisualDescendants()
            .OfType<InputElement>()
            .FirstOrDefault(c => c.Focusable && c.IsEffectivelyVisible && c.IsEffectivelyEnabled);
        if (focusTarget is not null)
        {
            focusTarget.Focus(navigationMethod);
            if (SelectAllOnEdit && focusTarget is AvaloniaTextBox tb && !string.IsNullOrEmpty(tb.Text))
            {
                tb.SelectAll();
            }
        }
    }

    private void UnmountEditor(bool restoreFocus)
    {
        _closingEditor = true;
        try
        {
            if (_editor is { } editor)
            {
                editor.RemoveHandler(KeyDownEvent, OnDefaultEditorKeyDown);
                editor.LostFocus -= OnEditorLostFocus;
                _contentHost?.Children.Remove(editor);
                _editor = null;
            }
            if (_templateHost is { } host)
            {
                host.RemoveHandler(KeyDownEvent, OnTemplateHostKeyDown);
                host.RemoveHandler(LostFocusEvent, OnEditorLostFocus);
                // Clear template before content so FuncDataTemplate<T> never receives null.
                host.ContentTemplate = null;
                host.Content = null;
                _contentHost?.Children.Remove(host);
                _templateHost = null;
            }
            _editContext = null;
            if (_valueText is not null)
            {
                _valueText.IsVisible = true;
            }
            IsEditing = false;
            if (restoreFocus && Focusable && IsEffectivelyVisible && IsEffectivelyEnabled)
            {
                Focus(_editNavigationMethod);
            }
        }
        finally
        {
            _closingEditor = false;
        }
    }

    private bool TryReadActiveEditorValue(out string? value, out bool shouldWrite)
    {
        if (_editor is { } editor)
        {
            value = editor.Text ?? string.Empty;
            shouldWrite = true;
            return true;
        }
        if (_editContext is { } context)
        {
            value = context.Value;
            shouldWrite = context.HasValueChanged;
            return true;
        }
        value = null;
        shouldWrite = false;
        return false;
    }

    private bool CommitEditCore(bool restoreFocus)
    {
        if (!IsEditing)
        {
            return false;
        }
        if (!TryReadActiveEditorValue(out var candidate, out var shouldWrite))
        {
            return false;
        }
        if (shouldWrite && !ValidateCandidate(candidate))
        {
            return false;
        }

        ClearValidatorInvalid();
        UnmountEditor(restoreFocus);

        if (!shouldWrite)
        {
            UpdateDirtyState();
            RefreshDisplayText();
            return true;
        }

        if (CommitMode == LazyValueCommitMode.Deferred)
        {
            var dirty = !string.Equals(candidate ?? string.Empty, Value ?? string.Empty, StringComparison.Ordinal);
            DraftValue = dirty ? candidate : null;
            IsDirty = dirty;
            RefreshDisplayText();
            return true;
        }

        return ApplyCommittedValue(candidate);
    }

    private bool ApplyCommittedValue(string? newValue)
    {
        var oldValue = Value;
        DraftValue = null;
        SetValueInternal(newValue);
        UpdateDirtyState();
        RefreshDisplayText();
        RaiseEvent(new LazyValueCommittedEventArgs(ValueCommittedEvent, oldValue, newValue));
        return true;
    }

    private void CancelEditCore(bool restoreFocus)
    {
        if (!IsEditing)
        {
            return;
        }
        ClearValidatorInvalid();
        UnmountEditor(restoreFocus);
        RefreshDisplayText();
        RaiseEvent(new RoutedEventArgs(EditCanceledEvent));
    }

    private bool ValidateCandidate(string? candidate)
    {
        if (Validator is { } validator && !validator(candidate))
        {
            _validatorInvalid = true;
            SetCurrentValue(IsInvalidProperty, true);
            return false;
        }
        return true;
    }

    private void ClearValidatorInvalid()
    {
        if (_validatorInvalid)
        {
            _validatorInvalid = false;
            SetCurrentValue(IsInvalidProperty, false);
        }
    }

    private void SetValueInternal(string? newValue)
    {
        _syncingValue = true;
        try
        {
            SetCurrentValue(ValueProperty, newValue);
        }
        finally
        {
            _syncingValue = false;
        }
    }

    private void OnDefaultEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            CommitEditCore(restoreFocus: true);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelEditCore(restoreFocus: true);
        }
    }

    private void OnTemplateHostKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            CommitEditCore(restoreFocus: true);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelEditCore(restoreFocus: true);
        }
    }

    private void OnEditorLostFocus(object? sender, RoutedEventArgs e)
    {
        if (_closingEditor || !IsEditing)
        {
            return;
        }
        Dispatcher.UIThread.Post(() =>
        {
            if (_closingEditor || !IsEditing || IsKeyboardFocusWithin)
            {
                return;
            }
            if (CommitOnLostFocus)
            {
                CommitEditCore(restoreFocus: false);
            }
            else
            {
                CancelEditCore(restoreFocus: false);
            }
        }, DispatcherPriority.Input);
    }

    private void OnExternalValueChanged()
    {
        if (IsEditing)
        {
            // Protect the user's in-progress edit from 1Hz live telemetry updates.
            return;
        }
        if (CommitMode == LazyValueCommitMode.Deferred && IsDirty)
        {
            if (PreserveDirtyOnExternalUpdate)
            {
                return;
            }
            DraftValue = null;
            IsDirty = false;
        }
        else
        {
            UpdateDirtyState();
        }

        RefreshDisplayText();

        if (AnimateExternalUpdates && IsLoaded && _valueText is not null && ArcMotion.IsFull(this))
        {
            PlayExternalUpdatePulse();
        }
    }

    private void PlayExternalUpdatePulse()
    {
        // MotionValue is allocated lazily only when AnimateExternalUpdates is opted in; ControlTheme transitions
        // cannot express a one-shot external-data pulse triggered by a bound value change.
        if (_updatePulse is null)
        {
            _updatePulse = new MotionValue<double>(this, 1.0, MotionVectors.Double);
            _updatePulse.Changed += opacity =>
            {
                if (_valueText is not null)
                {
                    _valueText.Opacity = opacity;
                }
            };
        }
        _updatePulse.Jump(0.55);
        _ = _updatePulse.AnimateTo(1.0, MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Standard));
    }

    private string? EffectiveRawValue()
        => CommitMode == LazyValueCommitMode.Deferred && IsDirty ? _draftValue : Value;

    private void UpdateDirtyState()
    {
        if (CommitMode == LazyValueCommitMode.Deferred)
        {
            IsDirty = _draftValue is not null &&
                      !string.Equals(_draftValue, Value ?? string.Empty, StringComparison.Ordinal);
        }
        else if (OriginalValue is not null)
        {
            IsDirty = !string.Equals(Value ?? string.Empty, OriginalValue, StringComparison.Ordinal);
        }
        else
        {
            IsDirty = false;
        }
    }

    private void RefreshDisplayText()
    {
        var raw = EffectiveRawValue();
        var formatted = ValueFormatter is { } formatter ? formatter(raw) : raw;
        var isEmpty = string.IsNullOrEmpty(formatted);
        PseudoClasses.Set(EmptyPseudoClass, isEmpty);
        DisplayText = isEmpty ? (PlaceholderText ?? string.Empty) : formatted!;
    }

    private void UpdateSizePseudoClasses()
    {
        var size = Size;
        PseudoClasses.Set(SmallPseudoClass, size == ControlSize.Small);
        PseudoClasses.Set(LargePseudoClass, size == ControlSize.Large);
    }

    private void SyncLabelPart()
    {
        var label = Label;
        var hasLabel = !string.IsNullOrEmpty(label);
        if (!hasLabel)
        {
            if (_labelText is not null)
            {
                _contentHost?.Children.Remove(_labelText);
                _labelText = null;
            }
            return;
        }
        if (_contentHost is null)
        {
            return;
        }
        if (_labelText is null)
        {
            var tb = new TextBlock
            {
                Name = "PART_Label",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, ResolveItemSpacing(), 0)
            };
            DockPanel.SetDock(tb, Dock.Left);
            ArcTokens.Bind(tb, TextBlock.ForegroundProperty, ArcDesignTokenKind.TextSecondary);
            ArcTokens.Bind(tb, TextBlock.FontSizeProperty, ArcDesignTokenKind.TypeXS);
            _labelText = tb;
            _contentHost.Children.Insert(0, tb);
        }
        _labelText.Text = label;
    }

    private void SyncUnitPart()
    {
        var unit = Unit;
        var hasUnit = !string.IsNullOrEmpty(unit);
        if (!hasUnit)
        {
            if (_unitText is not null)
            {
                _contentHost?.Children.Remove(_unitText);
                _unitText = null;
            }
            return;
        }
        if (_contentHost is null)
        {
            return;
        }
        if (_unitText is null)
        {
            var tb = new TextBlock
            {
                Name = "PART_Unit",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(ResolveItemSpacing(), 0, 0, 0)
            };
            DockPanel.SetDock(tb, Dock.Right);
            ArcTokens.Bind(tb, TextBlock.ForegroundProperty, ArcDesignTokenKind.TextMuted);
            ArcTokens.Bind(tb, TextBlock.FontSizeProperty, ArcDesignTokenKind.TypeXS);
            _unitText = tb;
            var insertIndex = _labelText is not null ? 1 : 0;
            _contentHost.Children.Insert(insertIndex, tb);
        }
        _unitText.Text = unit;
    }

    private void DetachOptionalParts()
    {
        if (_labelText is not null)
        {
            _contentHost?.Children.Remove(_labelText);
            _labelText = null;
        }
        if (_unitText is not null)
        {
            _contentHost?.Children.Remove(_unitText);
            _unitText = null;
        }
    }

    private double ResolveItemSpacing()
    {
        if (this.TryFindResource(LazyValueFieldTokens.Key(LazyValueFieldTokenKind.ItemSpacing), ActualThemeVariant, out var value) &&
            value is double spacing)
        {
            return spacing;
        }
        return 8;
    }

    private sealed class LazyValueFieldAutomationPeer : ControlAutomationPeer
    {
        private readonly LazyValueField _owner;

        public LazyValueFieldAutomationPeer(LazyValueField owner)
            : base(owner)
        {
            _owner = owner;
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Edit;

        protected override string GetNameCore()
        {
            var explicitName = base.GetNameCore();
            if (!string.IsNullOrEmpty(explicitName))
            {
                return explicitName;
            }
            if (!string.IsNullOrEmpty(_owner.Label))
            {
                return _owner.Label!;
            }
            if (!string.IsNullOrEmpty(_owner.PlaceholderText))
            {
                return _owner.PlaceholderText!;
            }
            return "Value";
        }

        protected override string GetHelpTextCore()
        {
            var explicitHelp = base.GetHelpTextCore();
            if (!string.IsNullOrEmpty(explicitHelp))
            {
                return explicitHelp;
            }
            var text = _owner.DisplayText;
            var unit = _owner.Unit;
            return string.IsNullOrEmpty(unit) ? text : $"{text} {unit}";
        }
    }
}
