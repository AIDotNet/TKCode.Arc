using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using TKCode.Arc.DesignTokens;

namespace TKCode.Arc;

/// <summary>
/// The Arc input shell shared by every field (text fields, special inputs, picker and select triggers):
/// a 1px <c>BorderStrong</c> border on <c>Surface</c> with <c>RadiusControl</c> corners, optional prefix and
/// suffix slots, and the Arc state language. Hover and focus answer with the border colour alone
/// (<c>Foreground</c>), an invalid field shows a <c>Danger</c> border, a disabled one fades to 0.5 on
/// <c>SurfaceMuted</c>, and a read-only one ignores hover. Colours tween on fast + standard ease; the frame
/// never changes size. Arc's 3px focus halo is <c>--focus-ring: transparent</c>, so the border colour is the whole
/// focus indicator.
/// </summary>
/// <remarks>
/// Focus is <see cref="IsFocusActive"/> or keyboard focus anywhere inside the frame. A control whose editor is
/// the templated parent (a <c>TextBox</c> that hosts the frame in its own template) binds
/// <c>IsFocusActive="{TemplateBinding IsFocused}"</c>; a composite control that places its editor inside the
/// frame gets the state for free.
/// </remarks>
[TemplatePart(PrefixPart, typeof(ContentPresenter))]
[TemplatePart(SuffixPart, typeof(ContentPresenter))]
[PseudoClasses(FocusActivePseudoClass, InvalidPseudoClass, ReadOnlyPseudoClass, SmallPseudoClass, LargePseudoClass)]
public class FieldFrame : ContentControl
{
    public const string PrefixPart = "PART_Prefix";
    public const string SuffixPart = "PART_Suffix";

    /// <summary>Set while the field has focus (see <see cref="IsFocusActive"/>).</summary>
    public const string FocusActivePseudoClass = ":focus-active";

    /// <summary><see cref="Size"/> Small or Large as a pseudo-class (Medium has none); the theme selects on these, not on the property.</summary>
    public const string SmallPseudoClass = ":small";

    /// <inheritdoc cref="SmallPseudoClass"/>
    public const string LargePseudoClass = ":large";

    /// <summary>Set while <see cref="IsInvalid"/> is true.</summary>
    public const string InvalidPseudoClass = ":invalid";

    /// <summary>Set while <see cref="IsReadOnly"/> is true.</summary>
    public const string ReadOnlyPseudoClass = ":readonly";

    /// <summary>Content placed before the editor (icons, currency, country trigger).</summary>
    public static readonly StyledProperty<object?> PrefixProperty =
        AvaloniaProperty.Register<FieldFrame, object?>(nameof(Prefix));

    /// <summary>Content placed after the editor (clear, reveal, steppers, units).</summary>
    public static readonly StyledProperty<object?> SuffixProperty =
        AvaloniaProperty.Register<FieldFrame, object?>(nameof(Suffix));

    /// <summary>Frame height: Small 36, Medium 44 (default), Large 50, with matching inline padding.</summary>
    public static readonly StyledProperty<ControlSize> SizeProperty =
        AvaloniaProperty.Register<FieldFrame, ControlSize>(nameof(Size), ControlSize.Medium);

    /// <summary>Shows the danger border.</summary>
    public static readonly StyledProperty<bool> IsInvalidProperty =
        AvaloniaProperty.Register<FieldFrame, bool>(nameof(IsInvalid));

    /// <summary>Read-only fields keep their look but do not react to hover.</summary>
    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<FieldFrame, bool>(nameof(IsReadOnly));

    /// <summary>Marks the field as focused when its editor is outside the frame (the templated parent).</summary>
    public static readonly StyledProperty<bool> IsFocusActiveProperty =
        AvaloniaProperty.Register<FieldFrame, bool>(nameof(IsFocusActive));

    /// <summary>Gap between the prefix / suffix and the editor (Arc: <c>gap: var(--space-2)</c>, 8px).</summary>
    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<FieldFrame, double>(nameof(Spacing), 8);

    /// <summary>Gap between the editor and the suffix when it differs from <see cref="Spacing"/> (null uses <see cref="Spacing"/>).</summary>
    public static readonly StyledProperty<double?> SuffixSpacingProperty =
        AvaloniaProperty.Register<FieldFrame, double?>(nameof(SuffixSpacing));

    /// <summary>Gap between the prefix / suffix and the editor.</summary>
    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    /// <summary>Gap between the editor and the suffix when it differs from <see cref="Spacing"/>; null uses <see cref="Spacing"/>.</summary>
    public double? SuffixSpacing
    {
        get => GetValue(SuffixSpacingProperty);
        set => SetValue(SuffixSpacingProperty, value);
    }

    private static readonly StyledProperty<double> DefaultSpacingProperty =
        AvaloniaProperty.Register<FieldFrame, double>("DefaultSpacing", 8);

    private DockPanel? _panel;
    private ContentPresenter? _prefix;
    private ContentPresenter? _suffix;
    private IDisposable? _spacingBinding;
    private bool _managedAffixes;

    private double EffectiveSpacing => IsSet(SpacingProperty) ? Spacing : GetValue(DefaultSpacingProperty);

    public FieldFrame()
    {
        UpdateSizePseudoClasses();
    }

