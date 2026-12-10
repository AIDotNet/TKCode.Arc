using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis.Text;

namespace TKCode.Arc.Foundation.Generators
{
    /// <summary>A top-level key of a theme file: <c>{x:Type prefix:Name}</c> or a plain string.</summary>
    internal sealed class ThemeKey : IEquatable<ThemeKey>
    {
        public ThemeKey(string text, string? xmlNamespace, string? typeName, int line, int column)
        {
            Text = text;
            XmlNamespace = xmlNamespace;
            TypeName = typeName;
            Line = line;
            Column = column;
        }

        /// <summary>The x:Key text as written.</summary>
        public string Text { get; }

        /// <summary>For a type key, the XML namespace of its prefix; null for a string key.</summary>
        public string? XmlNamespace { get; }

        /// <summary>For a type key, the type name without prefix.</summary>
        public string? TypeName { get; }

        public int Line { get; }
        public int Column { get; }

        public bool IsType => TypeName is not null;

        public bool Equals(ThemeKey? other)
            => other is not null && Text == other.Text && XmlNamespace == other.XmlNamespace && Line == other.Line;

        public override bool Equals(object? obj) => Equals(obj as ThemeKey);

        public override int GetHashCode() => Text.GetHashCode();
    }

    /// <summary>A type or token-markup reference found inside a theme file, for transitive dependency discovery.</summary>
    internal sealed class ThemeTypeRef : IEquatable<ThemeTypeRef>
    {
        public ThemeTypeRef(string xmlNamespace, string typeName)
        {
            XmlNamespace = xmlNamespace;
            TypeName = typeName;
        }

        public string XmlNamespace { get; }
        public string TypeName { get; }

        public bool Equals(ThemeTypeRef? other)
            => other is not null && XmlNamespace == other.XmlNamespace && TypeName == other.TypeName;

        public override bool Equals(object? obj) => Equals(obj as ThemeTypeRef);

        public override int GetHashCode() => unchecked(XmlNamespace.GetHashCode() * 31 + TypeName.GetHashCode());
    }

    /// <summary>A parsed <c>Themes/*Theme.axaml</c> file.</summary>
    internal sealed class ThemeFile : IEquatable<ThemeFile>
    {
        public ThemeFile(string path, string relativePath, string? className, bool isPublic, string? error,
                         EquatableArray<ThemeKey> keys, EquatableArray<ThemeTypeRef> referencedTypes)
        {
            Path = path;
            RelativePath = relativePath;
            ClassName = className;
            IsPublic = isPublic;
            Error = error;
            Keys = keys;
            ReferencedTypes = referencedTypes;
        }

        public string Path { get; }

        /// <summary>Path relative to the project directory, with forward slashes.</summary>
        public string RelativePath { get; }

        /// <summary>The x:Class value (full name), or null.</summary>
        public string? ClassName { get; }

        public bool IsPublic { get; }

        /// <summary>Why the file could not be read, or null.</summary>
        public string? Error { get; }

        public EquatableArray<ThemeKey> Keys { get; }

        /// <summary>Types referenced by element tags, TargetType, {x:Type}, or {*TokenResource} inside the XAML.</summary>
        public EquatableArray<ThemeTypeRef> ReferencedTypes { get; }

        public bool Equals(ThemeFile? other)
            => other is not null && Path == other.Path && RelativePath == other.RelativePath && ClassName == other.ClassName
               && IsPublic == other.IsPublic && Error == other.Error && Keys.Equals(other.Keys)
               && ReferencedTypes.Equals(other.ReferencedTypes);

        public override bool Equals(object? obj) => Equals(obj as ThemeFile);

        public override int GetHashCode() => Path.GetHashCode();

        /// <summary>True for <c>…/Themes/XxxTheme.axaml</c>.</summary>
        public static bool IsThemeFile(string path)
        {
            var normalized = path.Replace('\\', '/');
            var name = System.IO.Path.GetFileName(normalized);
            var directory = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(normalized) ?? string.Empty);
            return directory == "Themes" && name.EndsWith("Theme.axaml", StringComparison.Ordinal);
        }

        private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

