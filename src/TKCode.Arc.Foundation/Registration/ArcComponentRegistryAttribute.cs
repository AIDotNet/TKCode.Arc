namespace TKCode.Arc;

/// <summary>
/// Marks a package's selective-registration builder class so <c>TKCode.Arc.Foundation.Generators</c> emits trim-safe
/// per-component and per-category <c>Use*()</c> methods together with assembly-level <see cref="ArcComponentMapAttribute"/>
/// metadata for consumer-side auto-registration.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ArcComponentRegistryAttribute : Attribute
{
    /// <summary>Creates the registry attribute.</summary>
    /// <param name="packageMethodName">
    /// The <see cref="ArcBuilder"/> extension method that accepts <c>Action&lt;TBuilder&gt;</c> (for example,
    /// <c>"UseArcControls"</c> or <c>"UseArcBlocks"</c>).
    /// </param>
    public ArcComponentRegistryAttribute(string packageMethodName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageMethodName);
        PackageMethodName = packageMethodName;
    }

    /// <summary>The <see cref="ArcBuilder"/> selective-registration extension method name.</summary>
    public string PackageMethodName { get; }

    /// <summary>
    /// Optional <see cref="ArcBuilder"/> dependency extension methods to invoke inside <c>UseAll()</c> (for example,
    /// <c>UseArcMarkdown</c>).
    /// </summary>
    public string[]? AllDependencies { get; set; }
}

/// <summary>
/// Compile-time metadata emitted on an Arc component assembly mapping a public control type to its trim-safe builder
/// registration method, read by <c>TKCode.Arc.Foundation.Generators</c> when a consumer enables
/// <c>&lt;ArcAutoRegister&gt;true&lt;/ArcAutoRegister&gt;</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class ArcComponentMapAttribute : Attribute
{
    /// <summary>Creates a component registration map entry.</summary>
    /// <param name="controlTypeName">Fully qualified CLR type name of the control (without <c>global::</c>).</param>
    /// <param name="builderMethodName">The selective builder method name (for example, <c>"UseButton"</c>).</param>
    /// <param name="packageMethodName">The <see cref="ArcBuilder"/> extension method name (for example, <c>"UseArcControls"</c>).</param>
    /// <param name="categoryMethodName">Optional category builder method name (for example, <c>"UseButtons"</c>).</param>
    public ArcComponentMapAttribute(string controlTypeName, string builderMethodName, string packageMethodName, string? categoryMethodName = null)
    {
        ControlTypeName = controlTypeName;
        BuilderMethodName = builderMethodName;
        PackageMethodName = packageMethodName;
        CategoryMethodName = categoryMethodName;
    }

    /// <summary>Fully qualified CLR type name of the control.</summary>
    public string ControlTypeName { get; }

    /// <summary>The selective builder method name.</summary>
    public string BuilderMethodName { get; }

    /// <summary>The <see cref="ArcBuilder"/> extension method name.</summary>
    public string PackageMethodName { get; }

    /// <summary>Optional category builder method name.</summary>
    public string? CategoryMethodName { get; }
}