    private void UpdateSizePseudoClasses()
    {
        var size = Size;
        PseudoClasses.Set(SmallPseudoClass, size == ControlSize.Small);
        PseudoClasses.Set(LargePseudoClass, size == ControlSize.Large);
    }

    /// <summary>Content placed before the editor.</summary>
    public object? Prefix
    {
        get => GetValue(PrefixProperty);
        set => SetValue(PrefixProperty, value);
    }

    /// <summary>Content placed after the editor.</summary>
    public object? Suffix
    {
        get => GetValue(SuffixProperty);
        set => SetValue(SuffixProperty, value);
    }

    /// <summary>Frame height and inline padding.</summary>
    public ControlSize Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <summary>Shows the danger border.</summary>
    public bool IsInvalid
    {
        get => GetValue(IsInvalidProperty);
        set => SetValue(IsInvalidProperty, value);
    }

    /// <summary>Read-only fields do not react to hover.</summary>
    public bool IsReadOnly
    {
        get => GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    /// <summary>Marks the field as focused when its editor is the templated parent.</summary>
    public bool IsFocusActive
    {
        get => GetValue(IsFocusActiveProperty);
        set => SetValue(IsFocusActiveProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _spacingBinding?.Dispose();
        _spacingBinding = null;
        _panel = e.NameScope.Find("PART_Panel") as DockPanel;
        _prefix = e.NameScope.Find(PrefixPart) as ContentPresenter;
        _suffix = e.NameScope.Find(SuffixPart) as ContentPresenter;
        _managedAffixes = _panel is not null && _prefix is null && _suffix is null;
        if (_managedAffixes)
        {
            SyncPrefix();
            SyncSuffix();
        }
        else
        {
            if (_prefix is not null || _suffix is not null)
            {
                EnsureSpacingBinding();
            }
            UpdateSpacing();
        }
    }

    private void EnsureSpacingBinding()
    {
        _spacingBinding ??= this.Bind(DefaultSpacingProperty,
            this.GetResourceObservable(FieldFrameTokens.Key(FieldFrameTokenKind.AffixSpacing)));
    }

    private void SyncPrefix()
    {
        if (!_managedAffixes || _panel is null)
        {
            return;
        }
        var prefix = Prefix;
        if (_prefix is null)
        {
            if (prefix is null)
            {
                return;
            }
            EnsureSpacingBinding();
            _prefix = new ContentPresenter
            {
                Name = PrefixPart,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, EffectiveSpacing, 0),
                Content = prefix
            };
            DockPanel.SetDock(_prefix, Dock.Left);
            _panel.Children.Insert(0, _prefix);
            return;
        }
        _prefix.Content = prefix;
        _prefix.IsVisible = prefix is not null;
    }

    private void SyncSuffix()
    {
        if (!_managedAffixes || _panel is null)
        {
            return;
        }
        var suffix = Suffix;
        if (_suffix is null)
        {
            if (suffix is null)
            {
                return;
            }
            EnsureSpacingBinding();
            _suffix = new ContentPresenter
            {
                Name = SuffixPart,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(SuffixSpacing ?? EffectiveSpacing, 0, 0, 0),
                Content = suffix
            };
            DockPanel.SetDock(_suffix, Dock.Right);
            // Keep PART_ContentPresenter as the last child so DockPanel.LastChildFill fills it.
            var insertIndex = Math.Max(0, _panel.Children.Count - 1);
            _panel.Children.Insert(insertIndex, _suffix);
            return;
        }
        _suffix.Content = suffix;
        _suffix.IsVisible = suffix is not null;
    }

    private void UpdateSpacing()
    {
        var spacing = EffectiveSpacing;
        if (_prefix is not null)
        {
            _prefix.Margin = new Thickness(0, 0, spacing, 0);
        }
        if (_suffix is not null)
        {
            _suffix.Margin = new Thickness(SuffixSpacing ?? spacing, 0, 0, 0);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SpacingProperty || change.Property == SuffixSpacingProperty || change.Property == DefaultSpacingProperty)
        {
            UpdateSpacing();
        }
        else if (change.Property == PrefixProperty || change.Property == SuffixProperty)
        {
            // Slot controls join the frame's logical tree: they inherit resources and data context, and controls
            // declared in a templated parent's template get that parent (TemplateBinding works in slots).
            if (change.OldValue is Control oldChild && LogicalChildren.Contains(oldChild))
            {
                LogicalChildren.Remove(oldChild);
            }
            if (change.NewValue is Control newChild && newChild.Parent is null)
            {
                LogicalChildren.Add(newChild);
            }
            if (_managedAffixes)
            {
                if (change.Property == PrefixProperty)
                {
                    SyncPrefix();
                }
                else
                {
                    SyncSuffix();
                }
            }
        }
        else if (change.Property == IsFocusActiveProperty || change.Property == IsKeyboardFocusWithinProperty)
        {
            PseudoClasses.Set(FocusActivePseudoClass, IsFocusActive || IsKeyboardFocusWithin);
        }
        else if (change.Property == IsInvalidProperty)
        {
            PseudoClasses.Set(InvalidPseudoClass, IsInvalid);
        }
        else if (change.Property == IsReadOnlyProperty)
        {
            PseudoClasses.Set(ReadOnlyPseudoClass, IsReadOnly);
        }
        else if (change.Property == SizeProperty)
        {
            UpdateSizePseudoClasses();
        }
    }
}