        public static ThemeFile Parse(string path, string relativePath, SourceText? text)
        {
            if (text is null)
            {
                return new ThemeFile(path, relativePath, null, false, "the file could not be read",
                    EquatableArray<ThemeKey>.Empty, EquatableArray<ThemeTypeRef>.Empty);
            }
            XDocument document;
            try
            {
                document = XDocument.Parse(text.ToString(), LoadOptions.SetLineInfo);
            }
            catch (XmlException exception)
            {
                return new ThemeFile(path, relativePath, null, false, exception.Message,
                    EquatableArray<ThemeKey>.Empty, EquatableArray<ThemeTypeRef>.Empty);
            }
            var root = document.Root!;
            if (root.Name.LocalName != "ResourceDictionary")
            {
                return new ThemeFile(path, relativePath, null, false,
                    $"the root element is '{root.Name.LocalName}', not ResourceDictionary",
                    EquatableArray<ThemeKey>.Empty, EquatableArray<ThemeTypeRef>.Empty);
            }
            var className = (string?)root.Attribute(XName.Get("Class", XamlNamespace));
            var modifier = (string?)root.Attribute(XName.Get("ClassModifier", XamlNamespace));
            var isPublic = modifier is null || string.Equals(modifier, "public", StringComparison.OrdinalIgnoreCase);

            var keys = new List<ThemeKey>();
            foreach (var element in root.Elements())
            {
                // Property elements (ResourceDictionary.MergedDictionaries, .ThemeDictionaries) are not resources.
                if (element.Name.LocalName.IndexOf('.') >= 0)
                {
                    continue;
                }
                var key = element.Attribute(XName.Get("Key", XamlNamespace));
                if (key is null)
                {
                    continue;
                }
                var info = (IXmlLineInfo)key;
                keys.Add(ParseKey(key.Value, element, info.LineNumber, info.LinePosition));
            }
            var refs = CollectTypeReferences(root);
            return new ThemeFile(path, relativePath, className, isPublic, null,
                new EquatableArray<ThemeKey>(keys), new EquatableArray<ThemeTypeRef>(refs));
        }

        internal static List<ThemeTypeRef> CollectTypeReferences(XElement root)
        {
            var seen = new HashSet<ThemeTypeRef>();
            var list = new List<ThemeTypeRef>();

            void Add(string? xmlNs, string? typeName)
            {
                if (string.IsNullOrEmpty(xmlNs) || string.IsNullOrEmpty(typeName))
                {
                    return;
                }
                var dot = typeName!.IndexOf('.');
                var clean = dot >= 0 ? typeName.Substring(0, dot) : typeName;
                if (clean.Length == 0)
                {
                    return;
                }
                var item = new ThemeTypeRef(xmlNs!, clean);
                if (seen.Add(item))
                {
                    list.Add(item);
                }
            }

            void AddPrefixed(string raw, XElement context)
            {
                var trimmed = raw.Trim();
                if (trimmed.Length == 0)
                {
                    return;
                }
                var colon = trimmed.IndexOf(':');
                var prefix = colon > 0 ? trimmed.Substring(0, colon) : string.Empty;
                var name = colon > 0 ? trimmed.Substring(colon + 1) : trimmed;
                var ns = prefix.Length == 0 ? context.GetDefaultNamespace() : context.GetNamespaceOfPrefix(prefix);
                Add(ns?.NamespaceName, name);
            }

            foreach (var element in root.DescendantsAndSelf())
            {
                // Element tag (skip Avalonia built-ins in default Avalonia XML namespace).
                var elemNs = element.Name.NamespaceName;
                if (elemNs != "https://github.com/avaloniaui" && elemNs != XamlNamespace)
                {
                    Add(elemNs, element.Name.LocalName);
                }

                foreach (var attr in element.Attributes())
                {
                    if (attr.IsNamespaceDeclaration)
                    {
                        continue;
                    }
                    var attrName = attr.Name.LocalName;
                    var attrValue = attr.Value;
                    if (attrName == "TargetType" || attrName == "DataType")
                    {
                        AddPrefixed(attrValue, element);
                        continue;
                    }
                    // Scan markup extensions like {x:Type arc:Foo}, {x:Static arc:Foo.Bar},
                    // {arc:FooTokenResource ...}, or {arc:FooLangResource ...} (including nested braces).
                    if (attrValue.IndexOf('{') >= 0 && !attrValue.StartsWith("{}", StringComparison.Ordinal))
                    {
                        var pos = 0;
                        while ((pos = attrValue.IndexOf('{', pos)) >= 0)
                        {
                            var start = pos + 1;
                            while (start < attrValue.Length && char.IsWhiteSpace(attrValue[start]))
                            {
                                start++;
                            }
                            var extEnd = start;
                            while (extEnd < attrValue.Length
                                   && !char.IsWhiteSpace(attrValue[extEnd])
                                   && attrValue[extEnd] != ','
                                   && attrValue[extEnd] != '}'
                                   && attrValue[extEnd] != '{')
                            {
                                extEnd++;
                            }
                            if (extEnd > start)
                            {
                                var ext = attrValue.Substring(start, extEnd - start);
                                var colon = ext.IndexOf(':');
                                if (colon > 0)
                                {
                                    var prefix = ext.Substring(0, colon);
                                    var local = ext.Substring(colon + 1);
                                    var extNs = element.GetNamespaceOfPrefix(prefix)?.NamespaceName;
                                    if (extNs == XamlNamespace)
                                    {
                                        if (local == "Type" || local == "TypeExtension")
                                        {
                                            var arg = ReadMarkupArgument(attrValue, extEnd, "TypeName=");
                                            if (arg.Length > 0)
                                            {
                                                AddPrefixed(arg, element);
                                            }
                                        }
                                        else if (local == "Static" || local == "StaticExtension")
                                        {
                                            var arg = ReadMarkupArgument(attrValue, extEnd, "Member=");
                                            if (arg.Length > 0)
                                            {
                                                AddPrefixed(arg, element);
                                            }
                                        }
                                    }
                                    else if (extNs is not null && extNs != "https://github.com/avaloniaui")
                                    {
                                        if (local.EndsWith("TokenResource", StringComparison.Ordinal)
                                            && local.Length > "TokenResource".Length)
                                        {
                                            // {arc:FooTokenResource Bar} -> references FooToken
                                            Add(extNs, local.Substring(0, local.Length - "Resource".Length));
                                        }
                                        else if (local.EndsWith("TokenResourceExtension", StringComparison.Ordinal)
                                                 && local.Length > "TokenResourceExtension".Length)
                                        {
                                            Add(extNs, local.Substring(0, local.Length - "ResourceExtension".Length));
                                        }
                                        else
                                        {
                                            // Prefixed markup extension such as {arc:PickerLangResource Clear}
                                            Add(extNs, local);
                                        }
                                    }
                                }
                            }
                            pos++;
                        }
                    }
                }
            }

            return list;
        }

