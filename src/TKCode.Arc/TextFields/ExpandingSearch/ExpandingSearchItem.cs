using System.Windows.Input;
using Avalonia;
using Avalonia.Interactivity;

namespace TKCode.Arc;

/// <summary>The edge an <see cref="ExpandingSearch"/> button sits on; the field grows away from it.</summary>
public enum ExpandingSearchAnchor
{
    Start,
    End
}

/// <summary>One searchable entry of an <see cref="ExpandingSearch"/>.</summary>
public class ExpandingSearchItem : AvaloniaObject
{
    public static readonly StyledProperty<string> IdProperty =
        AvaloniaProperty.Register<ExpandingSearchItem, string>(nameof(Id), string.Empty);

    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<ExpandingSearchItem, string>(nameof(Title), string.Empty);

    public static readonly StyledProperty<string?> MetaProperty =
        AvaloniaProperty.Register<ExpandingSearchItem, string?>(nameof(Meta));

    public static readonly StyledProperty<string?> GroupProperty =
        AvaloniaProperty.Register<ExpandingSearchItem, string?>(nameof(Group));

    public static readonly StyledProperty<object?> IconProperty =
        AvaloniaProperty.Register<ExpandingSearchItem, object?>(nameof(Icon));

    public static readonly StyledProperty<IList<string>?> KeywordsProperty =
        AvaloniaProperty.Register<ExpandingSearchItem, IList<string>?>(nameof(Keywords));

    public static readonly StyledProperty<object?> TagProperty =
        AvaloniaProperty.Register<ExpandingSearchItem, object?>(nameof(Tag));

    /// <summary>Stable id (defaults to the title).</summary>
    public string Id { get => GetValue(IdProperty); set => SetValue(IdProperty, value); }

    /// <summary>The line that is searched first and shown in bold where it matches.</summary>
    public string Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <summary>One short line under the title (type, owner, last edit); also searched.</summary>
    public string? Meta { get => GetValue(MetaProperty); set => SetValue(MetaProperty, value); }

    /// <summary>Results gather under this heading, in the order groups first appear.</summary>
    public string? Group { get => GetValue(GroupProperty); set => SetValue(GroupProperty, value); }

    /// <summary>An 18px leading icon: a Lucide <see cref="Avalonia.Media.Geometry"/> or any control.</summary>
    public object? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }

    /// <summary>Extra words that also find this item.</summary>
    public IList<string>? Keywords { get => GetValue(KeywordsProperty); set => SetValue(KeywordsProperty, value); }

    /// <summary>Any value you want back when the item is chosen.</summary>
    public object? Tag { get => GetValue(TagProperty); set => SetValue(TagProperty, value); }

    internal string Key => string.IsNullOrEmpty(Id) ? Title : Id;

    public override string ToString() => Title;
}

/// <summary>Arguments of <see cref="ExpandingSearch.ItemInvoked"/>.</summary>
public sealed class ExpandingSearchItemSelectedEventArgs : RoutedEventArgs
{
    public ExpandingSearchItemSelectedEventArgs(RoutedEvent routedEvent, ExpandingSearchItem item)
        : base(routedEvent)
    {
        Item = item;
    }

    /// <summary>The chosen item.</summary>
    public ExpandingSearchItem Item { get; }
}

