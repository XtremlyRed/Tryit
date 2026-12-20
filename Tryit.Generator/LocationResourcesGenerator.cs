using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Tryit.Generator;

[Generator(LanguageNames.CSharp)]
public sealed class LocationResourcesGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor InvalidResource = new(
        "TRYIT002", "Cannot generate location resources", "Cannot generate location resources: {0}",
        "Tryit.Generator", DiagnosticSeverity.Error, true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var assembly = context.CompilationProvider.Select(static (compilation, _) => compilation);
        context.RegisterSourceOutput(assembly, Generate);
    }

    private static void Generate(SourceProductionContext context, Compilation compilation)
    {
        var attributes = compilation.Assembly.GetAttributes().Where(a =>
            a.AttributeClass?.ToDisplayString() == "Tryit.LocationResourcesAttribute").ToArray();
        if (attributes.Length == 0) return;

        var attribute = attributes[0];
        var location = attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation();
        if (attributes.Length != 1 || attribute.ConstructorArguments.Length != 1 ||
            attribute.ConstructorArguments[0].Value is not INamedTypeSymbol resource || resource.TypeKind == TypeKind.Error)
        {
            Report(context, location, "specify exactly one valid resource type");
            return;
        }

        if (resource.IsGenericType || resource.ContainingType is not null ||
            !compilation.IsSymbolAccessibleWithin(resource, compilation.Assembly))
        {
            Report(context, location, "the resource type must be an accessible, non-generic top-level type");
            return;
        }

        var cultureInfo = compilation.GetTypeByMetadataName("System.Globalization.CultureInfo");
        var culture = resource.GetMembers("Culture").OfType<IPropertySymbol>().SingleOrDefault(p =>
            p.IsStatic && SymbolEqualityComparer.Default.Equals(p.Type, cultureInfo) &&
            p.GetMethod is not null && p.SetMethod is not null &&
            compilation.IsSymbolAccessibleWithin(p.GetMethod, compilation.Assembly) &&
            compilation.IsSymbolAccessibleWithin(p.SetMethod, compilation.Assembly));
        if (culture is null)
        {
            Report(context, location, "the resource type must have an accessible static Culture property with a getter and setter");
            return;
        }

        var namespaceSymbol = resource.ContainingNamespace;
        var namespaceParts = new System.Collections.Generic.Stack<string>();
        for (var current = namespaceSymbol; !current.IsGlobalNamespace; current = current.ContainingNamespace)
            namespaceParts.Push(current.Name);
        INamespaceSymbol? localNamespace = compilation.Assembly.GlobalNamespace;
        foreach (var part in namespaceParts)
        {
            localNamespace = localNamespace?.GetNamespaceMembers().FirstOrDefault(n => n.Name == part);
        }
        if (namespaceSymbol.GetTypeMembers("LocationResources").Length != 0 ||
            namespaceSymbol.GetTypeMembers("LocationResourceItems").Length != 0 ||
            localNamespace?.GetTypeMembers("LocationResources").Length > 0 ||
            localNamespace?.GetTypeMembers("LocationResourceItems").Length > 0)
        {
            Report(context, location, "LocationResources or LocationResourceItems already exists in the resource namespace");
            return;
        }

        var properties = resource.GetMembers().OfType<IPropertySymbol>().Where(p =>
            p.IsStatic && !p.IsIndexer && p.GetMethod is not null &&
            p.Name != "Culture" && p.Name != "ResourceManager" &&
            compilation.IsSymbolAccessibleWithin(p.GetMethod, compilation.Assembly)).ToImmutableArray();
        foreach (var property in properties)
        {
            if ((!SyntaxFacts.IsValidIdentifier(property.Name) && SyntaxFacts.GetKeywordKind(property.Name) == SyntaxKind.None &&
                SyntaxFacts.GetContextualKeywordKind(property.Name) == SyntaxKind.None) ||
                property.Name is "LocationResources" or "LocationResourceItems" or "Instance" or "Culture" or "PropertyChanged" or "Refresh" or "GetString" or "Item" or "value__")
            {
                Report(context, location, "resource property '" + property.Name + "' cannot be represented without a generated member conflict");
                return;
            }
            if (!IsPublicType(property.Type))
            {
                Report(context, location, "resource property '" + property.Name + "' must have a publicly accessible type");
                return;
            }
        }

        try
        {
            context.AddSource("LocationResources.g.cs", SourceText.From(Render(compilation, resource, properties), Encoding.UTF8));
        }
        catch (System.Xml.XmlException exception)
        {
            Report(context, location, "invalid resource XML documentation: " + exception.Message);
        }
    }

    private static bool IsPublicType(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array) return IsPublicType(array.ElementType);
        if (type is not INamedTypeSymbol named || named.IsRefLikeType) return false;
        for (var current = named; current is not null; current = current.ContainingType)
        {
            if (current.DeclaredAccessibility != Accessibility.Public || current.TypeArguments.Any(t => !IsPublicType(t))) return false;
        }
        return true;
    }

    private static void Report(SourceProductionContext context, Location? location, string message) =>
        context.ReportDiagnostic(Diagnostic.Create(InvalidResource, location, message));

    private static string EscapeIdentifier(string name) =>
        SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(name) != SyntaxKind.None
            ? "@" + name
            : name;

    private static void AppendDocumentation(StringBuilder result, Compilation compilation, IPropertySymbol property, string indent)
    {
        var xml = property.GetDocumentationCommentXml();
        if (string.IsNullOrWhiteSpace(xml)) return;

        var documentation = XElement.Parse(xml, LoadOptions.PreserveWhitespace);
        foreach (var attribute in documentation.Descendants().Attributes("cref"))
        {
            var symbol = DocumentationCommentId.GetFirstSymbolForReferenceId(attribute.Value, compilation) ??
                DocumentationCommentId.GetFirstSymbolForDeclarationId(attribute.Value, compilation);
            if (symbol is not null)
                attribute.Value = symbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
        }
        foreach (var node in documentation.Nodes())
        {
            if (node is XText text && string.IsNullOrWhiteSpace(text.Value)) continue;
            var lines = node.ToString(SaveOptions.DisableFormatting).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var continuationIndent = lines.Skip(1).Where(line => !string.IsNullOrWhiteSpace(line))
                .Select(line => line.Length - line.TrimStart(' ', '\t').Length).DefaultIfEmpty(0).Min();
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (i > 0)
                    line = string.IsNullOrWhiteSpace(line) ? "" : line.Substring(continuationIndent);
                result.Append(indent).Append("///");
                if (line.Length > 0) result.Append(' ').Append(line);
                result.Append('\n');
            }
        }
    }

    private static string Render(Compilation compilation, INamedTypeSymbol resource, ImmutableArray<IPropertySymbol> properties)
    {
        var result = new StringBuilder("// <auto-generated/>\n#nullable enable\n\n");
        var hasNamespace = !resource.ContainingNamespace.IsGlobalNamespace;
        var indent = hasNamespace ? "    " : "";
        var member = indent + "    ";
        var body = member + "    ";
        var typeName = resource.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var generatedCode = "[global::System.CodeDom.Compiler.GeneratedCodeAttribute(\"Tryit.Generator.LocationResourcesGenerator\", \"" +
            typeof(LocationResourcesGenerator).Assembly.GetName().Version!.ToString() + "\")]\n";

        if (hasNamespace)
            result.Append("namespace ").Append(resource.ContainingNamespace.ToDisplayString()).Append("\n{\n");

        result.Append(indent).Append(generatedCode)
            .Append(indent).Append("public enum LocationResourceItems\n")
            .Append(indent).Append("{\n");
        foreach (var property in properties)
        {
            AppendDocumentation(result, compilation, property, member);
            result.Append(member).Append(EscapeIdentifier(property.Name)).Append(",\n");
        }
        result.Append(indent).Append("}\n\n")
            .Append(indent).Append(generatedCode)
            .Append(indent).Append("public sealed class LocationResources : global::System.ComponentModel.INotifyPropertyChanged\n")
            .Append(indent).Append("{\n")
            .Append(member).Append("private LocationResources()\n")
            .Append(member).Append("{\n")
            .Append(member).Append("}\n\n")
            .Append(member).Append(generatedCode)
            .Append(member).Append("public static LocationResources Instance { get; } = new LocationResources();\n\n")
            .Append(member).Append("public event global::System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;\n\n")
            .Append(member).Append(generatedCode)
            .Append(member).Append("public global::System.Globalization.CultureInfo? Culture => ").Append(typeName).Append(".Culture;\n\n")
            .Append(member).Append("public void Refresh(global::System.Globalization.CultureInfo? culture)\n")
            .Append(member).Append("{\n")
            .Append(body).Append(typeName).Append(".Culture = culture;\n\n")
            .Append(body).Append("PropertyChanged?.Invoke(this, new global::System.ComponentModel.PropertyChangedEventArgs(nameof(Culture)));\n");
        foreach (var property in properties)
            result.Append(body).Append("PropertyChanged?.Invoke(this, new global::System.ComponentModel.PropertyChangedEventArgs(nameof(")
                .Append(EscapeIdentifier(property.Name)).Append(")));\n");
        result.Append(member).Append("}\n\n")
            .Append(member).Append(generatedCode)
            .Append(member).Append("public static string? GetString(LocationResourceItems item)\n")
            .Append(member).Append("{\n")
            .Append(body).Append("return item switch\n")
            .Append(body).Append("{\n");
        foreach (var property in properties)
        {
            var name = EscapeIdentifier(property.Name);
            result.Append(body).Append("    LocationResourceItems.").Append(name).Append(" => ");
            if (property.Type.SpecialType == SpecialType.System_String)
                result.Append(typeName).Append('.').Append(name);
            else
                result.Append("throw new global::System.InvalidOperationException(\"The selected resource is not a string.\")");
            result.Append(",\n");
        }
        result.Append(body).Append("    _ => throw new global::System.ArgumentOutOfRangeException(nameof(item), item, \"Unknown resource item.\"),\n")
            .Append(body).Append("};\n")
            .Append(member).Append("}\n");
        var propertyTypeFormat = SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
            SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
        foreach (var property in properties)
        {
            var name = EscapeIdentifier(property.Name);
            result.Append('\n');
            AppendDocumentation(result, compilation, property, member);
            result.Append(member).Append(generatedCode)
                .Append(member).Append("public ").Append(property.Type.ToDisplayString(propertyTypeFormat))
                .Append(' ').Append(name).Append(" => ").Append(typeName).Append('.').Append(name).Append(";\n");
        }
        result.Append(indent).Append("}\n");
        if (hasNamespace) result.Append("}\n");
        return result.ToString();
    }
}
