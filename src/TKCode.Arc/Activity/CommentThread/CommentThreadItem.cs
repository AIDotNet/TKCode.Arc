using TKCode.Arc.Motion;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>What a comment shows besides its data: the thread's per-comment UI state (Arc's <c>ui</c>).</summary>
internal enum CommentThreadItemMode
{
    View,
    Edit,
    Confirm,
    Picker
}

/// <summary>
/// One comment and its replies (Arc's <c>renderComment</c>): portrait, name and time, body with highlighted mentions,
/// reactions and actions, the reply toggle, and the replies hanging from a rail. Views are kept by comment id across
/// tree updates, so counts roll, heights spring and focus survives. On-demand subtrees (hover action buttons, reaction
/// bar when empty, edit morph wrappers, deleted placeholders, and the replies rail for leaf comments) are constructed
/// lazily so large threads stay light. The whole item grows in when it is new and shrinks away when it is removed
/// (<see cref="CommentThreadGrow"/>).
/// </summary>
internal sealed class CommentThreadItem : CommentThreadGrow
{
    private readonly CommentThread _owner;
    private readonly CommentThreadArticle _article;
    private readonly CommentThreadRow _row;
    private readonly Avatar _avatar;
    private readonly CommentThreadText _name;
    private readonly CommentThreadText _time;
    private readonly CommentThreadInlinePanel _meta;
    private readonly StackPanel _view;
    private readonly CommentThreadBody _body;
    private readonly CommentThreadFooter _footer;
    private readonly CommentThreadReveal _reveal;
    private readonly CommentThreadStack _main;

    // Built lazily when a comment actually needs them.
    private Panel? _portrait;
    private CommentThreadAutoHeight? _autoHeight;
    private CommentThreadFaces? _faces;
    private ActivityReactionBar? _reactions;
    private CommentThreadSequence? _sequence;
    private CommentThreadStack? _actionsRow;
    private CommentThreadButton? _addReaction;
    private CommentThreadButton? _reply;
    private CommentThreadButton? _edit;
    private CommentThreadButton? _delete;
    private CommentThreadDeletedDot? _deletedDot;
    private CommentThreadText? _deletedText;
    private CommentThreadReplyToggle? _toggle;
    private StackPanel? _itemStack;
    private CommentThreadGrow? _repliesGrow;
    private CommentThreadRail? _rail;
    private StackPanel? _repliesPanel;
    private CommentThreadStack? _confirmRow;
    private CommentThreadButton? _confirmDelete;
    private CommentThreadStack? _pickerRow;
    private List<(CommentThreadButton Button, MotionValue<double>? Pop)>? _emoji;
    private CommentThreadComposer? _editor;
    private CommentThreadItemMode _mode = CommentThreadItemMode.View;
    private Control? _restoreFocus;
    private string _pickerEmojiKey = string.Empty;
    private bool _mine;
    private bool _narrow;
    // What the last Update showed: an update for the same comment in the same state does nothing (a reaction elsewhere
    // in the thread refreshes every comment).
    private CommentThreadItemMode _shownMode;
    private bool _shownCollapsed;
    private CommentThreadLabels? _shownLabels;
    private CommentAuthor? _shownUser;
    private System.Text.RegularExpressions.Regex? _shownPattern;

