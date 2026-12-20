namespace Tryit;

/// <summary>
/// Selects a strongly typed resource class for generating bindable localization resources.
/// </summary>
/// <remarks>
/// Apply this attribute to the consuming assembly for each resource class. The generator creates a bindable
/// resource class and an enum containing one member for each accessible resource property. Each generated
/// type must have a distinct name within its namespace; use a different namespace or type prefix when needed.
/// The resource class must expose an accessible static <see cref="System.Globalization.CultureInfo"/>
/// property named <c>Culture</c> with a getter and setter.
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public class LocationResourcesAttribute : Attribute
{
    /// <summary>Initializes the resource type and optional generated type names.</summary>
    /// <param name="resourceType">The accessible, non-generic, top-level strongly typed resource class.</param>
    /// <param name="generatedNamespace">
    /// The namespace for the generated types. If null, empty, or whitespace, the resource type's namespace is used;
    /// if the resource type is in the global namespace, the generated types are also in the global namespace.
    /// A nonblank value must be a valid dot-separated C# namespace name.
    /// </param>
    /// <param name="typeHeader">
    /// An optional prefix prepended to both generated type names, <c>LocationResources</c> and
    /// <c>LocationResourceItems</c>. The resulting names must be valid C# identifiers.
    /// </param>
    public LocationResourcesAttribute(Type resourceType, string? generatedNamespace = null, string? typeHeader = null)
    {
        ResourceType = resourceType;
        GeneratedNamespace = generatedNamespace;
        TypeHeader = typeHeader;
    }

    /// <summary>Gets the strongly typed resource class used as the source for generated members.</summary>
    public Type ResourceType { get; }

    /// <summary>Gets the optional namespace for generated types; blank values use the resource type's namespace.</summary>
    public string? GeneratedNamespace { get; }

    /// <summary>Gets the optional prefix prepended to the generated class and enum names.</summary>
    public string? TypeHeader { get; }
}
