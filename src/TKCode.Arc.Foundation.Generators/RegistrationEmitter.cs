using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace TKCode.Arc.Foundation.Generators
{
    /// <summary>Target class marked with <c>[ArcComponentRegistry]</c>.</summary>
    internal sealed class RegistryTarget : IEquatable<RegistryTarget>
    {
        public RegistryTarget(string className, string ns, string packageMethodName,
                              EquatableArray<string> existingMethods, EquatableArray<string> allDependencies)
        {
            ClassName = className;
            Namespace = ns;
            PackageMethodName = packageMethodName;
            ExistingMethods = existingMethods;
            AllDependencies = allDependencies;
        }

        public string ClassName { get; }
        public string Namespace { get; }
        public string PackageMethodName { get; }
        public EquatableArray<string> ExistingMethods { get; }
        public EquatableArray<string> AllDependencies { get; }

        public bool Equals(RegistryTarget? other)
            => other is not null && ClassName == other.ClassName && Namespace == other.Namespace
               && PackageMethodName == other.PackageMethodName
               && ExistingMethods.Equals(other.ExistingMethods)
               && AllDependencies.Equals(other.AllDependencies);

        public override bool Equals(object? obj) => Equals(obj as RegistryTarget);

        public override int GetHashCode() => unchecked(ClassName.GetHashCode() * 31 + PackageMethodName.GetHashCode());

        public static RegistryTarget? Create(INamedTypeSymbol symbol, AttributeData attribute)
        {
            if (attribute.ConstructorArguments.Length < 1 || attribute.ConstructorArguments[0].Value is not string packageMethodName
                || string.IsNullOrWhiteSpace(packageMethodName))
            {
                return null;
            }
            var ns = symbol.ContainingNamespace is { IsGlobalNamespace: false } c ? c.ToDisplayString() : string.Empty;
            var existing = new List<string>();
            foreach (var member in symbol.GetMembers())
            {
                if (member is IMethodSymbol method && method.MethodKind == MethodKind.Ordinary)
                {
                    existing.Add(method.Name);
                }
            }
            var deps = new List<string>();
            foreach (var named in attribute.NamedArguments)
            {
                if (named.Key == "AllDependencies" && !named.Value.IsNull && named.Value.Kind == TypedConstantKind.Array)
                {
                    foreach (var item in named.Value.Values)
                    {
                        if (item.Value is string dep && !string.IsNullOrWhiteSpace(dep))
                        {
                            deps.Add(dep);
                        }
                    }
                }
            }
            return new RegistryTarget(symbol.Name, ns, packageMethodName,
                new EquatableArray<string>(existing), new EquatableArray<string>(deps));
        }
    }

    /// <summary>A consumer `.axaml` file scanned when <c>ArcAutoRegister=true</c>.</summary>
    internal sealed class ConsumerXamlFile : IEquatable<ConsumerXamlFile>
    {
        public ConsumerXamlFile(string path, EquatableArray<ThemeTypeRef> referencedTypes)
        {
            Path = path;
            ReferencedTypes = referencedTypes;
        }

        public string Path { get; }
        public EquatableArray<ThemeTypeRef> ReferencedTypes { get; }

        public bool Equals(ConsumerXamlFile? other)
            => other is not null && Path == other.Path && ReferencedTypes.Equals(other.ReferencedTypes);

        public override bool Equals(object? obj) => Equals(obj as ConsumerXamlFile);

        public override int GetHashCode() => Path.GetHashCode();

        public static bool IsXamlFile(string path)
            => path.EndsWith(".axaml", StringComparison.OrdinalIgnoreCase)
               || path.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase);

        public static ConsumerXamlFile Parse(string path, SourceText? text)
        {
            if (text is null)
            {
                return new ConsumerXamlFile(path, EquatableArray<ThemeTypeRef>.Empty);
            }
            try
            {
                var doc = XDocument.Parse(text.ToString());
                if (doc.Root is null)
                {
                    return new ConsumerXamlFile(path, EquatableArray<ThemeTypeRef>.Empty);
                }
                var refs = ThemeFile.CollectTypeReferences(doc.Root);
                return new ConsumerXamlFile(path, new EquatableArray<ThemeTypeRef>(refs));
            }
            catch (XmlException)
            {
                return new ConsumerXamlFile(path, EquatableArray<ThemeTypeRef>.Empty);
            }
        }
    }

    /// <summary>
    /// Emits library-side trim-safe selective registration builders (<c>[ArcComponentRegistry]</c>) with automatic
    /// same-assembly dependency discovery, and consumer-side <c>UseArcAuto()</c> when <c>ArcAutoRegister=true</c>.
    /// </summary>
    internal static class RegistrationEmitter
    {
        private const string ComponentMapAttributeName = "TKCode.Arc.ArcComponentMapAttribute";

        private sealed class ComponentUnit
        {
            public ComponentUnit(string folderKey, string? category, string leafName, bool isShared)
            {
                FolderKey = folderKey;
                Category = category;
                LeafName = leafName;
                IsShared = isShared;
            }

            public string FolderKey { get; }
            public string? Category { get; }
            public string LeafName { get; }
            public bool IsShared { get; }
            public string MethodName { get; set; } = string.Empty;
            public List<TokenModel> Tokens { get; } = new List<TokenModel>();
            public List<(ThemeFile File, string MethodName, List<INamedTypeSymbol> KeyTypes)> Themes { get; } = new List<(ThemeFile, string, List<INamedTypeSymbol>)>();
            public List<string> Catalogs { get; } = new List<string>();
            public SortedSet<string> Dependencies { get; } = new SortedSet<string>(StringComparer.Ordinal);
            public SortedDictionary<string, SortedSet<string>> ExternalDependencies { get; } = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);

            public void AddExternalDependency(string packageMethod, string builderMethod)
            {
                if (!ExternalDependencies.TryGetValue(packageMethod, out var set))
                {
                    set = new SortedSet<string>(StringComparer.Ordinal);
                    ExternalDependencies.Add(packageMethod, set);
                }
                set.Add(builderMethod);
            }
        }

        public static string? EmitPackageRegistry(
            RegistryTarget target,
            string assemblyName,
            string? projectDirectory,
            List<TokenModel> tokens,
            List<(ThemeFile File, string ClassName, List<string> Keys)> assets,
            ImmutableArray<CatalogModel> catalogModels,
            List<string> generatedCatalogs,
            XmlnsMap xmlns,
            Compilation compilation)
        {
            if (tokens.Count == 0 && assets.Count == 0 && generatedCatalogs.Count == 0)
            {
                return null;
            }

            var themeMethodNames = ThemeEmitter.ComputeThemeMethodNames(assets);
            var units = new Dictionary<string, ComponentUnit>(StringComparer.OrdinalIgnoreCase);

            ComponentUnit GetOrCreateUnit(string folderKey)
            {
                if (units.TryGetValue(folderKey, out var existing))
                {
                    return existing;
                }
                ParseFolderKey(folderKey, out var category, out var leaf, out var isShared);
                var unit = new ComponentUnit(folderKey, category, leaf, isShared);
                units.Add(folderKey, unit);
                return unit;
            }

            // 1. Place themes into units and resolve their key types.
            var typeToUnit = new Dictionary<string, string>(StringComparer.Ordinal);
            var shortNameToUnits = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var generatedTypeToUnit = new Dictionary<string, string>(StringComparer.Ordinal);
            var generatedShortNameToCandidates = new Dictionary<string, List<(string Namespace, string FolderKey)>>(StringComparer.Ordinal);

            void IndexType(string fullTypeName, string shortName, string folderKey)
            {
                if (!typeToUnit.ContainsKey(fullTypeName))
                {
                    typeToUnit.Add(fullTypeName, folderKey);
                }
                if (!shortNameToUnits.TryGetValue(shortName, out var set))
                {
                    set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    shortNameToUnits.Add(shortName, set);
                }
                set.Add(folderKey);
            }

            void IndexGeneratedType(string ns, string shortName, string folderKey)
            {
                var fullTypeName = string.IsNullOrEmpty(ns) ? shortName : ns + "." + shortName;
                IndexType(fullTypeName, shortName, folderKey);
                if (!generatedTypeToUnit.ContainsKey(fullTypeName))
                {
                    generatedTypeToUnit.Add(fullTypeName, folderKey);
                }
                if (!generatedShortNameToCandidates.TryGetValue(shortName, out var list))
                {
                    list = new List<(string, string)>();
                    generatedShortNameToCandidates.Add(shortName, list);
                }
                var entry = (ns, folderKey);
                if (!list.Contains(entry))
                {
                    list.Add(entry);
                }
            }

            foreach (var (file, _, _) in assets)
            {
                var folderKey = FolderForTheme(file.RelativePath);
                var unit = GetOrCreateUnit(folderKey);
                var keyTypes = new List<INamedTypeSymbol>();
                foreach (var key in file.Keys)
                {
                    if (!key.IsType)
                    {
                        continue;
                    }
                    var resolved = xmlns.Resolve(compilation, key.XmlNamespace!, key.TypeName!);
                    if (resolved is not null && SymbolEqualityComparer.Default.Equals(resolved.ContainingAssembly, compilation.Assembly))
                    {
                        keyTypes.Add(resolved);
                        IndexType(resolved.ToDisplayString(), resolved.Name, unit.FolderKey);
                    }
                }
                unit.Themes.Add((file, themeMethodNames[file.RelativePath], keyTypes));
            }

            // 2. Place tokens into units.
            foreach (var token in tokens)
            {
                if (token.IsGlobal)
                {
                    continue;
                }
                var relPath = ThemeFile.MakeRelative(token.Location.FilePath ?? string.Empty, projectDirectory);
                var folderKey = FolderForSource(relPath);
                var unit = GetOrCreateUnit(folderKey);
                unit.Tokens.Add(token);
                var plainFull = token.Namespace.Length > 0 ? token.Namespace + "." + token.ClassName : token.ClassName;
                IndexType(plainFull, token.ClassName, unit.FolderKey);
                IndexGeneratedType(token.TokensNamespace, token.Stem + "Tokens", unit.FolderKey);
                IndexGeneratedType(token.TokensNamespace, token.Stem + "TokenKind", unit.FolderKey);
            }

            // 3. Place generated language catalogs into units.
            var catalogMap = new Dictionary<string, CatalogModel>(StringComparer.Ordinal);
            foreach (var cm in catalogModels)
            {
                var resClass = "global::" + (string.IsNullOrEmpty(cm.Namespace) ? cm.ResourcesName : cm.Namespace + "." + cm.ResourcesName);
                if (!catalogMap.ContainsKey(resClass))
                {
                    catalogMap.Add(resClass, cm);
                }
            }
            foreach (var catalogGlobal in generatedCatalogs)
            {
                string? folderKey = null;
                catalogMap.TryGetValue(catalogGlobal, out var cm);
                if (cm is not null && !string.IsNullOrEmpty(cm.FilePath))
                {
                    var rel = ThemeFile.MakeRelative(cm.FilePath!, projectDirectory);
                    folderKey = FolderForCatalog(rel);
                    if (folderKey.Length == 0 || string.Equals(folderKey, "Localization", StringComparison.OrdinalIgnoreCase))
                    {
                        // Root Localization/ folder: try matching unit by stem (e.g. DataGridLangResource -> DataGrid).
                        var stem = StripSuffix(cm.BaseName, "LangResource");
                        folderKey = units.Values.FirstOrDefault(u =>
                            !u.IsShared && string.Equals(u.LeafName, stem, StringComparison.OrdinalIgnoreCase))?.FolderKey
                            ?? "_Localization";
                    }
                }
                var unit = GetOrCreateUnit(folderKey ?? "_Localization");
                unit.Catalogs.Add(catalogGlobal);
                if (cm is not null)
                {
                    var ns = cm.Namespace ?? string.Empty;
                    IndexType(cm.FullName, cm.Name, unit.FolderKey);
                    IndexGeneratedType(ns, cm.ResourcesName, unit.FolderKey);
                    IndexGeneratedType(ns, cm.ExtensionName, unit.FolderKey);
                    IndexGeneratedType(ns, cm.BaseName, unit.FolderKey);
                }
            }

            // 4. Discover same-assembly and cross-package transitive dependencies from XAML and C#.
            var externalByFullName = new Dictionary<string, (string PackageMethod, string BuilderMethod)>(StringComparer.Ordinal);
            var externalShortNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var asm in compilation.SourceModule.ReferencedAssemblySymbols)
            {
                foreach (var attr in asm.GetAttributes())
                {
                    if (attr.AttributeClass?.ToDisplayString() != ComponentMapAttributeName
                        || attr.ConstructorArguments.Length < 3
                        || attr.ConstructorArguments[0].Value is not string controlType
                        || attr.ConstructorArguments[1].Value is not string builderMethod
                        || attr.ConstructorArguments[2].Value is not string packageMethod)
                    {
                        continue;
                    }
                    if (!externalByFullName.ContainsKey(controlType))
                    {
                        externalByFullName.Add(controlType, (packageMethod, builderMethod));
                    }
                    var dot = controlType.LastIndexOf('.');
                    externalShortNames.Add(dot >= 0 ? controlType.Substring(dot + 1) : controlType);
                }
            }

            var unitByFolderPrefix = units.Keys.OrderByDescending(k => k.Length).ToArray();

            foreach (var unit in units.Values)
            {
                foreach (var (file, _, _) in unit.Themes)
                {
                    foreach (var tref in file.ReferencedTypes)
                    {
                        var resolved = xmlns.Resolve(compilation, tref.XmlNamespace, tref.TypeName);
                        if (resolved is not null)
                        {
                            var fullName = resolved.OriginalDefinition.ToDisplayString();
                            if (SymbolEqualityComparer.Default.Equals(resolved.ContainingAssembly, compilation.Assembly))
                            {
                                if (typeToUnit.TryGetValue(fullName, out var depKey)
                                    && !string.Equals(depKey, unit.FolderKey, StringComparison.OrdinalIgnoreCase))
                                {
                                    unit.Dependencies.Add(depKey);
                                }
                            }
                            else if (externalByFullName.TryGetValue(fullName, out var ext))
                            {
                                unit.AddExternalDependency(ext.PackageMethod, ext.BuilderMethod);
                            }
                            continue;
                        }

                        // Types emitted in the same generator run (such as *LangResourceExtension / *LangResource)
                        // do not exist in the input compilation yet; match them through the XML namespace mapping.
                        foreach (var clrNs in xmlns.GetClrNamespaces(tref.XmlNamespace))
                        {
                            var candidate = string.IsNullOrEmpty(clrNs) ? tref.TypeName : clrNs + "." + tref.TypeName;
                            if (generatedTypeToUnit.TryGetValue(candidate, out var depKey)
                                && !string.Equals(depKey, unit.FolderKey, StringComparison.OrdinalIgnoreCase))
                            {
                                unit.Dependencies.Add(depKey);
                                break;
                            }
                        }
                    }
                }
            }

            // Scan C# syntax trees for semantic references to known same-assembly and referenced-package controls/tokens/catalogs.
            foreach (var tree in compilation.SyntaxTrees)
            {
                if (string.IsNullOrEmpty(tree.FilePath))
                {
                    continue;
                }
                var rel = ThemeFile.MakeRelative(tree.FilePath, projectDirectory);
                var folder = FolderForSource(rel);
                var ownerKey = FindOwningUnit(folder, unitByFolderPrefix);
                if (ownerKey is null || !units.TryGetValue(ownerKey, out var ownerUnit))
                {
                    continue;
                }
                SemanticModel? model = null;
                var root = tree.GetRoot();
                foreach (var id in root.DescendantNodes().OfType<SimpleNameSyntax>())
                {
                    var name = id.Identifier.ValueText;
                    if (!shortNameToUnits.ContainsKey(name) && !externalShortNames.Contains(name))
                    {
                        continue;
                    }
                    model ??= compilation.GetSemanticModel(tree);
                    var symbol = model.GetSymbolInfo(id).Symbol;
                    if (symbol is INamedTypeSymbol named)
                    {
                        var fullName = named.OriginalDefinition.ToDisplayString();
                        if (SymbolEqualityComparer.Default.Equals(named.ContainingAssembly, compilation.Assembly))
                        {
                            if (typeToUnit.TryGetValue(fullName, out var depKey)
                                && !string.Equals(depKey, ownerUnit.FolderKey, StringComparison.OrdinalIgnoreCase))
                            {
                                ownerUnit.Dependencies.Add(depKey);
                            }
                        }
                        else if (externalByFullName.TryGetValue(fullName, out var ext))
                        {
                            ownerUnit.AddExternalDependency(ext.PackageMethod, ext.BuilderMethod);
                        }
                    }
                    else if (symbol is null
                             && generatedShortNameToCandidates.TryGetValue(name, out var candidates)
                             && TryResolveGeneratedTypeReference(id, model, candidates, out var genDepKey)
                             && !string.Equals(genDepKey, ownerUnit.FolderKey, StringComparison.OrdinalIgnoreCase))
                    {
                        ownerUnit.Dependencies.Add(genDepKey);
                    }
                }
            }

            // 5. Assign deterministic, collision-free method names.
            var existingSet = new HashSet<string>(target.ExistingMethods, StringComparer.Ordinal);
            var publicUnits = units.Values.Where(u => !u.IsShared).OrderBy(u => u.FolderKey, StringComparer.Ordinal).ToList();
            var sharedUnits = units.Values.Where(u => u.IsShared).OrderBy(u => u.FolderKey, StringComparer.Ordinal).ToList();

            var leafCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var u in publicUnits)
            {
                var id = ThemeEmitter.Identifier(u.LeafName);
                leafCounts[id] = leafCounts.TryGetValue(id, out var c) ? c + 1 : 1;
            }
            var usedMethodNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var u in publicUnits)
            {
                var baseId = ThemeEmitter.Identifier(u.LeafName);
                var methodName = leafCounts[baseId] == 1
                    ? "Use" + baseId
                    : "Use" + ThemeEmitter.Identifier((u.Category ?? string.Empty) + baseId);
                if (!usedMethodNames.Add(methodName))
                {
                    methodName = "Use" + ThemeEmitter.Identifier(u.FolderKey);
                    usedMethodNames.Add(methodName);
                }
                u.MethodName = methodName;
            }
            foreach (var u in sharedUnits)
            {
                u.MethodName = "RegisterShared_" + ThemeEmitter.Identifier(u.FolderKey);
            }

            // 6. Emit partial builder + assembly-level ArcComponentMap attributes.
            var sb = new StringBuilder();
            sb.AppendLine("// <auto-generated by TKCode.Arc.Foundation.Generators />");
            sb.AppendLine("#nullable enable");
            sb.AppendLine();

            // Emit [assembly: ArcComponentMap(...)] for consumer-side auto-registration.
            var mapEntries = new SortedSet<string>(StringComparer.Ordinal);
            var categoryMap = BuildCategoryMap(publicUnits, usedMethodNames, existingSet);
            var unitToCategoryMethod = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in categoryMap)
            {
                foreach (var u in kv.Value)
                {
                    unitToCategoryMethod[u.FolderKey] = kv.Key;
                }
            }

            foreach (var u in publicUnits)
            {
                var catMethod = unitToCategoryMethod.TryGetValue(u.FolderKey, out var cmName) ? cmName : null;
                foreach (var (_, _, keyTypes) in u.Themes)
                {
                    foreach (var kt in keyTypes)
                    {
                        if (kt.DeclaredAccessibility != Accessibility.Public)
                        {
                            continue;
                        }
                        var fullType = kt.ToDisplayString();
                        var line = catMethod is null
                            ? $"[assembly: global::TKCode.Arc.ArcComponentMap(\"{Escape(fullType)}\", \"{u.MethodName}\", \"{Escape(target.PackageMethodName)}\")]"
                            : $"[assembly: global::TKCode.Arc.ArcComponentMap(\"{Escape(fullType)}\", \"{u.MethodName}\", \"{Escape(target.PackageMethodName)}\", \"{catMethod}\")]";
                        mapEntries.Add(line);
                    }
                }
            }
            foreach (var attrLine in mapEntries)
            {
                sb.AppendLine(attrLine);
            }
            if (mapEntries.Count > 0)
            {
                sb.AppendLine();
            }

            var asmId = ThemeEmitter.Identifier(assemblyName);
            var indent = string.Empty;
            if (target.Namespace.Length > 0)
            {
                sb.Append("namespace ").AppendLine(target.Namespace);
                sb.AppendLine("{");
                indent = "    ";
            }

            sb.Append(indent).Append("public sealed partial class ").AppendLine(target.ClassName);
            sb.Append(indent).AppendLine("{");

            // Public per-component methods.
            foreach (var u in publicUnits)
            {
                if (existingSet.Contains(u.MethodName))
                {
                    continue;
                }
                sb.Append(indent).Append("    /// <summary>Registers <c>").Append(u.FolderKey)
                  .AppendLine("</c> (its tokens, themes, localization and same-package dependencies) in a trim-safe manner.</summary>");
                sb.Append(indent).Append("    public ").Append(target.ClassName).Append(' ').Append(u.MethodName).AppendLine("()");
                sb.Append(indent).AppendLine("    {");
                sb.Append(indent).Append("        if (!_all && _registered.Add(\"").Append(Escape(u.FolderKey)).AppendLine("\"))");
                sb.Append(indent).AppendLine("        {");
                EmitUnitBody(sb, indent + "            ", u, units, asmId);
                sb.Append(indent).AppendLine("        }");
                sb.Append(indent).AppendLine("        return this;");
                sb.Append(indent).AppendLine("    }");
                sb.AppendLine();
            }

            // Public per-category rollup methods.
            foreach (var kv in categoryMap.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                if (existingSet.Contains(kv.Key))
                {
                    continue;
                }
                sb.Append(indent).Append("    /// <summary>Registers every component in the <c>").Append(kv.Key.Substring(3))
                  .AppendLine("</c> category without pulling in unrelated components.</summary>");
                sb.Append(indent).Append("    public ").Append(target.ClassName).Append(' ').Append(kv.Key).AppendLine("()");
                sb.Append(indent).AppendLine("    {");
                foreach (var u in kv.Value)
                {
                    sb.Append(indent).Append("        ").Append(u.MethodName).AppendLine("();");
                }
                sb.Append(indent).AppendLine("        return this;");
                sb.Append(indent).AppendLine("    }");
                sb.AppendLine();
            }

            // Private shared-unit helpers.
            foreach (var u in sharedUnits)
            {
                sb.Append(indent).Append("    private void ").Append(u.MethodName).AppendLine("()");
                sb.Append(indent).AppendLine("    {");
                sb.Append(indent).Append("        if (!_all && _registered.Add(\"").Append(Escape(u.FolderKey)).AppendLine("\"))");
                sb.Append(indent).AppendLine("        {");
                EmitUnitBody(sb, indent + "            ", u, units, asmId);
                sb.Append(indent).AppendLine("        }");
                sb.Append(indent).AppendLine("    }");
                sb.AppendLine();
            }

            // UseAll() if not manually provided.
            if (!existingSet.Contains("UseAll"))
            {
                sb.Append(indent).Append("    /// <summary>Registers every component in <c>").Append(assemblyName).AppendLine("</c>.</summary>");
                sb.Append(indent).Append("    public ").Append(target.ClassName).AppendLine(" UseAll()");
                sb.Append(indent).AppendLine("    {");
                sb.Append(indent).AppendLine("        if (_all)");
                sb.Append(indent).AppendLine("        {");
                sb.Append(indent).AppendLine("            return this;");
                sb.Append(indent).AppendLine("        }");
                sb.Append(indent).AppendLine("        if (_registered.Count > 0)");
                sb.Append(indent).AppendLine("        {");
                sb.Append(indent).AppendLine("            throw new global::System.InvalidOperationException(\"Call UseAll() on its own rather than mixing it with individual component selections.\");");
                sb.Append(indent).AppendLine("        }");
                sb.Append(indent).AppendLine("        _all = true;");
                foreach (var dep in target.AllDependencies)
                {
                    sb.Append(indent).Append("        _package.DependsOn(static b => b.").Append(dep).AppendLine("());");
                }
                sb.Append(indent).Append("        global::TKCode.Arc.Generated.").Append(asmId).AppendLine(".ArcGeneratedAssets.AddTo(_package);");
                sb.Append(indent).AppendLine("        return this;");
                sb.Append(indent).AppendLine("    }");
            }

            sb.Append(indent).AppendLine("}");
            if (target.Namespace.Length > 0)
            {
                sb.AppendLine("}");
            }

            return sb.ToString();
        }

        private static void EmitUnitBody(StringBuilder sb, string indent, ComponentUnit unit,
                                         Dictionary<string, ComponentUnit> allUnits, string asmId)
        {
            foreach (var depKey in unit.Dependencies)
            {
                if (allUnits.TryGetValue(depKey, out var depUnit) && depUnit.MethodName.Length > 0)
                {
                    sb.Append(indent).Append(depUnit.MethodName).AppendLine("();");
                }
            }
            foreach (var ext in unit.ExternalDependencies)
            {
                sb.Append(indent).Append("_package.DependsOn(static b => b.").Append(ext.Key).Append("(static c => c");
                foreach (var method in ext.Value)
                {
                    sb.Append('.').Append(method).Append("()");
                }
                sb.AppendLine("));");
            }
            if (unit.Tokens.Count > 0)
            {
                sb.Append(indent).Append("_package.AddTokens(new global::TKCode.Arc.ArcTokenDescriptor[] { ");
                sb.Append(string.Join(", ", unit.Tokens.Select(t => "global::" + t.TokensNamespace + "." + t.Stem + "Tokens.Descriptor")));
                sb.AppendLine(" });");
            }
            if (unit.Themes.Count > 0)
            {
                sb.Append(indent).Append("_package.AddThemes(new global::TKCode.Arc.ArcThemeAsset[] { ");
                sb.Append(string.Join(", ", unit.Themes.Select(t => "global::TKCode.Arc.Generated." + asmId + ".ArcGeneratedThemeAssets." + t.MethodName + "()")));
                sb.AppendLine(" });");
            }
            if (unit.Catalogs.Count > 0)
            {
                sb.Append(indent).Append("_package.AddLanguages(new global::TKCode.Arc.Localization.ArcLanguageCatalog[] { ");
                sb.Append(string.Join(", ", unit.Catalogs.Select(c => c + ".Catalog")));
                sb.AppendLine(" });");
            }
        }

        private static Dictionary<string, List<ComponentUnit>> BuildCategoryMap(
            List<ComponentUnit> publicUnits, HashSet<string> usedComponentMethods, HashSet<string> existingMethods)
        {
            var result = new Dictionary<string, List<ComponentUnit>>(StringComparer.Ordinal);
            foreach (var group in publicUnits.Where(u => !string.IsNullOrEmpty(u.Category))
                                             .GroupBy(u => u.Category!, StringComparer.OrdinalIgnoreCase))
            {
                var catMethod = "Use" + ThemeEmitter.Identifier(group.Key);
                if (usedComponentMethods.Contains(catMethod) || existingMethods.Contains(catMethod))
                {
                    continue;
                }
                var list = group.OrderBy(u => u.MethodName, StringComparer.Ordinal).ToList();
                if (list.Count > 0)
                {
                    result[catMethod] = list;
                }
            }
            return result;
        }

        public static string? EmitConsumerAutoRegistration(
            Compilation compilation,
            ImmutableArray<ConsumerXamlFile> xamlFiles,
            string? declaredComponents,
            XmlnsMap xmlns)
        {
            // Collect all [assembly: ArcComponentMap] entries from referenced assemblies.
            var byFullName = new Dictionary<string, (string PackageMethod, string BuilderMethod)>(StringComparer.Ordinal);
            var byShortName = new Dictionary<string, List<(string PackageMethod, string BuilderMethod)>>(StringComparer.Ordinal);
            var byBuilderStem = new Dictionary<string, List<(string PackageMethod, string BuilderMethod)>>(StringComparer.OrdinalIgnoreCase);

            void CollectFromAssembly(IAssemblySymbol assembly)
            {
                foreach (var attr in assembly.GetAttributes())
                {
                    if (attr.AttributeClass?.ToDisplayString() != ComponentMapAttributeName
                        || attr.ConstructorArguments.Length < 3
                        || attr.ConstructorArguments[0].Value is not string controlType
                        || attr.ConstructorArguments[1].Value is not string builderMethod
                        || attr.ConstructorArguments[2].Value is not string packageMethod)
                    {
                        continue;
                    }
                    var entry = (packageMethod, builderMethod);
                    if (!byFullName.ContainsKey(controlType))
                    {
                        byFullName.Add(controlType, entry);
                    }
                    var dot = controlType.LastIndexOf('.');
                    var shortName = dot >= 0 ? controlType.Substring(dot + 1) : controlType;
                    if (!byShortName.TryGetValue(shortName, out var list))
                    {
                        list = new List<(string, string)>();
                        byShortName.Add(shortName, list);
                    }
                    if (!list.Contains(entry))
                    {
                        list.Add(entry);
                    }
                    var stem = builderMethod.StartsWith("Use", StringComparison.Ordinal) ? builderMethod.Substring(3) : builderMethod;
                    if (!byBuilderStem.TryGetValue(stem, out var stemList))
                    {
                        stemList = new List<(string, string)>();
                        byBuilderStem.Add(stem, stemList);
                    }
                    if (!stemList.Contains(entry))
                    {
                        stemList.Add(entry);
                    }
                }
            }

            CollectFromAssembly(compilation.Assembly);
            foreach (var asm in compilation.SourceModule.ReferencedAssemblySymbols)
            {
                CollectFromAssembly(asm);
            }

            var selected = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
            void Select((string PackageMethod, string BuilderMethod) entry)
            {
                if (!selected.TryGetValue(entry.PackageMethod, out var methods))
                {
                    methods = new SortedSet<string>(StringComparer.Ordinal);
                    selected.Add(entry.PackageMethod, methods);
                }
                methods.Add(entry.BuilderMethod);
            }

            // 1. From XAML files.
            foreach (var xaml in xamlFiles)
            {
                foreach (var tref in xaml.ReferencedTypes)
                {
                    var resolved = xmlns.Resolve(compilation, tref.XmlNamespace, tref.TypeName);
                    if (resolved is not null)
                    {
                        if (byFullName.TryGetValue(resolved.OriginalDefinition.ToDisplayString(), out var entry))
                        {
                            Select(entry);
                        }
                    }
                    else if (byShortName.TryGetValue(tref.TypeName, out var shortEntries))
                    {
                        foreach (var e in shortEntries)
                        {
                            Select(e);
                        }
                    }
                }
            }

            // 2. From C# syntax trees (semantic type references matching known Arc controls).
            if (byShortName.Count > 0)
            {
                foreach (var tree in compilation.SyntaxTrees)
                {
                    SemanticModel? model = null;
                    var root = tree.GetRoot();
                    foreach (var id in root.DescendantNodes().OfType<SimpleNameSyntax>())
                    {
                        if (!byShortName.ContainsKey(id.Identifier.ValueText))
                        {
                            continue;
                        }
                        model ??= compilation.GetSemanticModel(tree);
                        var symbol = model.GetSymbolInfo(id).Symbol;
                        if (symbol is INamedTypeSymbol named
                            && byFullName.TryGetValue(named.OriginalDefinition.ToDisplayString(), out var entry))
                        {
                            Select(entry);
                        }
                    }
                }
            }

            // 3. From MSBuild <ArcComponent Include="..." />.
            if (!string.IsNullOrWhiteSpace(declaredComponents))
            {
                foreach (var raw in declaredComponents!.Split(new[] { ',', ';', ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var name = raw.Trim();
                    if (byFullName.TryGetValue(name, out var fullEntry))
                    {
                        Select(fullEntry);
                    }
                    else if (byShortName.TryGetValue(name, out var shortEntries))
                    {
                        foreach (var e in shortEntries)
                        {
                            Select(e);
                        }
                    }
                    else if (byBuilderStem.TryGetValue(name, out var stemEntries))
                    {
                        foreach (var e in stemEntries)
                        {
                            Select(e);
                        }
                    }
                }
            }

            var sb = new StringBuilder();
            sb.AppendLine("// <auto-generated by TKCode.Arc.Foundation.Generators (ArcAutoRegister) />");
            sb.AppendLine("#nullable enable");
            sb.AppendLine();
            sb.AppendLine("namespace TKCode.Arc");
            sb.AppendLine("{");
            sb.AppendLine("    /// <summary>Auto-generated trim-safe Arc registration covering only the controls referenced by this project.</summary>");
            sb.AppendLine("    internal static class ArcAutoRegistrationExtensions");
            sb.AppendLine("    {");
            sb.AppendLine("        /// <summary>Registers only the Arc components detected in this project's XAML, C# and &lt;ArcComponent&gt; items.</summary>");
            sb.AppendLine("        public static global::TKCode.Arc.ArcBuilder UseArcAuto(this global::TKCode.Arc.ArcBuilder builder)");
            sb.AppendLine("        {");
            if (selected.Count == 0)
            {
                sb.AppendLine("            builder.UseArcCore();");
            }
            else
            {
                foreach (var kv in selected)
                {
                    sb.Append("            builder.").Append(kv.Key).Append("(static b => b");
                    foreach (var m in kv.Value)
                    {
                        sb.Append('.').Append(m).Append("()");
                    }
                    sb.AppendLine(");");
                }
            }
            sb.AppendLine("            return builder;");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string FolderForTheme(string relativePath)
        {
            var normalized = relativePath.Replace('\\', '/');
            var dir = DirectoryOf(normalized);
            if (dir.EndsWith("/Themes", StringComparison.OrdinalIgnoreCase))
            {
                dir = dir.Substring(0, dir.Length - "/Themes".Length);
            }
            else if (string.Equals(dir, "Themes", StringComparison.OrdinalIgnoreCase))
            {
                dir = string.Empty;
            }
            if (dir.Length == 0)
            {
                var file = FileNameWithoutExtension(normalized);
                return StripSuffix(file, "Theme");
            }
            return dir;
        }

        private static string FolderForSource(string relativePath)
        {
            var normalized = relativePath.Replace('\\', '/');
            var dir = DirectoryOf(normalized);
            if (dir.EndsWith("/Themes", StringComparison.OrdinalIgnoreCase))
            {
                dir = dir.Substring(0, dir.Length - "/Themes".Length);
            }
            else if (dir.EndsWith("/Logic", StringComparison.OrdinalIgnoreCase))
            {
                dir = dir.Substring(0, dir.Length - "/Logic".Length);
            }
            else if (dir.EndsWith("/Parts", StringComparison.OrdinalIgnoreCase))
            {
                dir = dir.Substring(0, dir.Length - "/Parts".Length);
            }
            return dir;
        }

        private static string FolderForCatalog(string relativePath)
        {
            var normalized = relativePath.Replace('\\', '/');
            var dir = DirectoryOf(normalized);
            if (dir.EndsWith("/Localization", StringComparison.OrdinalIgnoreCase))
            {
                dir = dir.Substring(0, dir.Length - "/Localization".Length);
            }
            return dir;
        }

        private static void ParseFolderKey(string folderKey, out string? category, out string leaf, out bool isShared)
        {
            var parts = folderKey.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            isShared = parts.Length == 0 || parts.Any(p => p.StartsWith("_", StringComparison.Ordinal));
            if (parts.Length == 0)
            {
                category = null;
                leaf = "Root";
                return;
            }
            if (parts.Length == 1)
            {
                category = null;
                leaf = parts[0];
                return;
            }
            // Strip top-level "Blocks" / "Screens" wrapper if present so Blocks/Ai/AiChat -> Category=Ai, Leaf=AiChat.
            if (parts.Length >= 3 && (string.Equals(parts[0], "Blocks", StringComparison.OrdinalIgnoreCase)
                                      || string.Equals(parts[0], "Screens", StringComparison.OrdinalIgnoreCase)))
            {
                category = parts[1];
                leaf = parts[parts.Length - 1];
                return;
            }
            category = parts[0];
            leaf = parts[parts.Length - 1];
        }

        private static string? FindOwningUnit(string sourceFolder, string[] orderedUnitFolders)
        {
            foreach (var folder in orderedUnitFolders)
            {
                if (string.Equals(sourceFolder, folder, StringComparison.OrdinalIgnoreCase))
                {
                    return folder;
                }
                if (sourceFolder.Length > folder.Length
                    && sourceFolder.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
                    && sourceFolder[folder.Length] == '/')
                {
                    return folder;
                }
            }
            return null;
        }

        private static string DirectoryOf(string normalizedPath)
        {
            var slash = normalizedPath.LastIndexOf('/');
            return slash > 0 ? normalizedPath.Substring(0, slash) : string.Empty;
        }

        private static string FileNameWithoutExtension(string normalizedPath)
        {
            var slash = normalizedPath.LastIndexOf('/');
            var name = slash >= 0 ? normalizedPath.Substring(slash + 1) : normalizedPath;
            var dot = name.LastIndexOf('.');
            return dot > 0 ? name.Substring(0, dot) : name;
        }

        private static string StripSuffix(string text, string suffix)
            => text.EndsWith(suffix, StringComparison.Ordinal) && text.Length > suffix.Length
                ? text.Substring(0, text.Length - suffix.Length)
                : text;

        private static string Escape(string s)
            => s.Replace("\\", "\\\\").Replace("\"", "\\\"");

        private static bool TryResolveGeneratedTypeReference(
            SimpleNameSyntax id,
            SemanticModel model,
            List<(string Namespace, string FolderKey)> candidates,
            out string folderKey)
        {
            folderKey = string.Empty;

            if (id.Parent is NameColonSyntax
                || (id.Parent is NameEqualsSyntax nameEquals && nameEquals.Name == id))
            {
                return false;
            }
            for (var anc = id.Parent; anc is not null; anc = anc.Parent)
            {
                if (anc is BaseNamespaceDeclarationSyntax nsDecl && nsDecl.Name.Contains(id))
                {
                    return false;
                }
                if (anc is UsingDirectiveSyntax usingDir)
                {
                    if (usingDir.StaticKeyword.IsKind(SyntaxKind.None) && usingDir.Alias is null)
                    {
                        return false;
                    }
                    break;
                }
                if (anc is MemberDeclarationSyntax or StatementSyntax or ExpressionSyntax)
                {
                    break;
                }
            }

            if (id.Parent is MemberAccessExpressionSyntax memberAccess && memberAccess.Name == id)
            {
                return TryMatchQualifier(memberAccess.Expression, model, candidates, out folderKey);
            }
            if (id.Parent is QualifiedNameSyntax qualified && qualified.Right == id)
            {
                return TryMatchQualifier(qualified.Left, model, candidates, out folderKey);
            }
            if (id.Parent is AliasQualifiedNameSyntax aliasQualified && aliasQualified.Name == id)
            {
                if (!string.Equals(aliasQualified.Alias.Identifier.ValueText, "global", StringComparison.Ordinal))
                {
                    return false;
                }
                return TryMatchNamespace(string.Empty, candidates, out folderKey);
            }

            return TryMatchNamespaceInScope(id, model, candidates, out folderKey);
        }

        private static bool TryMatchQualifier(
            SyntaxNode qualifier,
            SemanticModel model,
            List<(string Namespace, string FolderKey)> candidates,
            out string folderKey)
        {
            folderKey = string.Empty;
            var qualifierSymbol = model.GetSymbolInfo(qualifier).Symbol;
            if (qualifierSymbol is INamespaceSymbol nsSym)
            {
                var nsName = nsSym.IsGlobalNamespace ? string.Empty : nsSym.ToDisplayString();
                return TryMatchNamespace(nsName, candidates, out folderKey);
            }
            if (qualifierSymbol is not null)
            {
                return false;
            }
            if (!TryReadNamespaceChain(qualifier, out var rawNs, out var isGlobal))
            {
                return false;
            }
            if (TryMatchNamespace(rawNs, candidates, out folderKey))
            {
                return true;
            }
            if (!isGlobal)
            {
                foreach (var enclosing in GetEnclosingNamespaces(qualifier, model))
                {
                    var combined = enclosing.Length == 0 ? rawNs : enclosing + "." + rawNs;
                    if (TryMatchNamespace(combined, candidates, out folderKey))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool TryMatchNamespaceInScope(
            SimpleNameSyntax id,
            SemanticModel model,
            List<(string Namespace, string FolderKey)> candidates,
            out string folderKey)
        {
            if (TryMatchNamespace(string.Empty, candidates, out folderKey))
            {
                return true;
            }
            foreach (var enclosing in GetEnclosingNamespaces(id, model))
            {
                if (TryMatchNamespace(enclosing, candidates, out folderKey))
                {
                    return true;
                }
            }
            foreach (var scope in model.GetImportScopes(id.SpanStart))
            {
                foreach (var import in scope.Imports)
                {
                    if (import.NamespaceOrType is INamespaceSymbol nsSym)
                    {
                        var nsName = nsSym.IsGlobalNamespace ? string.Empty : nsSym.ToDisplayString();
                        if (TryMatchNamespace(nsName, candidates, out folderKey))
                        {
                            return true;
                        }
                    }
                }
            }
            for (var anc = id.Parent; anc is not null; anc = anc.Parent)
            {
                SyntaxList<UsingDirectiveSyntax> usings;
                if (anc is BaseNamespaceDeclarationSyntax nsDecl)
                {
                    usings = nsDecl.Usings;
                }
                else if (anc is CompilationUnitSyntax compUnit)
                {
                    usings = compUnit.Usings;
                }
                else
                {
                    continue;
                }
                foreach (var u in usings)
                {
                    if (!u.StaticKeyword.IsKind(SyntaxKind.None) || u.Alias is not null || u.Name is null)
                    {
                        continue;
                    }
                    if (TryReadNamespaceChain(u.Name, out var importedNs, out _)
                        && TryMatchNamespace(importedNs, candidates, out folderKey))
                    {
                        return true;
                    }
                }
            }
            folderKey = string.Empty;
            return false;
        }

        private static bool TryMatchNamespace(
            string ns,
            List<(string Namespace, string FolderKey)> candidates,
            out string folderKey)
        {
            foreach (var candidate in candidates)
            {
                if (string.Equals(candidate.Namespace, ns, StringComparison.Ordinal))
                {
                    folderKey = candidate.FolderKey;
                    return true;
                }
            }
            folderKey = string.Empty;
            return false;
        }

        private static IEnumerable<string> GetEnclosingNamespaces(SyntaxNode node, SemanticModel model)
        {
            var enclosing = model.GetEnclosingSymbol(node.SpanStart);
            var ns = enclosing as INamespaceSymbol ?? enclosing?.ContainingNamespace;
            while (ns is not null && !ns.IsGlobalNamespace)
            {
                yield return ns.ToDisplayString();
                ns = ns.ContainingNamespace;
            }
        }

        private static bool TryReadNamespaceChain(SyntaxNode node, out string result, out bool isGlobal)
        {
            isGlobal = false;
            switch (node)
            {
                case IdentifierNameSyntax ident:
                    result = ident.Identifier.ValueText;
                    return true;
                case AliasQualifiedNameSyntax alias when string.Equals(alias.Alias.Identifier.ValueText, "global", StringComparison.Ordinal):
                    isGlobal = true;
                    result = alias.Name.Identifier.ValueText;
                    return true;
                case QualifiedNameSyntax qualified:
                    if (TryReadNamespaceChain(qualified.Left, out var leftNs, out isGlobal))
                    {
                        result = leftNs + "." + qualified.Right.Identifier.ValueText;
                        return true;
                    }
                    break;
                case MemberAccessExpressionSyntax member when member.IsKind(SyntaxKind.SimpleMemberAccessExpression):
                    if (TryReadNamespaceChain(member.Expression, out var exprNs, out isGlobal))
                    {
                        result = exprNs + "." + member.Name.Identifier.ValueText;
                        return true;
                    }
                    break;
            }
            result = string.Empty;
            return false;
        }
    }
}