    public CommentThreadItem(CommentThread owner, string id)
    {
        _owner = owner;
        Id = id;

        _avatar = ActivityAvatar.Create(28);
        _avatar.VerticalAlignment = VerticalAlignment.Top;

        _name = new CommentThreadText { Role = CommentThreadTextRole.Name };
        _time = new CommentThreadText { Role = CommentThreadTextRole.Small };
        _meta = new CommentThreadInlinePanel { Children = { _name, _time } };

        _body = new CommentThreadBody();
        _reveal = new CommentThreadReveal { VerticalAlignment = VerticalAlignment.Center, Focusable = true, IsTabStop = true };
        _reveal.GotFocus += OnRevealGotFocus;

        _footer = new CommentThreadFooter { Children = { _reveal } };
        _view = new StackPanel { Orientation = Orientation.Vertical, Children = { _body, _footer } };

        _main = new CommentThreadStack
        {
            Role = CommentThreadStackRole.Main,
            Orientation = Orientation.Vertical,
            Children = { _meta, _view }
        };
        _row = new CommentThreadRow { Role = CommentThreadRowRole.Comment, Children = { _avatar, _main } };
        _article = new CommentThreadArticle { Child = _row };
        _article.PropertyChanged += OnArticlePropertyChanged;
        _article.AddHandler(PointerPressedEvent, OnArticlePressed, RoutingStrategies.Tunnel);

        Child = _article;
    }

    /// <summary>The comment id.</summary>
    public string Id { get; }

    /// <summary>The comment shown.</summary>
    public ThreadComment? Comment { get; private set; }

    /// <summary>Nesting depth (0 for top-level comments).</summary>
    public int Depth { get; private set; }

    /// <summary>The item this one is a reply of, or null.</summary>
    public CommentThreadItem? ParentItem { get; set; }

    /// <summary>Whether the replies panel has been realized.</summary>
    internal bool HasRepliesPanel => _repliesPanel is not null;

    /// <summary>Where the replies go.</summary>
    public StackPanel RepliesPanel => EnsureReplies();

    // Parts exposed for tests and the thread.
    internal CommentThreadArticle Article => _article;
    internal CommentThreadBody Body => _body;
    internal ActivityReactionBar ReactionBar => EnsureReactionBar();
    internal CommentThreadReveal Reveal => _reveal;
    internal CommentThreadReplyToggle Toggle => EnsureToggle();
    internal CommentThreadGrow Replies
    {
        get
        {
            EnsureReplies();
            return _repliesGrow!;
        }
    }
    internal CommentThreadAutoHeight AutoHeight => EnsureAutoHeight();
    internal CommentThreadComposer? Editor => _editor;
    internal CommentThreadButton AddReactionButton
    {
        get
        {
            EnsureActions();
            return _addReaction!;
        }
    }
    internal CommentThreadButton ReplyButton
    {
        get
        {
            EnsureActions();
            return _reply!;
        }
    }
    internal CommentThreadButton EditButton
    {
        get
        {
            EnsureOwnerButtons();
            return _edit!;
        }
    }
    internal CommentThreadButton DeleteButton
    {
        get
        {
            EnsureOwnerButtons();
            return _delete!;
        }
    }
    internal CommentThreadButton? ConfirmDeleteButton => _confirmDelete;
    internal IReadOnlyList<CommentThreadButton> EmojiButtons => _emoji is null ? Array.Empty<CommentThreadButton>() : _emoji.Select(e => e.Button).ToList();
    internal CommentThreadStack? PickerRow => _pickerRow;
    internal CommentThreadStack? ConfirmRow => _confirmRow;
    internal CommentThreadSequence Sequence
    {
        get
        {
            EnsureActions();
            return _sequence!;
        }
    }
    internal CommentThreadItemMode Mode => _mode;
    internal CommentThreadText TimeText => _time;
    internal CommentThreadText NameText => _name;
    internal CommentThreadText DeletedText => EnsureDeletedText();
    internal Avatar Portrait => _avatar;

    private static CommentThreadButton Button(CommentThreadButtonKind kind, Geometry? glyph = null, double glyphSize = 14) =>
        new() { Kind = kind, Glyph = glyph, GlyphSize = glyphSize, VerticalAlignment = VerticalAlignment.Center };

