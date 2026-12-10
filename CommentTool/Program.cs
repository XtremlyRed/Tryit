using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

string root = @"G:\Github\Tryit\Tryit.Wpf";
int added = 0;
int filesChanged = 0;

foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
{
    if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;

    string text = File.ReadAllText(file);
    SyntaxTree tree = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Preview), file);
    SyntaxNode rootNode = await tree.GetRootAsync();

    var changes = new List<(int Position, string Comment)>();
    foreach (SyntaxNode node in rootNode.DescendantNodes())
    {
        string name;
        string comment;

        if (node is FieldDeclarationSyntax field)
        {
            name = string.Join(" and ", field.Declaration.Variables.Select(v => v.Identifier.ValueText));
            comment = FieldComment(name, field.Modifiers);
        }
        else if (node is PropertyDeclarationSyntax property)
        {
            name = property.Identifier.ValueText;
            comment = PropertyComment(name, property.AccessorList?.Accessors ?? default);
        }
        else if (node is MethodDeclarationSyntax method)
        {
            name = method.Identifier.ValueText;
            comment = MethodComment(name, method.TypeParameterList, method.ParameterList, method.ReturnType);
        }
        else if (node is ConstructorDeclarationSyntax constructor)
        {
            name = constructor.Identifier.ValueText;
            comment = ConstructorComment(name, constructor.ParameterList);
        }
        else if (node is EventDeclarationSyntax eventDeclaration)
        {
            name = eventDeclaration.Identifier.ValueText;
            comment = EventComment(name);
        }
        else if (node is EventFieldDeclarationSyntax eventField)
        {
            name = string.Join(" and ", eventField.Declaration.Variables.Select(v => v.Identifier.ValueText));
            comment = EventComment(name);
        }
        else if (node is DelegateDeclarationSyntax delegateDeclaration)
        {
            name = delegateDeclaration.Identifier.ValueText;
            comment = MethodComment(name, delegateDeclaration.TypeParameterList, delegateDeclaration.ParameterList, delegateDeclaration.ReturnType);
        }
        else
        {
            continue;
        }

        string leading = node.GetLeadingTrivia().ToFullString();
        if (leading.Contains("///", StringComparison.Ordinal) || leading.Contains("<summary>", StringComparison.Ordinal)) continue;

        int lineStart = text.LastIndexOf('\n', node.SpanStart) + 1;
        if (lineStart < 0) lineStart = 0;
        int lineEnd = text.IndexOf('\n', lineStart);
        if (lineEnd < 0) lineEnd = text.Length;
        string line = text.Substring(lineStart, lineEnd - lineStart);
        string indent = line.Length - line.TrimStart().Length > 0
            ? line.Substring(0, line.Length - line.TrimStart().Length)
            : string.Empty;
        string newLine = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        changes.Add((lineStart, indent + comment.Replace("\n", newLine + indent)));
    }

    if (changes.Count == 0) continue;

    foreach (var change in changes.OrderByDescending(c => c.Position))
    {
        text = text.Insert(change.Position, change.Comment);
    }

    File.WriteAllText(file, text);
    added += changes.Count;
    filesChanged++;
}

Console.WriteLine($"Added {added} XML documentation blocks across {filesChanged} files.");

static string FieldComment(string name, SyntaxTokenList modifiers)
{
    string scope = modifiers.Any(SyntaxKind.StaticKeyword) ? " A static field that " : " The field that ";
    return "/// <summary>\n/// " + scope.TrimStart() + "stores the " + SplitName(name) + " value.\n/// </summary>\n";
}

static string PropertyComment(string name, SyntaxList<AccessorDeclarationSyntax> accessors)
{
    bool hasGet = accessors.Any(a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
    bool hasSet = accessors.Any(a => a.IsKind(SyntaxKind.SetAccessorDeclaration));
    string summary = hasGet && hasSet
        ? "Gets or sets "
        : hasGet
            ? "Gets "
            : "Sets ";
    return "/// <summary>\n/// " + summary + "the " + SplitName(name) + " value.\n/// </summary>\n";
}

static string MethodComment(string name, TypeParameterListSyntax? typeParameters, ParameterListSyntax parameters, TypeSyntax returnType)
{
    string displayName = SplitName(name);
    var lines = new List<string>
    {
        "/// <summary>",
        "/// Executes the " + displayName + " operation.",
        "/// </summary>"
    };

    if (typeParameters != null)
    {
        foreach (TypeParameterSyntax typeParameter in typeParameters.Parameters)
        {
            lines.Add("/// <typeparam name=\"" + typeParameter.Identifier.ValueText + "\">The type used by the " + displayName + " operation.</typeparam>");
        }
    }

    foreach (ParameterSyntax parameter in parameters.Parameters)
    {
        string paramName = parameter.Identifier.ValueText;
        lines.Add("/// <param name=\"" + paramName + "\">The " + SplitName(paramName) + " value supplied to the operation.</param>");
    }

    if (!returnType.ToString().Equals("void", StringComparison.Ordinal))
    {
        lines.Add("/// <returns>The result produced by the " + displayName + " operation.</returns>");
    }

    return string.Join("\n", lines) + "\n";
}

static string ConstructorComment(string name, ParameterListSyntax parameters)
{
    var lines = new List<string>
    {
        "/// <summary>",
        "/// Initializes a new instance of the " + name + " class.",
        "/// </summary>"
    };
    foreach (ParameterSyntax parameter in parameters.Parameters)
    {
        string paramName = parameter.Identifier.ValueText;
        lines.Add("/// <param name=\"" + paramName + "\">The " + SplitName(paramName) + " value used during initialization.</param>");
    }
    return string.Join("\n", lines) + "\n";
}

static string EventComment(string name)
{
    return "/// <summary>\n/// Occurs when the " + SplitName(name) + " condition is raised.\n/// </summary>\n";
}

static string SplitName(string name)
{
    if (string.IsNullOrWhiteSpace(name)) return "member";
    return System.Text.RegularExpressions.Regex.Replace(name, "([a-z0-9])([A-Z])", "$1 $2").ToLowerInvariant();
}
