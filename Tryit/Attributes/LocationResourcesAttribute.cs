namespace Tryit;

[AttributeUsage(AttributeTargets.Assembly)]
public class LocationResourcesAttribute : Attribute
{
    public LocationResourcesAttribute(Type resourceType, string? generatedNamespace = null, string? typeHeader = null)
    {
        ResourceType = resourceType;
        GeneratedNamespace = generatedNamespace;
        TypeHeader = typeHeader;
    }

    public Type ResourceType { get; }
    public string? GeneratedNamespace { get; }
    public string? TypeHeader { get; }
}
