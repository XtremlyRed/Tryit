using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Tryit.Generator;

[Generator(LanguageNames.CSharp)]
public sealed class BindingCommandGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor InvalidCommand = new(
        "TRYIT001", "Cannot generate binding command", "Cannot generate command for '{0}': {1}",
        "Tryit.Generator", DiagnosticSeverity.Error, true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var methods = context.SyntaxProvider.ForAttributeWithMetadataName(
            "Tryit.BindingCommandAttribute",
            static (node, _) => node is MethodDeclarationSyntax,
            static (ctx, _) => (IMethodSymbol)ctx.TargetSymbol);

        context.RegisterSourceOutput(methods.Collect(), Generate);
    }

    private static void Generate(SourceProductionContext context, ImmutableArray<IMethodSymbol> methods)
    {
        var names = new Dictionary<INamedTypeSymbol, HashSet<string>>(SymbolEqualityComparer.Default);
        var index = 0;
        foreach (var method in methods.Distinct(SymbolEqualityComparer.Default).OfType<IMethodSymbol>())
        {
            var attribute = method.GetAttributes().First(a => a.AttributeClass?.ToDisplayString() == "Tryit.BindingCommandAttribute");
            var property = attribute.ConstructorArguments.Length > 0 ? attribute.ConstructorArguments[0].Value as string : null;
            var predicate = attribute.ConstructorArguments.Length > 1 ? attribute.ConstructorArguments[1].Value as string : null;
            if (property is null && attribute.ConstructorArguments.Length == 0)
            {
                var name = method.Name;
                if (name.EndsWith("Async", System.StringComparison.Ordinal)) name = name.Substring(0, name.Length - 5);
                property = name.EndsWith("Command", System.StringComparison.Ordinal) ? name : name + "Command";
            }

            var error = Validate(method, property, predicate);
            if (error is null)
            {
                if (!names.TryGetValue(method.ContainingType, out var used))
                    names.Add(method.ContainingType, used = new HashSet<string>(System.StringComparer.Ordinal));
                var field = "__bindingCommand_" + property;
                if (used.Contains(property!) || used.Contains(field) || method.ContainingType.GetMembers(property!).Length != 0 || method.ContainingType.GetMembers(field).Length != 0)
                    error = "the generated property or backing field conflicts with another member";
                else
                {
                    used.Add(property!);
                    used.Add(field);
                }
            }

            if (error is not null)
            {
                context.ReportDiagnostic(Diagnostic.Create(InvalidCommand, method.Locations.FirstOrDefault(), method.Name, error));
                continue;
            }
            context.AddSource("BindingCommand_" + index++ + ".g.cs", SourceText.From(Render(method, property!, predicate), Encoding.UTF8));
        }
    }

    private static string? Validate(IMethodSymbol method, string? property, string? predicate)
    {
        if (property is null || !SyntaxFacts.IsValidIdentifier(property)) return "the command name must be a valid C# identifier";
        if (method.ContainingType.TypeKind != TypeKind.Class)
            return "the command must be declared in a class";
        if (method.IsStatic || method.IsGenericMethod || method.IsAbstract || method.MethodKind != MethodKind.Ordinary || method.ReturnsByRef || method.ReturnsByRefReadonly)
            return "the method must be a non-static, non-generic instance method with an implementation and a by-value return";
        if (method.Parameters.Length > 1 || method.Parameters.Any(p => p.RefKind != RefKind.None || p.Type.IsRefLikeType || p.Type.TypeKind == TypeKind.Pointer || p.Type.TypeKind == TypeKind.FunctionPointer))
            return "the method must have zero or one by-value, non-ref-like parameter";
        if (method.ReturnsVoid && method.IsAsync) return "async void methods are not supported; return Task or ValueTask";
        if (!method.ReturnsVoid && !IsAwaitableReturn(method.ReturnType)) return "the method must return void, Task, ValueTask, Task<T>, or ValueTask<T>";
        for (var type = method.ContainingType; type is not null; type = type.ContainingType)
        {
            if (type.DeclaringSyntaxReferences.Length == 0 || type.DeclaringSyntaxReferences.Any(r =>
                r.GetSyntax() is not TypeDeclarationSyntax declaration ||
                !declaration.Modifiers.Any(SyntaxKind.PartialKeyword) || declaration.Modifiers.Any(SyntaxKind.FileKeyword)))
                return "the containing type and all enclosing types must be non-file-local partial types";
        }
        if (predicate is not null)
        {
            if (!SyntaxFacts.IsValidIdentifier(predicate)) return "the CanExecute method name must be a valid C# identifier";
            var matches = method.ContainingType.GetMembers(predicate).OfType<IMethodSymbol>().Where(m =>
                !m.IsStatic && !m.IsGenericMethod && m.ReturnType.SpecialType == SpecialType.System_Boolean &&
                m.Parameters.Length == method.Parameters.Length && m.Parameters.All(p => p.RefKind == RefKind.None) &&
                (m.Parameters.Length == 0 || SymbolEqualityComparer.Default.Equals(m.Parameters[0].Type, method.Parameters[0].Type))).ToArray();
            if (matches.Length != 1) return "the CanExecute method must be an instance method returning bool with the same parameters";
        }
        return null;
    }

    private static bool IsAwaitableReturn(ITypeSymbol type) =>
        type is INamedTypeSymbol named && named.ContainingNamespace.ToDisplayString() == "System.Threading.Tasks" &&
        (named.Name == "Task" || named.Name == "ValueTask") && named.Arity <= 1;

    private static string Escape(string identifier) =>
        SyntaxFacts.GetKeywordKind(identifier) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(identifier) != SyntaxKind.None
            ? "@" + identifier
            : identifier;

    private static string Render(IMethodSymbol method, string property, string? predicate)
    {
        var result = new StringBuilder("// <auto-generated/>\n#nullable enable\n\n");
        var ns = method.ContainingNamespace;
        var indent = "";
        if (!ns.IsGlobalNamespace)
        {
            result.Append("namespace ").Append(ns.ToDisplayString()).Append("\n{\n");
            indent = "    ";
        }
        var types = new Stack<INamedTypeSymbol>();
        for (var type = method.ContainingType; type is not null; type = type.ContainingType) types.Push(type);
        foreach (var type in types)
        {
            var kind = type.IsRecord ? (type.TypeKind == TypeKind.Struct ? "record struct" : "record class") :
                type.TypeKind == TypeKind.Struct ? "struct" : type.TypeKind == TypeKind.Interface ? "interface" : "class";
            result.Append(indent).Append("partial ").Append(kind).Append(' ').Append(Escape(type.Name));
            if (type.TypeParameters.Length > 0)
                result.Append('<').Append(string.Join(", ", type.TypeParameters.Select(p =>
                    (p.Variance == VarianceKind.In ? "in " : p.Variance == VarianceKind.Out ? "out " : "") + Escape(p.Name)))).Append('>');
            result.Append('\n').Append(indent).Append("{\n");
            indent += "    ";
        }
        var async = !method.ReturnsVoid;
        var generic = method.Parameters.Length == 1;
        var parameterType = generic
            ? "<" + method.Parameters[0].Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + ">"
            : "";
        var commandInterface = "global::Tryit.IBindingCommand" + (async ? "Async" : "") + parameterType;
        var commandImplementation = "global::Tryit.BindingCommand" + (async ? "Async" : "") + parameterType;
        var field = "__bindingCommand_" + property;
        var execute = "this." + Escape(method.Name);
        var generatedCode = "[global::System.CodeDom.Compiler.GeneratedCodeAttribute(\"Tryit.Generator.BindingCommandGenerator\", \"" +
            typeof(BindingCommandGenerator).Assembly.GetName().Version!.ToString() + "\")]\n";
        result.Append(indent).Append(generatedCode)
            .Append(indent).Append("[global::System.Diagnostics.DebuggerBrowsableAttribute(global::System.Diagnostics.DebuggerBrowsableState.Never)]\n")
            .Append(indent).Append("[global::System.ComponentModel.EditorBrowsableAttribute(global::System.ComponentModel.EditorBrowsableState.Never)]\n")
            .Append(indent).Append("private ").Append(commandInterface).Append("? ").Append(Escape(field)).Append(";\n\n")
            .Append(indent).Append(generatedCode)
            .Append(indent).Append("public ").Append(commandInterface).Append(' ').Append(Escape(property)).Append(" => ")
            .Append(Escape(field)).Append(" ??= new ").Append(commandImplementation).Append('(');
        if (async)
        {
            result.Append('\n').Append(indent).Append("    ").Append(generic ? "async __parameter =>\n" : "async () =>\n")
                .Append(indent).Append("    {\n")
                .Append(indent).Append("        await ").Append(execute).Append(generic ? "(__parameter);\n" : "();\n")
                .Append(indent).Append("    }");
            if (predicate is not null) result.Append(",\n").Append(indent).Append("    this.").Append(Escape(predicate));
        }
        else
        {
            result.Append(execute);
            if (predicate is not null) result.Append(", this.").Append(Escape(predicate));
        }
        result.Append(");\n");
        foreach (var _ in types)
        {
            indent = indent.Substring(0, indent.Length - 4);
            result.Append(indent).Append("}\n");
        }
        if (!ns.IsGlobalNamespace) result.Append("}\n");
        return result.ToString();
    }
}