    private void OnRevealGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (ReferenceEquals(e.Source, _reveal) && _actionsRow is null)
        {
            EnsureActions();
            _addReaction?.Focus(e.NavigationMethod);
        }
    }

    private void EnsureActions()
    {
        if (_actionsRow is not null)
        {
            return;
        }
        _reveal.Focusable = false;
        _reveal.IsTabStop = false;

        _addReaction = Button(CommentThreadButtonKind.Icon, glyph: ArcIcons.SmilePlus, glyphSize: 15);
        _addReaction.Click += (_, e) =>
        {
            e.Handled = true;
            _owner.OpenPicker(Id);
        };
        _reply = Button(CommentThreadButtonKind.Action);
        _reply.Click += (_, e) =>
        {
            e.Handled = true;
            _owner.ReplyTo(Id);
        };
        _actionsRow = new CommentThreadStack
        {
            Role = CommentThreadStackRole.Actions,
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _addReaction, _reply }
        };
        var labels = _owner.Labels;
        SetWords(_addReaction, null, labels.AddReaction);
        SetWords(_reply, labels.Reply, labels.Reply);
        if (_mine)
        {
            EnsureOwnerButtons();
        }
        _sequence = new CommentThreadSequence();
        _sequence.Entering += OnFaceEntering;
        _sequence.Show(_actionsRow, 0, animate: false);
        _reveal.Child = _sequence;
    }

    private void EnsureOwnerButtons()
    {
        EnsureActions();
        if (_edit is not null)
        {
            return;
        }
        _edit = Button(CommentThreadButtonKind.Action);
        _edit.Click += (_, e) =>
        {
            e.Handled = true;
            _owner.BeginEdit(Id);
        };
        _delete = Button(CommentThreadButtonKind.Action);
        _delete.Click += (_, e) =>
        {
            e.Handled = true;
            _owner.BeginConfirm(Id);
        };
        var labels = _owner.Labels;
        SetWords(_edit, labels.Edit, labels.Edit);
        SetWords(_delete, labels.Delete, labels.Delete);
        _edit.IsVisible = _mine;
        _delete.IsVisible = _mine;
        _actionsRow!.Children.Add(_edit);
        _actionsRow.Children.Add(_delete);
    }

    private ActivityReactionBar EnsureReactionBar()
    {
        if (_reactions is null)
        {
            _reactions = new ActivityReactionBar
            {
                Variant = ActivityReactionChipVariant.Comment,
                VerticalAlignment = VerticalAlignment.Center,
                IsVisible = false
            };
            _reactions.Toggled += (_, e) => _owner.React(Id, e.Emoji);
            _footer.Children.Insert(0, _reactions);
        }
        return _reactions;
    }

    private CommentThreadAutoHeight EnsureAutoHeight()
    {
        if (_autoHeight is not null)
        {
            return _autoHeight;
        }
        var currentHeight = _view.Bounds.Height;
        var index = _main.Children.IndexOf(_view);
        if (index >= 0)
        {
            _main.Children.RemoveAt(index);
        }
        _faces = new CommentThreadFaces
        {
            EnterDuration = ArcMotionPresets.Fast,
            ExitDuration = ArcMotionPresets.Instant,
            ExitEasing = ArcEasings.Standard
        };
        _faces.Show(_view, animate: false);
        _autoHeight = new CommentThreadAutoHeight { Child = _faces, ClipMargin = 4, IsVisible = _view.IsVisible };
        if (currentHeight > 0)
        {
            _autoHeight.PrimeHeight(currentHeight);
        }
        if (index >= 0)
        {
            _main.Children.Insert(index, _autoHeight);
        }
        else
        {
            _main.Children.Add(_autoHeight);
        }
        return _autoHeight;
    }

    private StackPanel EnsureReplies()
    {
        if (_repliesPanel is not null)
        {
            return _repliesPanel;
        }
        _repliesPanel = new StackPanel { Orientation = Orientation.Vertical };
        _rail = new CommentThreadRail { Child = _repliesPanel };
        _rail.Classes.Set("narrow", _narrow);
        _repliesGrow = new CommentThreadGrow { Child = _rail };
        _repliesGrow.SetPresent(false);
        Child = null;
        _itemStack = new StackPanel { Orientation = Orientation.Vertical, Children = { _article, _repliesGrow } };
        Child = _itemStack;
        return _repliesPanel;
    }

    private CommentThreadReplyToggle EnsureToggle()
    {
        if (_toggle is null)
        {
            _toggle = new CommentThreadReplyToggle { IsVisible = false };
            _toggle.Click += (_, e) =>
            {
                e.Handled = true;
                _owner.ToggleReplies(Id);
            };
            // Last in the main column (after the deleted placeholder when there is one).
            _main.Children.Add(_toggle);
        }
        return _toggle;
    }

    private CommentThreadText EnsureDeletedText()
    {
        if (_deletedText is null)
        {
            _deletedText = new CommentThreadText { Role = CommentThreadTextRole.Deleted, IsVisible = false, TextWrapping = TextWrapping.Wrap };
            // After the meta line and the body, before the toggle.
            _main.Children.Insert(Math.Min(2, _main.Children.Count), _deletedText);
        }
        return _deletedText;
    }

    private CommentThreadDeletedDot EnsureDeletedDot()
    {
        if (_deletedDot is null)
        {
            if (_portrait is null)
            {
                var avatarIndex = _row.Children.IndexOf(_avatar);
                if (avatarIndex >= 0)
                {
                    _row.Children.RemoveAt(avatarIndex);
                }
                _portrait = new Panel { VerticalAlignment = VerticalAlignment.Top, Children = { _avatar } };
                _row.Children.Insert(0, _portrait);
            }
            _deletedDot = new CommentThreadDeletedDot { IsVisible = false };
            _portrait.Children.Add(_deletedDot);
        }
        return _deletedDot;
    }

    /// <summary>Shows <paramref name="comment"/> at <paramref name="depth"/> in the thread's current state.</summary>
    public void Update(ThreadComment comment, int depth, CommentThreadItemMode mode, bool collapsed, bool animate)
    {
        var labels = _owner.Labels;
        var user = _owner.CurrentUser;
        var pattern = _owner.MentionPattern;
        if (ReferenceEquals(comment, Comment) && depth == Depth && mode == _shownMode && collapsed == _shownCollapsed &&
            ReferenceEquals(labels, _shownLabels) && ReferenceEquals(user, _shownUser) && ReferenceEquals(pattern, _shownPattern))
        {
            // Comments are immutable records: the same comment in the same state shows the same thing.
            UpdateReveal();
            return;
        }
        Comment = comment;
        Depth = depth;
        _shownMode = mode;
        _shownCollapsed = collapsed;
        _shownLabels = labels;
        _shownUser = user;
        _shownPattern = pattern;
        var mine = comment.Author.Id == user.Id;
        _mine = mine;
        var deleted = comment.IsDeleted;

        AutomationProperties.SetName(_article, deleted ? labels.DeletedComment : $"{comment.Author.Name}, {comment.CreatedAt}");
        _avatar.IsVisible = !deleted;
        _meta.IsVisible = !deleted;
        ((Control?)_autoHeight ?? _view).IsVisible = !deleted;
        if (deleted)
        {
            EnsureDeletedDot().IsVisible = true;
            var text = EnsureDeletedText();
            text.IsVisible = true;
            text.Text = labels.DeletedText;
        }
        else
        {
            _deletedDot?.IsVisible = false;
            _deletedText?.IsVisible = false;
            ActivityAvatar.Update(_avatar, comment.Author.Name, comment.Author.Avatar);
            _name.Text = comment.Author.Name;
            _time.Text = comment.IsEdited ? $"{comment.CreatedAt} · {labels.Edited}" : comment.CreatedAt;
            _body.SetBody(comment.Body, pattern);
            if (comment.Reactions.Count > 0 || _reactions is not null)
            {
                var reactionBar = EnsureReactionBar();
                reactionBar.NameFormatter = r => labels.ReactionCount(r.Emoji, r.Count, r.Mine);
                var me = user.Id;
                var reactions = new List<ActivityReaction>(comment.Reactions.Count);
                for (var i = 0; i < comment.Reactions.Count; i++)
                {
                    var reaction = comment.Reactions[i];
                    if (reaction.UserIds.Count > 0)
                    {
                        reactions.Add(new ActivityReaction(reaction.Emoji, reaction.UserIds.Count, reaction.UserIds.Contains(me)));
                    }
                }
                reactionBar.SetReactions(reactions, animate);
                reactionBar.IsVisible = reactions.Count > 0 || reactionBar.Children.Count > 0;
            }
        }

        if (_actionsRow is not null)
        {
            SetWords(_addReaction!, null, labels.AddReaction);
            SetWords(_reply!, labels.Reply, labels.Reply);
            if (mine)
            {
                EnsureOwnerButtons();
            }
            if (_edit is not null)
            {
                SetWords(_edit, labels.Edit, labels.Edit);
                SetWords(_delete!, labels.Delete, labels.Delete);
                _edit.IsVisible = mine;
                _delete!.IsVisible = mine;
            }
        }

        // Replies toggle and the replies themselves.
        var replies = comment.Replies;
        if (replies.Count > 0)
        {
            var toggle = EnsureToggle();
            toggle.IsVisible = true;
            toggle.IsExpanded = !collapsed;
            toggle.Label = collapsed ? labels.ShowReplies(CommentThreadTree.Count(replies)) : labels.HideReplies;
            if (collapsed)
            {
                toggle.Stack.SetPeople(CommentThreadTree.Authors(replies));
            }
            EnsureReplies();
            if (!collapsed)
            {
                _repliesGrow!.Enter(animate);
            }
            else
            {
                _repliesGrow!.Leave(animate);
            }
        }
        else
        {
            if (_toggle is not null)
            {
                _toggle.IsVisible = false;
                _toggle.IsExpanded = !collapsed;
                _toggle.Label = collapsed ? labels.ShowReplies(0) : labels.HideReplies;
            }
            _repliesGrow?.Leave(animate);
        }

        SetMode(deleted ? CommentThreadItemMode.View : mode, animate);
        UpdatePicker(comment);
        UpdateReveal();
    }

    private static void SetWords(CommentThreadButton button, string? text, string name)
    {
        if (text is not null)
        {
            button.Content = text;
        }
        AutomationProperties.SetName(button, name);
    }

    /// <summary>Applies the narrow layout (12px reply indent).</summary>
    public void SetNarrow(bool narrow)
    {
        _narrow = narrow;
        _rail?.Classes.Set("narrow", narrow);
    }

    private void SetMode(CommentThreadItemMode mode, bool animate)
    {
        if (mode == _mode)
        {
            return;
        }
        var previous = _mode;
        _mode = mode;
        var hadFocus = _article.IsKeyboardFocusWithin;
        // The comment's height springs between its views (Arc's AutoHeight morphKey).
        var autoHeight = EnsureAutoHeight();
        autoHeight.ArmMorph();
        if (mode == CommentThreadItemMode.Edit)
        {
            var editor = EnsureEditor();
            var labels = _owner.Labels;
            editor.SetWords(labels.EditComment, labels.Save, labels.Cancel, labels.Mentions);
            editor.SetPeople(_owner.Mentionable);
            editor.Initial = Comment?.Body ?? string.Empty;
            editor.Text = Comment?.Body ?? string.Empty;
            _faces!.Show(editor, animate);
            editor.FocusField();
            return;
        }
        if (previous == CommentThreadItemMode.Edit)
        {
            _faces!.Show(_view, animate);
            if (hadFocus)
            {
                EnsureOwnerButtons();
                _restoreFocus = _edit;
            }
        }
        EnsureActions();
        switch (mode)
        {
            case CommentThreadItemMode.Confirm:
                _sequence!.Show(EnsureConfirm(), 6, animate);
                break;
            case CommentThreadItemMode.Picker:
                _sequence!.Show(EnsurePicker(), -6, animate);
                break;
            default:
                if (hadFocus && previous == CommentThreadItemMode.Picker)
                {
                    _restoreFocus = _addReaction;
                }
                else if (hadFocus && previous == CommentThreadItemMode.Confirm)
                {
                    EnsureOwnerButtons();
                    _restoreFocus = _delete;
                }
                _sequence!.Show(_actionsRow!, 0, animate);
                if (_sequence.Displayed == _actionsRow)
                {
                    RestoreFocus();
                }
                break;
        }
    }

    private void RestoreFocus()
    {
        if (_restoreFocus is { } target)
        {
            _restoreFocus = null;
            if (target.IsVisible)
            {
                target.Focus(_owner.FocusMethod);
            }
        }
    }

    private CommentThreadComposer EnsureEditor()
    {
        if (_editor is null)
        {
            _editor = new CommentThreadComposer(compact: true)
            {
                Submit = body => _owner.SaveEdit(Id, body),
                CancelAction = () => _owner.CancelEdit(Id)
            };
        }
        return _editor;
    }

    private CommentThreadStack EnsureConfirm()
    {
        if (_confirmRow is not null)
        {
            UpdateConfirmWords();
            return _confirmRow;
        }
        var prompt = new CommentThreadText { Role = CommentThreadTextRole.Prompt, VerticalAlignment = VerticalAlignment.Center };
        var cancel = Button(CommentThreadButtonKind.Action);
        cancel.Click += (_, e) =>
        {
            e.Handled = true;
            _owner.CancelConfirm(Id);
        };
        _confirmDelete = Button(CommentThreadButtonKind.Danger);
        _confirmDelete.Click += (_, e) =>
        {
            e.Handled = true;
            _owner.Remove(Id);
        };
        _confirmRow = new CommentThreadStack
        {
            Role = CommentThreadStackRole.Actions,
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { prompt, cancel, _confirmDelete }
        };
        _confirmRow.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                _owner.CancelConfirm(Id);
            }
        });
        UpdateConfirmWords();
        return _confirmRow;
    }

    private void UpdateConfirmWords()
    {
        var labels = _owner.Labels;
        ((CommentThreadText)_confirmRow!.Children[0]).Text = labels.DeleteConfirm;
        SetWords((CommentThreadButton)_confirmRow.Children[1], labels.Cancel, labels.Cancel);
        SetWords(_confirmDelete!, labels.Delete, labels.Delete);
    }

    private CommentThreadStack EnsurePicker()
    {
        var emojis = _owner.ReactionChoices;
        var key = string.Join("\u0001", emojis);
        if (_pickerRow is not null && key == _pickerEmojiKey)
        {
            AutomationProperties.SetName(_pickerRow, _owner.Labels.Reactions);
            return _pickerRow;
        }
        _pickerEmojiKey = key;
        _pickerRow ??= new CommentThreadStack
        {
            Role = CommentThreadStackRole.Actions,
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (_pickerRow.GetValue(AutomationProperties.ControlTypeOverrideProperty) is null)
        {
            AutomationProperties.SetControlTypeOverride(_pickerRow, Avalonia.Automation.Peers.AutomationControlType.Group);
            _pickerRow.AddHandler(KeyDownEvent, (_, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    _owner.ClosePicker(Id);
                }
            });
        }
        AutomationProperties.SetName(_pickerRow, _owner.Labels.Reactions);
        _emoji ??= new List<(CommentThreadButton Button, MotionValue<double>? Pop)>(emojis.Count);
        foreach (var (_, pop) in _emoji)
        {
            pop?.Dispose();
        }
        _emoji.Clear();
        _pickerRow.Children.Clear();
        foreach (var emoji in emojis)
        {
            var button = new CommentThreadButton { Kind = CommentThreadButtonKind.Emoji, Content = emoji, VerticalAlignment = VerticalAlignment.Center };
            button.Click += (_, e) =>
            {
                e.Handled = true;
                _owner.React(Id, emoji);
            };
            button.RenderTransform = new ScaleTransform();
            _emoji.Add((button, null));
            _pickerRow.Children.Add(button);
        }
        var close = Button(CommentThreadButtonKind.Icon, ArcIcons.X, 14);
        close.Click += (_, e) =>
        {
            e.Handled = true;
            _owner.ClosePicker(Id);
        };
        _pickerRow.Children.Add(close);
        UpdatePicker(Comment);
        return _pickerRow;
    }

    private void UpdatePicker(ThreadComment? comment)
    {
        if (_pickerRow is null || _emoji is null || comment is null)
        {
            return;
        }
        var labels = _owner.Labels;
        var me = _owner.CurrentUser.Id;
        foreach (var (button, _) in _emoji)
        {
            var emoji = (string)button.Content!;
            AutomationProperties.SetName(button, labels.ReactWith(emoji));
            button.IsOn = comment.Reactions.Any(r => r.Emoji == emoji && r.UserIds.Contains(me));
        }
        if (_pickerRow.Children.Count > 0 && _pickerRow.Children[^1] is CommentThreadButton close)
        {
            AutomationProperties.SetName(close, labels.CloseReactions);
        }
    }

    /// <summary>A face of the action row starts entering: the picker staggers its emoji in and takes focus.</summary>
    private void OnFaceEntering(Control face, bool animated)
    {
        if (ReferenceEquals(face, _pickerRow) && _emoji is not null)
        {
            for (var i = 0; i < _emoji.Count; i++)
            {
                var (button, pop) = _emoji[i];
                if (pop is null)
                {
                    pop = new MotionValue<double>(button, 1, MotionVectors.Double);
                    var target = button;
                    pop.Changed += p => ApplyPop(target, p);
                    _emoji[i] = (button, pop);
                }
                if (animated && ArcMotion.IsFull(this))
                {
                    // Arc: scale .6 → 1 and opacity on the snappy spring, staggered by stagger.item (35ms).
                    pop.Jump(0);
                    _ = pop.AnimateTo(1, MotionSpec.Spring(ArcSpring.Snappy, TimeSpan.FromTicks(ArcMotionPresets.StaggerItem.Ticks * i)));
                }
                else
                {
                    pop.Jump(1);
                }
                ApplyPop(button, pop.Value);
            }
            if (_emoji.Count > 0)
            {
                _emoji[0].Button.Focus(_owner.FocusMethod);
            }
        }
        else if (ReferenceEquals(face, _confirmRow))
        {
            _confirmDelete?.Focus(_owner.FocusMethod);
        }
        else if (ReferenceEquals(face, _actionsRow))
        {
            RestoreFocus();
        }
    }

    private static void ApplyPop(CommentThreadButton button, double p)
    {
        var scale = 0.6 + 0.4 * p;
        if (button.RenderTransform is ScaleTransform transform)
        {
            transform.ScaleX = scale;
            transform.ScaleY = scale;
        }
        button.Opacity = Math.Clamp(p, 0, 1);
    }

    private void OnArticlePropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsPointerOverProperty || e.Property == IsKeyboardFocusWithinProperty)
        {
            UpdateReveal();
        }
    }

    private void OnArticlePressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Pointer.Type == PointerType.Touch)
        {
            _owner.NoteTouch();
        }
    }

    /// <summary>Actions come forward on hover or focus, always while a prompt or the picker is open, and on touch.</summary>
    public void UpdateReveal()
    {
        var revealed = _mode is CommentThreadItemMode.Confirm or CommentThreadItemMode.Picker
                       || _article.IsPointerOver || _article.IsKeyboardFocusWithin || _owner.UsesTouch;
        if (revealed && _actionsRow is null && Comment is not { IsDeleted: true })
        {
            EnsureActions();
        }
        _reveal.IsRevealed = revealed;
    }
}
