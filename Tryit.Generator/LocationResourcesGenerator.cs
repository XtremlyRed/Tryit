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

    private sealed class GeneratedResource
    {
        public GeneratedResource(Location? location, string[] namespaceParts, string className, string enumName, string source)
        {
            Location = location;
            NamespaceParts = namespaceParts;
            ClassName = className;
            EnumName = enumName;
            Source = source;
        }

        public Location? Location { get; }
        public string[] NamespaceParts { get; }
        public string ClassName { get; }
        public string EnumName { get; }
        public string Source { get; }
    }

    private static void Generate(SourceProductionContext context, Compilation compilation)
    {
        var candidates = new System.Collections.Generic.List<GeneratedResource>();
        foreach (var attribute in compilation.Assembly.GetAttributes().Where(a =>
            a.AttributeClass?.ToDisplayString() == "Tryit.LocationResourcesAttribute"))
        {
            var candidate = CreateResource(context, compilation, attribute);
            if (candidate is not null) candidates.Add(candidate);
        }

        var conflicts = new bool[candidates.Count];
        for (var i = 0; i < candidates.Count; i++)
        {
            for (var j = i + 1; j < candidates.Count; j++)
            {
                if (NamesConflict(candidates[i], candidates[j]) || NamesConflict(candidates[j], candidates[i]))
                    conflicts[i] = conflicts[j] = true;
            }
        }

        for (var i = 0; i < candidates.Count; i++)
        {
            if (conflicts[i])
                Report(context, candidates[i].Location, "generated type names or namespaces conflict with another LocationResources attribute");
            else
                context.AddSource("LocationResources_" + i + ".g.cs", SourceText.From(candidates[i].Source, Encoding.UTF8));
        }
    }

    private static bool NamesConflict(GeneratedResource first, GeneratedResource second)
    {
        if (first.NamespaceParts.Length > second.NamespaceParts.Length ||
            !first.NamespaceParts.SequenceEqual(second.NamespaceParts.Take(first.NamespaceParts.Length), System.StringComparer.Ordinal))
            return false;
        if (first.NamespaceParts.Length == second.NamespaceParts.Length)
            return first.ClassName == second.ClassName || first.ClassName == second.EnumName ||
                first.EnumName == second.ClassName || first.EnumName == second.EnumName;
        var segment = second.NamespaceParts[first.NamespaceParts.Length];
        return first.ClassName == segment || first.EnumName == segment;
    }

    private static GeneratedResource? CreateResource(SourceProductionContext context, Compilation compilation, AttributeData attribute)
    {
        var location = attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation();
        if (attribute.ConstructorArguments.Length == 0 ||
            attribute.ConstructorArguments[0].Value is not INamedTypeSymbol resource || resource.TypeKind == TypeKind.Error)
        {
            Report(context, location, "specify a valid resource type");
            return null;
        }

        if (resource.IsGenericType || resource.ContainingType is not null ||
            !compilation.IsSymbolAccessibleWithin(resource, compilation.Assembly))
        {
            Report(context, location, "the resource type must be an accessible, non-generic top-level type");
            return null;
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
            return null;
        }

        var configuredNamespace = attribute.ConstructorArguments.Length > 1 ? attribute.ConstructorArguments[1].Value as string : null;
        var typeHeader = attribute.ConstructorArguments.Length > 2 ? attribute.ConstructorArguments[2].Value as string : null;
        var className = (typeHeader ?? "") + "LocationResources";
        var enumName = (typeHeader ?? "") + "LocationResourceItems";
        if (!SyntaxFacts.IsValidIdentifier(className) || !SyntaxFacts.IsValidIdentifier(enumName))
        {
            Report(context, location, "the type header must produce valid C# type identifiers");
            return null;
        }

        var namespaceParts = new System.Collections.Generic.List<string>();
        if (string.IsNullOrWhiteSpace(configuredNamespace))
        {
            var parts = new System.Collections.Generic.Stack<string>();
            for (var current = resource.ContainingNamespace; !current.IsGlobalNamespace; current = current.ContainingNamespace)
                parts.Push(current.Name);
            namespaceParts.AddRange(parts);
        }
        else
        {
            foreach (var part in configuredNamespace!.Trim().Split('.'))
            {
                var token = SyntaxFactory.ParseToken(part);
                if (!token.IsKind(SyntaxKind.IdentifierToken) || token.ContainsDiagnostics || token.ToFullString() != part)
                {
                    Report(context, location, "the generated namespace must be a valid dot-separated C# namespace name");
                    return null;
                }
                namespaceParts.Add(token.ValueText);
            }
        }

        INamespaceSymbol? targetNamespace = compilation.GlobalNamespace;
        foreach (var part in namespaceParts)
        {
            if (targetNamespace is not null && targetNamespace.GetTypeMembers(part).Length != 0)
            {
                Report(context, location, "the generated namespace conflicts with an existing type");
                return null;
            }
            targetNamespace = targetNamespace?.GetNamespaceMembers().FirstOrDefault(n => n.Name == part);
        }
        if (targetNamespace is not null &&
            (targetNamespace.GetMembers(className).Any() || targetNamespace.GetMembers(enumName).Any()))
        {
            Report(context, location, "generated type names conflict with existing members in the generated namespace");
            return null;
        }
        var generatedNamespace = string.Join(".", namespaceParts.Select(EscapeIdentifier));

        var properties = resource.GetMembers().OfType<IPropertySymbol>().Where(p =>
            p.IsStatic && !p.IsIndexer && p.GetMethod is not null &&
            p.Name != "Culture" && p.Name != "ResourceManager" &&
            compilation.IsSymbolAccessibleWithin(p.GetMethod, compilation.Assembly)).ToImmutableArray();
        foreach (var property in properties)
        {
            if ((!SyntaxFacts.IsValidIdentifier(property.Name) && SyntaxFacts.GetKeywordKind(property.Name) == SyntaxKind.None &&
                SyntaxFacts.GetContextualKeywordKind(property.Name) == SyntaxKind.None) ||
                property.Name == className || property.Name == enumName ||
                property.Name is "Instance" or "Culture" or "PropertyChanged" or "Refresh" or "GetString" or "Item" or "value__")
            {
                Report(context, location, "resource property '" + property.Name + "' cannot be represented without a generated member conflict");
                return null;
            }
            if (!IsPublicType(property.Type))
            {
                Report(context, location, "resource property '" + property.Name + "' must have a publicly accessible type");
                return null;
            }
        }

        try
        {
            return new GeneratedResource(location, namespaceParts.ToArray(), className, enumName,
                Render(compilation, resource, properties, generatedNamespace, className, enumName));
        }
        catch (System.Xml.XmlException exception)
        {
            Report(context, location, "invalid resource XML documentation: " + exception.Message);
            return null;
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

    private static string Render(Compilation compilation, INamedTypeSymbol resource, ImmutableArray<IPropertySymbol> properties,
        string generatedNamespace, string className, string enumName)
    {
        var result = new StringBuilder("// <auto-generated/>\n#nullable enable\n\n");
        var hasNamespace = generatedNamespace.Length != 0;
        var indent = hasNamespace ? "    " : "";
        var member = indent + "    ";
        var body = member + "    ";
        var typeName = resource.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var generatedCode = "[global::System.CodeDom.Compiler.GeneratedCodeAttribute(\"Tryit.Generator.LocationResourcesGenerator\", \"" +
            typeof(LocationResourcesGenerator).Assembly.GetName().Version!.ToString() + "\")]\n";

        if (hasNamespace)
            result.Append("namespace ").Append(generatedNamespace).Append("\n{\n");

        result.Append(indent).Append(generatedCode)
            .Append(indent).Append("public enum ").Append(enumName).Append('\n')
            .Append(indent).Append("{\n");
        foreach (var property in properties)
        {
            AppendDocumentation(result, compilation, property, member);
            result.Append(member).Append(EscapeIdentifier(property.Name)).Append(",\n");
        }
        result.Append(indent).Append("}\n\n")
            .Append(indent).Append(generatedCode)
            .Append(indent).Append("public sealed class ").Append(className).Append(" : global::System.ComponentModel.INotifyPropertyChanged\n")
            .Append(indent).Append("{\n")
            .Append(member).Append("private ").Append(className).Append("()\n")
            .Append(member).Append("{\n")
            .Append(member).Append("}\n\n")
            .Append(member).Append(generatedCode)
            .Append(member).Append("public static ").Append(className).Append(" Instance { get; } = new ").Append(className).Append("();\n\n")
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
            .Append(member).Append("public static string? GetString(").Append(enumName).Append(" item)\n")
            .Append(member).Append("{\n")
            .Append(body).Append("return item switch\n")
            .Append(body).Append("{\n");
        foreach (var property in properties)
        {
            var name = EscapeIdentifier(property.Name);
            result.Append(body).Append("    ").Append(enumName).Append('.').Append(name).Append(" => ");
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