        private static string ReadMarkupArgument(string attrValue, int afterExt, string namedPrefix)
        {
            var i = afterExt;
            while (i < attrValue.Length && (char.IsWhiteSpace(attrValue[i]) || attrValue[i] == ','))
            {
                i++;
            }
            var end = i;
            while (end < attrValue.Length && attrValue[end] != ',' && attrValue[end] != '}' && attrValue[end] != '{')
            {
                end++;
            }
            if (end <= i)
            {
                return string.Empty;
            }
            var arg = attrValue.Substring(i, end - i).Trim();
            if (arg.StartsWith(namedPrefix, StringComparison.Ordinal))
            {
                arg = arg.Substring(namedPrefix.Length).Trim();
            }
            return arg;
        }

        private static ThemeKey ParseKey(string value, XElement element, int line, int column)
        {
            var trimmed = value.Trim();
            if (trimmed.StartsWith("{", StringComparison.Ordinal) && trimmed.EndsWith("}", StringComparison.Ordinal))
            {
                var inner = trimmed.Substring(1, trimmed.Length - 2).Trim();
                var space = inner.IndexOf(' ');
                if (space > 0)
                {
                    var extension = inner.Substring(0, space);
                    var argument = inner.Substring(space + 1).Trim();
                    if (argument.StartsWith("TypeName=", StringComparison.Ordinal))
                    {
                        argument = argument.Substring("TypeName=".Length).Trim();
                    }
                    if (extension is "x:Type" or "x:TypeExtension")
                    {
                        var colon = argument.IndexOf(':');
                        var prefix = colon > 0 ? argument.Substring(0, colon) : string.Empty;
                        var name = colon > 0 ? argument.Substring(colon + 1) : argument;
                        var ns = prefix.Length == 0 ? element.GetDefaultNamespace() : element.GetNamespaceOfPrefix(prefix);
                        return new ThemeKey(trimmed, ns?.NamespaceName ?? string.Empty, name, line, column);
                    }
                }
            }
            return new ThemeKey(value, null, null, line, column);
        }

        public static string MakeRelative(string path, string? projectDirectory)
        {
            var normalized = path.Replace('\\', '/');
            if (!string.IsNullOrEmpty(projectDirectory))
            {
                var directory = projectDirectory!.Replace('\\', '/');
                if (!directory.EndsWith("/", StringComparison.Ordinal))
                {
                    directory += "/";
                }
                if (normalized.StartsWith(directory, StringComparison.OrdinalIgnoreCase))
                {
                    return normalized.Substring(directory.Length);
                }
            }
            return System.IO.Path.GetFileName(normalized);
        }

        public LinePositionSpan LineSpan(ThemeKey key)
        {
            var start = new LinePosition(Math.Max(0, key.Line - 1), Math.Max(0, key.Column - 1));
            return new LinePositionSpan(start, start);
        }

        /// <summary>
        /// The class a theme file should name: <c>&lt;RootNamespace&gt;.&lt;FileName&gt;</c>, flat like every Arc type
        /// (<c>Buttons/Button/Themes/ButtonTheme.axaml</c> → <c>TKCode.Arc.ButtonTheme</c>). Two theme files of one project
        /// with the same file name need different names; tools/dev/migrate_atomui.py prefixes the folder names then.
        /// </summary>
        public static string SuggestClassName(string relativePath, string? rootNamespace)
        {
            var name = System.IO.Path.GetFileNameWithoutExtension(relativePath.Split('/').Last(p => p.Length > 0));
            return string.IsNullOrEmpty(rootNamespace) ? name : rootNamespace + "." + name;
        }
    }
}