/// <summary>Arc's ranking and grouping for <see cref="ExpandingSearch"/> results.</summary>
internal static class ExpandingSearchRanking
{
    internal static bool IsAscii(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] > 0x7F)
            {
                return false;
            }
        }
        return true;
    }

    internal static int IndexOfIgnoreCase(string text, string query, bool queryAscii)
    {
        var comparison = queryAscii && IsAscii(text)
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.CurrentCultureIgnoreCase;
        return text.IndexOf(query, comparison);
    }

    /// <summary>
    /// Title starts beat word starts, which beat matches inside a word, which beat keyword and meta matches.
    /// Ties keep the original order.
    /// </summary>
    public static List<ExpandingSearchItem> Rank(IReadOnlyList<ExpandingSearchItem> items, string query, int limit)
    {
        var result = new List<ExpandingSearchItem>(Math.Min(limit, items.Count));
        if (limit <= 0 || items.Count == 0)
        {
            return result;
        }
        var queryAscii = IsAscii(query);
        List<ExpandingSearchItem>? b0 = null;
        List<ExpandingSearchItem>? b1 = null;
        List<ExpandingSearchItem>? b2 = null;
        List<ExpandingSearchItem>? b3 = null;
        var c0 = 0;
        var c1 = 0;
        var c2 = 0;
        var c3 = 0;
        for (var order = 0; order < items.Count; order++)
        {
            var item = items[order];
            var title = item.Title;
            var at = IndexOfIgnoreCase(title, query, queryAscii);
            if (at == 0)
            {
                b0 ??= new List<ExpandingSearchItem>(Math.Min(limit, 8));
                b0.Add(item);
                c0++;
                if (c0 >= limit)
                {
                    break;
                }
                continue;
            }
            if (at > 0)
            {
                if (IsBoundary(title[at - 1]))
                {
                    if (c0 + c1 < limit)
                    {
                        b1 ??= new List<ExpandingSearchItem>(Math.Min(limit, 8));
                        b1.Add(item);
                        c1++;
                    }
                }
                else if (c0 + c1 + c2 < limit)
                {
                    b2 ??= new List<ExpandingSearchItem>(Math.Min(limit, 8));
                    b2.Add(item);
                    c2++;
                }
                continue;
            }
            if (c0 + c1 + c2 + c3 >= limit)
            {
                continue;
            }
            var extra = Contains(item.Meta, query, queryAscii);
            if (!extra && item.Keywords is { } keywords)
            {
                for (var k = 0; k < keywords.Count; k++)
                {
                    if (Contains(keywords[k], query, queryAscii))
                    {
                        extra = true;
                        break;
                    }
                }
            }
            if (extra)
            {
                b3 ??= new List<ExpandingSearchItem>(Math.Min(limit, 8));
                b3.Add(item);
                c3++;
            }
        }
        AppendUpTo(result, b0, limit);
        AppendUpTo(result, b1, limit);
        AppendUpTo(result, b2, limit);
        AppendUpTo(result, b3, limit);
        return result;
    }

    private static void AppendUpTo(List<ExpandingSearchItem> target, List<ExpandingSearchItem>? bucket, int limit)
    {
        if (bucket is null || target.Count >= limit)
        {
            return;
        }
        var take = Math.Min(bucket.Count, limit - target.Count);
        for (var i = 0; i < take; i++)
        {
            target.Add(bucket[i]);
        }
    }

    private static bool Contains(string? text, string query, bool queryAscii)
        => text is not null && IndexOfIgnoreCase(text, query, queryAscii) >= 0;

    private static bool IsBoundary(char c) => char.IsWhiteSpace(c) || c == '-' || c == '/';

    internal static void BuildGroupOrder(IReadOnlyList<ExpandingSearchItem> source, Dictionary<string, int> order)
    {
        order.Clear();
        for (var i = 0; i < source.Count; i++)
        {
            order.TryAdd(source[i].Group ?? string.Empty, i);
        }
    }

    /// <summary>Groups <paramref name="list"/> in the order each group first appears in <paramref name="source"/>.</summary>
    public static List<(string Name, List<ExpandingSearchItem> Items)> Group(List<ExpandingSearchItem> list, IReadOnlyList<ExpandingSearchItem> source,
        Dictionary<string, int>? cachedOrder = null)
    {
        Dictionary<string, int> order;
        if (cachedOrder is not null)
        {
            order = cachedOrder;
        }
        else
        {
            order = new Dictionary<string, int>(StringComparer.Ordinal);
            BuildGroupOrder(source, order);
        }
        var groups = new List<(string Name, List<ExpandingSearchItem> Items)>();
        GroupInto(list, order, groups, listPool: null);
        return groups;
    }

    internal static void GroupInto(List<ExpandingSearchItem> list, Dictionary<string, int> order,
        List<(string Name, List<ExpandingSearchItem> Items)> groups, List<List<ExpandingSearchItem>>? listPool)
    {
        for (var i = 0; i < groups.Count; i++)
        {
            var bucket = groups[i].Items;
            bucket.Clear();
            listPool?.Add(bucket);
        }
        groups.Clear();
        for (var i = 0; i < list.Count; i++)
        {
            var item = list[i];
            var name = item.Group ?? string.Empty;
            var index = -1;
            for (var g = 0; g < groups.Count; g++)
            {
                if (string.Equals(groups[g].Name, name, StringComparison.Ordinal))
                {
                    index = g;
                    break;
                }
            }
            if (index < 0)
            {
                List<ExpandingSearchItem> bucket;
                if (listPool is { Count: > 0 })
                {
                    bucket = listPool[^1];
                    listPool.RemoveAt(listPool.Count - 1);
                }
                else
                {
                    bucket = new List<ExpandingSearchItem>();
                }
                bucket.Add(item);
                groups.Add((name, bucket));
            }
            else
            {
                groups[index].Items.Add(item);
            }
        }
        if (groups.Count > 1)
        {
            groups.Sort((a, b) => order.GetValueOrDefault(a.Name).CompareTo(order.GetValueOrDefault(b.Name)));
        }
    }
}

/// <summary>Command helper: executes a command when it can.</summary>
internal static class ExpandingSearchCommands
{
    public static void Execute(ICommand? command, object? parameter)
    {
        if (command is not null && command.CanExecute(parameter))
        {
            command.Execute(parameter);
        }
    }
}
