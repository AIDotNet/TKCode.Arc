using System.ComponentModel;
using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>Delegate used by source-generated token descriptors to apply a string override without reflection.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public delegate bool ArcTokenSetter(ArcTokenDescriptor descriptor, AbstractControlDesignToken token, string name, string value, out string? error);

/// <summary>
/// Generated description of one token class: its identity, token names, resource keys, and reflection-free code that
/// creates the token, writes its values and applies string overrides. One instance per <c>[ControlDesignToken]</c> class,
/// emitted by the Foundation generator; applications do not derive from it.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class ArcTokenDescriptor
{
    private readonly string[] _tokenNames;
    private readonly object[] _keys;

    /// <summary>Creates a descriptor. Called by generated code only.</summary>
    /// <param name="identity">The identity (token class name without the <c>Token</c> suffix).</param>
    /// <param name="isGlobal">Whether this is the global identity.</param>
    /// <param name="tokenNames">The token (property) names, in <c>XxxTokenKind</c> order.</param>
    /// <param name="keys">The resource keys (boxed <c>XxxTokenKind</c> values), in the same order.</param>
    protected ArcTokenDescriptor(string identity, bool isGlobal, string[] tokenNames, object[] keys)
    {
        if (tokenNames.Length != keys.Length)
        {
            throw new ArgumentException("Every token needs exactly one key.", nameof(keys));
        }
        Identity = identity;
        IsGlobal = isGlobal;
        _tokenNames = tokenNames;
        _keys = keys;
    }

    /// <summary>The identity: the token class name without the <c>Token</c> suffix.</summary>
    public string Identity { get; }

    /// <summary>Whether this is the global identity (receives overrides that name no identity).</summary>
    public bool IsGlobal { get; }

    /// <summary>The token names, in <c>XxxTokenKind</c> order.</summary>
    public IReadOnlyList<string> TokenNames => _tokenNames;

    /// <summary>Whether this descriptor defines a token named <paramref name="name"/>.</summary>
    internal bool HasToken(string name)
    {
        for (var i = 0; i < _tokenNames.Length; i++)
        {
            if (string.Equals(_tokenNames[i], name, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The resource keys, in <c>XxxTokenKind</c> order. A key is the boxed <c>XxxTokenKind</c> value.</summary>
    public IReadOnlyList<object> Keys => _keys;

    /// <summary>Creates a fresh token instance.</summary>
    public abstract AbstractControlDesignToken CreateToken();

    /// <summary>
    /// Writes the token's values into <paramref name="values"/> (same order as <see cref="Keys"/>). Colors are written as
    /// immutable solid color brushes.
    /// </summary>
    /// <param name="token">A token created by <see cref="CreateToken"/>.</param>
    /// <param name="values">The destination, at least <see cref="Keys"/> long.</param>
    public abstract void Write(AbstractControlDesignToken token, object?[] values);

    /// <summary>
    /// Parses <paramref name="value"/> by the type of token <paramref name="name"/> and assigns it.
    /// </summary>
    /// <param name="token">A token created by <see cref="CreateToken"/>.</param>
    /// <param name="name">The token name.</param>
    /// <param name="value">The value text.</param>
    /// <param name="error">Why the override was rejected, when the method returns false.</param>
    /// <returns>True when the value was parsed and assigned.</returns>
    public abstract bool TrySetToken(AbstractControlDesignToken token, string name, string value, out string? error);

    /// <summary>Message for an unknown token name. Used by generated code.</summary>
    /// <param name="name">The token name that was not found.</param>
    protected string UnknownToken(string name)
        => $"'{Identity}' has no token named '{name}'.";

    /// <summary>Message for a value that does not parse. Used by generated code.</summary>
    /// <param name="name">The token name.</param>
    /// <param name="typeName">The token's type as shown to the user.</param>
    /// <param name="value">The value text.</param>
    protected string InvalidValue(string name, string typeName, string value)
        => $"'{value}' is not a valid {typeName} for token '{Identity}.{name}'.";

    /// <summary>Creates a descriptor backed by static generated delegates, avoiding a per-token subclass.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static ArcTokenDescriptor Create(
        string identity,
        bool isGlobal,
        string[] tokenNames,
        object[] keys,
        Func<AbstractControlDesignToken> createToken,
        Action<AbstractControlDesignToken, object?[]> write,
        ArcTokenSetter trySetToken)
        => new DelegateArcTokenDescriptor(identity, isGlobal, tokenNames, keys, createToken, write, trySetToken);

    /// <summary>Reports an unknown token error and returns false.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool FailUnknown(string name, out string? error)
    {
        error = UnknownToken(name);
        return false;
    }

    /// <summary>Reports an invalid token value error and returns false.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool FailInvalid(string name, string typeName, string value, out string? error)
    {
        error = InvalidValue(name, typeName, value);
        return false;
    }

    /// <summary>Parses a color override or sets <paramref name="error"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ParseColor(string name, string value, out Color parsed, out string? error)
    {
        if (ArcTokenValueParser.TryParseColor(value, out parsed))
        {
            error = null;
            return true;
        }
        error = InvalidValue(name, "color (#RRGGBB, #AARRGGBB or a name)", value);
        return false;
    }

    /// <summary>Parses a double override or sets <paramref name="error"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ParseDouble(string name, string value, out double parsed, out string? error)
    {
        if (ArcTokenValueParser.TryParseDouble(value, out parsed))
        {
            error = null;
            return true;
        }
        error = InvalidValue(name, "number", value);
        return false;
    }

    /// <summary>Parses an integer override or sets <paramref name="error"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ParseInt32(string name, string value, out int parsed, out string? error)
    {
        if (ArcTokenValueParser.TryParseInt32(value, out parsed))
        {
            error = null;
            return true;
        }
        error = InvalidValue(name, "integer", value);
        return false;
    }

    /// <summary>Parses a boolean override or sets <paramref name="error"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ParseBoolean(string name, string value, out bool parsed, out string? error)
    {
        if (ArcTokenValueParser.TryParseBoolean(value, out parsed))
        {
            error = null;
            return true;
        }
        error = InvalidValue(name, "boolean (true or false)", value);
        return false;
    }

    /// <summary>Parses a thickness override or sets <paramref name="error"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ParseThickness(string name, string value, out Thickness parsed, out string? error)
    {
        if (ArcTokenValueParser.TryParseThickness(value, out parsed))
        {
            error = null;
            return true;
        }
        error = InvalidValue(name, "thickness (1, 2 or 4 numbers)", value);
        return false;
    }

    /// <summary>Parses a corner radius override or sets <paramref name="error"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ParseCornerRadius(string name, string value, out CornerRadius parsed, out string? error)
    {
        if (ArcTokenValueParser.TryParseCornerRadius(value, out parsed))
        {
            error = null;
            return true;
        }
        error = InvalidValue(name, "corner radius (1 or 4 numbers)", value);
        return false;
    }

    /// <summary>Parses a box shadows override or sets <paramref name="error"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ParseBoxShadows(string name, string value, out BoxShadows parsed, out string? error)
    {
        if (ArcTokenValueParser.TryParseBoxShadows(value, out parsed))
        {
            error = null;
            return true;
        }
        error = InvalidValue(name, "box shadow list", value);
        return false;
    }

    /// <summary>Parses a font family override or sets <paramref name="error"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ParseFontFamily(string name, string value, out FontFamily parsed, out string? error)
    {
        if (ArcTokenValueParser.TryParseFontFamily(value, out parsed))
        {
            error = null;
            return true;
        }
        error = InvalidValue(name, "font family", value);
        return false;
    }

    /// <summary>Parses a duration override or sets <paramref name="error"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ParseTimeSpan(string name, string value, out TimeSpan parsed, out string? error)
    {
        if (ArcTokenValueParser.TryParseTimeSpan(value, out parsed))
        {
            error = null;
            return true;
        }
        error = InvalidValue(name, "duration (120ms, 0.2s or 00:00:00.120)", value);
        return false;
    }

    /// <summary>Parses an easing override or sets <paramref name="error"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ParseEasing(string name, string value, out Easing parsed, out string? error)
    {
        if (ArcTokenValueParser.TryParseEasing(value, out parsed))
        {
            error = null;
            return true;
        }
        error = InvalidValue(name, "easing (x1,y1,x2,y2 or an easing name)", value);
        return false;
    }

    private sealed class DelegateArcTokenDescriptor(
        string identity,
        bool isGlobal,
        string[] tokenNames,
        object[] keys,
        Func<AbstractControlDesignToken> createToken,
        Action<AbstractControlDesignToken, object?[]> write,
        ArcTokenSetter trySetToken)
        : ArcTokenDescriptor(identity, isGlobal, tokenNames, keys)
    {
        public override AbstractControlDesignToken CreateToken() => createToken();

        public override void Write(AbstractControlDesignToken token, object?[] values) => write(token, values);

        public override bool TrySetToken(AbstractControlDesignToken token, string name, string value, out string? error)
            => trySetToken(this, token, name, value, out error);
    }
}
