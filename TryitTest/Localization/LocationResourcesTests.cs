using System.CodeDom.Compiler;
using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Tryit;
using Tryit.Wpf;
using Tryit.Wpf.Generator;

namespace TryitTest.Localization;

[TestClass]
public class LocationResourceTests
{
    [TestMethod]
    public void Resources_SwitchCultureAndNotifyBindings()
    {
        LocationResource resources = LocationResource.Instance;
        List<string?> changes = [];
        void handler(object? _, System.ComponentModel.PropertyChangedEventArgs e)
        {
            changes.Add(e.PropertyName);
        }

        CultureInfo? originalCulture = resources.Culture;
        CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;
        resources.PropertyChanged += handler;
        try
        {
            resources.Refresh(CultureInfo.InvariantCulture);
            Assert.AreEqual("Hello", resources.Greeting);
            Assert.AreEqual("Goodbye", resources.Farewell);
            Assert.AreEqual("Hello", LocationResource.GetString(LocationResourceKeys.Greeting));
            Assert.AreEqual("Goodbye", LocationResource.GetString(LocationResourceKeys.Farewell));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => LocationResource.GetString((LocationResourceKeys)(-1)));
            changes.Clear();

            CultureInfo french = CultureInfo.GetCultureInfo("fr-FR");
            List<string?> observedGreetings = [];
            void observeValues(object? _1, System.ComponentModel.PropertyChangedEventArgs _2)
            {
                observedGreetings.Add(resources.Greeting);
            }

            resources.PropertyChanged += observeValues;
            try
            {
                resources.Refresh(french);
            }
            finally
            {
                resources.PropertyChanged -= observeValues;
            }
            Assert.AreEqual(french, resources.Culture);
            Assert.AreEqual("Bonjour", resources.Greeting);
            Assert.AreEqual("Goodbye", resources.Farewell);
            Assert.AreEqual("Bonjour", LocationResource.GetString(LocationResourceKeys.Greeting));
            Assert.AreEqual("Goodbye", LocationResource.GetString(LocationResourceKeys.Farewell));
            CollectionAssert.AreEquivalent(new[] { "Culture", "Greeting", "Farewell" }, changes);
            CollectionAssert.AreEqual(new[] { "Bonjour", "Bonjour", "Bonjour" }, observedGreetings);
            changes.Clear();
            resources.Refresh(french);
            CollectionAssert.AreEquivalent(new[] { "Culture", "Greeting", "Farewell" }, changes);
            Assert.IsNull(typeof(LocationResource).GetMethod("Refresh", Type.EmptyTypes));
            CollectionAssert.AreEquivalent(new[] { "Greeting", "Farewell" }, Enum.GetNames<LocationResourceKeys>());

            resources.Refresh(CultureInfo.GetCultureInfo("es-ES"));
            Assert.AreEqual("Hello", resources.Greeting);
            Assert.AreEqual("Goodbye", resources.Farewell);
            Assert.AreEqual("Hello", LocationResource.GetString(LocationResourceKeys.Greeting));
            Assert.AreEqual("Goodbye", LocationResource.GetString(LocationResourceKeys.Farewell));

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
            resources.Refresh(null);
            Assert.IsNull(resources.Culture);
            Assert.AreEqual("Bonjour", resources.Greeting);
            Strings.Culture = CultureInfo.InvariantCulture;
            changes.Clear();
            resources.Refresh(resources.Culture);
            Assert.AreEqual("Hello", resources.Greeting);
            CollectionAssert.AreEquivalent(new[] { "Culture", "Greeting", "Farewell" }, changes);
        }
        finally
        {
            resources.PropertyChanged -= handler;
            resources.Refresh(originalCulture);
            CultureInfo.CurrentUICulture = originalUiCulture;
        }
    }

    [TestMethod]
    public void GeneratedTypes_ExposeGeneratorMetadata()
    {
        string expectedVersion = typeof(LocationResourcesGenerator).Assembly.GetName().Version!.ToString();
        foreach (Type? type in new[] { typeof(LocationResource), typeof(LocationResourceKeys) })
        {
            GeneratedCodeAttribute? attribute = type.GetCustomAttribute<GeneratedCodeAttribute>();
            Assert.IsNotNull(attribute);
            Assert.AreEqual("Tryit.Wpf.Generator.LocationResourcesGenerator", attribute.Tool);
            Assert.AreEqual(expectedVersion, attribute.Version);
        }
    }

    [TestMethod]
    public void GeneratedProperties_ExposeGeneratorMetadata()
    {
        string expectedVersion = typeof(LocationResourcesGenerator).Assembly.GetName().Version!.ToString();
        PropertyInfo[] properties = typeof(LocationResource).GetProperties(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        CollectionAssert.AreEquivalent(new[] { "Instance", "Culture", "Greeting", "Farewell" }, properties.Select(property => property.Name).ToArray());
        Assert.IsFalse(typeof(LocationResource).GetProperty("Culture")!.CanWrite);
        foreach (PropertyInfo property in properties)
        {
            GeneratedCodeAttribute? attribute = property.GetCustomAttribute<GeneratedCodeAttribute>();
            Assert.IsNotNull(attribute, $"Missing GeneratedCodeAttribute on {property.Name}.");
            Assert.AreEqual("Tryit.Wpf.Generator.LocationResourcesGenerator", attribute.Tool);
            Assert.AreEqual(expectedVersion, attribute.Version);
        }
    }

    [TestMethod]
    public void InvalidResourceType_ReportsDiagnostic()
    {
        const string source = "[assembly: Tryit.Wpf.LocationResource(typeof(Invalid))] public class Invalid { public static string Text => \"x\"; }";
        IEnumerable<PortableExecutableReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourceAttribute).Assembly.Location) });
        CSharpCompilation compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new LocationResourcesGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out ImmutableArray<Diagnostic> diagnostics);
        Assert.AreEqual(1, diagnostics.Count(d => d.Id == "TRYIT002"));
        StringAssert.Contains(diagnostics.Single(d => d.Id == "TRYIT002").GetMessage(), "Culture");
    }

    [TestMethod]
    public void Generator_HandlesKeywordsAndPreservesResourceTypes()
    {
        const string source = """
            #nullable enable
            [assembly: Tryit.Wpf.LocationResource(typeof(Sample.Resources))]
            namespace Sample {
                internal static class Resources {
                    internal static System.Globalization.CultureInfo? Culture { get; set; }
                    internal static string? @class => null;
                    internal static int Count => 1;
                }
            }
            """;
        IEnumerable<PortableExecutableReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourceAttribute).Assembly.Location) });
        CSharpCompilation compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new LocationResourcesGenerator().AsSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation? output, out ImmutableArray<Diagnostic> diagnostics);
        Assert.IsFalse(diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", diagnostics));
        Assert.IsFalse(output.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", output.GetDiagnostics()));
        INamedTypeSymbol? generated = output.GetTypeByMetadataName("Sample.LocationResource");
        Assert.IsNotNull(generated);
        Assert.AreEqual(NullableAnnotation.Annotated, ((IPropertySymbol)generated.GetMembers("class").Single()).Type.NullableAnnotation);
        Assert.AreEqual(SpecialType.System_Int32, ((IPropertySymbol)generated.GetMembers("Count").Single()).Type.SpecialType);
        INamedTypeSymbol? items = output.GetTypeByMetadataName("Sample.LocationResourceKeys");
        Assert.IsNotNull(items);
        Assert.IsNotNull(items.GetMembers("class").SingleOrDefault());
        Assert.IsNotNull(items.GetMembers("Count").SingleOrDefault());

        using MemoryStream stream = new();
        EmitResult emit = output.Emit(stream);
        Assert.IsTrue(emit.Success, string.Join("\n", emit.Diagnostics));
        Assembly assembly = Assembly.Load(stream.ToArray());
        Type generatedType = assembly.GetType("Sample.LocationResource")!;
        Type itemsType = assembly.GetType("Sample.LocationResourceKeys")!;
        MethodInfo getString = generatedType.GetMethod("GetString")!;
        GeneratedCodeAttribute? metadata = getString.GetCustomAttribute<GeneratedCodeAttribute>();
        Assert.IsNotNull(metadata);
        Assert.AreEqual("Tryit.Wpf.Generator.LocationResourcesGenerator", metadata.Tool);
        Assert.AreEqual(typeof(LocationResourcesGenerator).Assembly.GetName().Version!.ToString(), metadata.Version);
        Assert.IsNull(getString.Invoke(null, new[] { Enum.Parse(itemsType, "class") }));
        TargetInvocationException exception = Assert.ThrowsException<TargetInvocationException>(() => getString.Invoke(null, new[] { Enum.Parse(itemsType, "Count") }));
        Assert.IsInstanceOfType(exception.InnerException, typeof(InvalidOperationException));
    }

    [TestMethod]
    public void Generator_CopiesResourceDocumentationToPropertyAndEnum()
    {
        const string source = """
            using System;
            [assembly: Tryit.Wpf.LocationResource(typeof(Sample.Resources))]
            namespace Sample
            {
                internal static class Resources
                {
                    internal static System.Globalization.CultureInfo? Culture { get; set; }
                    /// <summary>
                    /// A &amp; B: <see cref="String"/>.
                    /// Second line.
                    /// </summary>
                    /// <remarks>First line.
                    /// Second line.</remarks>
                    /// <example>
                    /// <code>
                    /// if (true)
                    ///     Run();
                    /// </code>
                    /// </example>
                    internal static string Greeting => "Hello";
                    internal static string Undocumented => "World";
                }
            }
            """;
        IEnumerable<PortableExecutableReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourceAttribute).Assembly.Location) });
        CSharpParseOptions options = new(documentationMode: DocumentationMode.Diagnose);
        CSharpCompilation compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source, options) }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new[] { new LocationResourcesGenerator().AsSourceGenerator() }, parseOptions: options);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation? output, out ImmutableArray<Diagnostic> diagnostics);
        Assert.IsFalse(diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", diagnostics));
        SyntaxTree generatedTree = driver.GetRunResult().GeneratedTrees.Single();
        Diagnostic[] generatedWarnings = output.GetDiagnostics().Where(d => d.Location.SourceTree == generatedTree && d.Severity >= DiagnosticSeverity.Warning && d.Id != "CS1591").ToArray();
        Assert.AreEqual(0, generatedWarnings.Length, string.Join("\n", generatedWarnings.Select(d => d.ToString())));
        string generatedSource = generatedTree.GetText().ToString();
        string expectedComment = string.Join(
            "\n",
            new[]
            {
                "        /// <summary>",
                "        /// A &amp; B: <see cref=\"string\" />.",
                "        /// Second line.",
                "        /// </summary>",
                "        /// <remarks>First line.",
                "        /// Second line.</remarks>",
                "        /// <example>",
                "        /// <code>",
                "        /// if (true)",
                "        ///     Run();",
                "        /// </code>",
                "        /// </example>",
            }
        );
        Assert.AreEqual(2, generatedSource.Split(new[] { expectedComment }, StringSplitOptions.None).Length - 1, generatedSource);
        INamedTypeSymbol generatedType = output.GetTypeByMetadataName("Sample.LocationResource")!;
        INamedTypeSymbol enumType = output.GetTypeByMetadataName("Sample.LocationResourceKeys")!;
        foreach (INamedTypeSymbol? type in new[] { generatedType, enumType })
        {
            string? docs = type.GetMembers("Greeting").Single().GetDocumentationCommentXml();
            StringAssert.Contains(docs, "A &amp; B");
            StringAssert.Contains(docs, "cref=\"T:System.String\"");
            StringAssert.Contains(docs, "First line.");
            StringAssert.Contains(docs, "Second line.");
            Assert.AreEqual("", type.GetMembers("Undocumented").Single().GetDocumentationCommentXml());
        }
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Generator_FormatsGeneratedCode(bool hasNamespace)
    {
        string source = hasNamespace
            ? "[assembly: Tryit.Wpf.LocationResource(typeof(Sample.Resources))] namespace Sample { internal static class Resources { internal static System.Globalization.CultureInfo Culture { get; set; } internal static string @class => \"x\"; } }"
            : "[assembly: Tryit.Wpf.LocationResource(typeof(Resources))] internal static class Resources { internal static System.Globalization.CultureInfo Culture { get; set; } internal static string @class => \"x\"; }";
        IEnumerable<PortableExecutableReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourceAttribute).Assembly.Location) });
        CSharpCompilation compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new LocationResourcesGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation? output, out ImmutableArray<Diagnostic> diagnostics);
        Assert.IsFalse(diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", diagnostics));
        Assert.IsFalse(output.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", output.GetDiagnostics()));

        string generated = driver.GetRunResult().Results.Single().GeneratedSources.Single().SourceText.ToString();
        string indent = hasNamespace ? "    " : "";
        string typeName = hasNamespace ? "global::Sample.Resources" : "global::Resources";
        string version = typeof(LocationResourcesGenerator).Assembly.GetName().Version!.ToString();
        string generatedCode = indent + "[global::System.CodeDom.Compiler.GeneratedCodeAttribute(\"Tryit.Wpf.Generator.LocationResourcesGenerator\", \"" + version + "\")]";
        string?[] expected = new[]
        {
            "// <auto-generated/>",
            "#nullable enable",
            "",
            hasNamespace ? "namespace Sample\n{" : null,
            generatedCode,
            indent + "public enum LocationResourceKeys",
            indent + "{",
            indent + "    @class,",
            indent + "}",
            "",
            generatedCode,
            indent + "public sealed class LocationResource : global::System.ComponentModel.INotifyPropertyChanged",
            indent + "{",
            indent + "    private static class __PropertyChangedEventArgs",
            indent + "    {",
            indent + "        public static global::System.ComponentModel.PropertyChangedEventArgs Culture { get; } = new global::System.ComponentModel.PropertyChangedEventArgs(nameof(LocationResource.Culture));",
            indent + "        public static global::System.ComponentModel.PropertyChangedEventArgs @class { get; } = new global::System.ComponentModel.PropertyChangedEventArgs(nameof(LocationResource.@class));",
            indent + "    }",
            "",
            indent + "    private LocationResource()",
            indent + "    {",
            indent + "    }",
            "",
            "    " + generatedCode,
            indent + "    public static LocationResource Instance { get; } = new LocationResource();",
            "",
            indent + "    public event global::System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;",
            "",
            "    " + generatedCode,
            indent + "    public global::System.Globalization.CultureInfo? Culture => " + typeName + ".Culture;",
            "",
            indent + "    public void Refresh(global::System.Globalization.CultureInfo? culture)",
            indent + "    {",
            indent + "        " + typeName + ".Culture = culture;",
            "",
            indent + "        PropertyChanged?.Invoke(this, __PropertyChangedEventArgs.Culture);",
            indent + "        PropertyChanged?.Invoke(this, __PropertyChangedEventArgs.@class);",
            indent + "    }",
            "",
            "    " + generatedCode,
            indent + "    public static string? GetString(LocationResourceKeys item)",
            indent + "    {",
            indent + "        return item switch",
            indent + "        {",
            indent + "            LocationResourceKeys.@class => " + typeName + ".@class,",
            indent + "            _ => throw new global::System.ArgumentOutOfRangeException(nameof(item), item, \"Unknown resource item.\"),",
            indent + "        };",
            indent + "    }",
            "",
            "    " + generatedCode,
            indent + "    public string @class => " + typeName + ".@class;",
            indent + "}",
            hasNamespace ? "}" : null,
            "",
        };
        Assert.AreEqual(string.Join("\n", expected.Where(line => line is not null)), generated);
    }

    [TestMethod]
    public void Generator_DoesNotRequireOrGenerateXamlTypes()
    {
        const string source = """
            [assembly: Tryit.Wpf.LocationResource(typeof(Resources), "Output", "App")]
            internal static class Resources {
                internal static System.Globalization.CultureInfo? Culture { get; set; }
                internal static string Greeting => "Hello";
            }
            namespace Output { public class AppLRExtension { } }
            """;
        string[] excluded = { "PresentationFramework", "PresentationCore", "WindowsBase", "System.Xaml" };
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(path => !excluded.Contains(Path.GetFileNameWithoutExtension(path), StringComparer.OrdinalIgnoreCase))
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourceAttribute).Assembly.Location) });
        var compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new LocationResourcesGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        Assert.IsFalse(diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", diagnostics));
        Assert.IsFalse(output.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", output.GetDiagnostics()));
        var generated = driver.GetRunResult().GeneratedTrees.Single().GetText().ToString();
        Assert.IsFalse(generated.Contains("System.Windows", StringComparison.Ordinal), generated);
        Assert.IsFalse(generated.Contains("LRExtension", StringComparison.Ordinal), generated);
        Assert.IsFalse(generated.Contains("XmlnsDefinition", StringComparison.Ordinal), generated);
        Assert.IsNotNull(output.GetTypeByMetadataName("Output.AppLocationResource"));
        Assert.IsNotNull(output.GetTypeByMetadataName("Output.AppLocationResourceKeys"));
    }

    [DataTestMethod]
    [DataRow("", "Sample", "")]
    [DataRow(", null, null", "Sample", "")]
    [DataRow(", \"\", \"\"", "Sample", "")]
    [DataRow(", \"  \", null", "Sample", "")]
    [DataRow(", \"Custom.Output\", null", "Custom.Output", "")]
    [DataRow(", null, \"App\"", "Sample", "App")]
    [DataRow(", \"Custom.@class\", \"App\"", "Custom.class", "App")]
    [DataRow(", typeHeader: \"App\", generatedNamespace: \"Custom.Output\"", "Custom.Output", "App")]
    public void Generator_UsesConfiguredNamespaceAndTypeHeader(string arguments, string expectedNamespace, string header)
    {
        string source = $$"""
            [assembly: Tryit.Wpf.LocationResource(typeof(Sample.Resources){{arguments}})]
            namespace Sample {
                internal static class Resources {
                    internal static System.Globalization.CultureInfo? Culture { get; set; }
                    internal static string Greeting => Culture?.Name ?? "default";
                }
            }
            """;
        IEnumerable<PortableExecutableReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourceAttribute).Assembly.Location) });
        CSharpCompilation compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new LocationResourcesGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation? output, out ImmutableArray<Diagnostic> diagnostics);
        Assert.IsFalse(diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", diagnostics));
        Assert.IsFalse(output.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", output.GetDiagnostics()));
        using MemoryStream stream = new();
        EmitResult emit = output.Emit(stream);
        Assert.IsTrue(emit.Success, string.Join("\n", emit.Diagnostics));
        Assembly assembly = Assembly.Load(stream.ToArray());
        Type? generatedType = assembly.GetType(expectedNamespace + "." + header + "LocationResource");
        Type? enumType = assembly.GetType(expectedNamespace + "." + header + "LocationResourceKeys");
        Assert.IsNotNull(generatedType);
        Assert.IsNotNull(enumType);
        object? instance = generatedType.GetProperty("Instance")!.GetValue(null);
        object item = Enum.Parse(enumType, "Greeting");
        MethodInfo getString = generatedType.GetMethod("GetString")!;
        Assert.AreEqual("default", getString.Invoke(null, new[] { item }));
        generatedType.GetMethod("Refresh")!.Invoke(instance, new object[] { CultureInfo.GetCultureInfo("fr-FR") });
        Assert.AreEqual("fr-FR", generatedType.GetProperty("Greeting")!.GetValue(instance));
        Assert.AreEqual("fr-FR", getString.Invoke(null, new[] { item }));
    }

    [DataTestMethod]
    [DataRow(", \"Bad..Name\", null", "namespace")]
    [DataRow(", \"class.Name\", null", "namespace")]
    [DataRow(", null, \"Bad-\"", "header")]
    [DataRow(", null, \" \"", "header")]
    public void Generator_RejectsInvalidNamespaceAndTypeHeader(string arguments, string message)
    {
        string source = $$"""
            [assembly: Tryit.Wpf.LocationResource(typeof(Resources){{arguments}})]
            internal static class Resources {
                internal static System.Globalization.CultureInfo? Culture { get; set; }
                internal static string Greeting => "Hello";
            }
            """;
        IEnumerable<PortableExecutableReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourceAttribute).Assembly.Location) });
        CSharpCompilation compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new LocationResourcesGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out ImmutableArray<Diagnostic> diagnostics);
        StringAssert.Contains(diagnostics.Single(d => d.Id == "TRYIT002").GetMessage(), message);
        Assert.AreEqual(0, driver.GetRunResult().GeneratedTrees.Length);
    }

    [DataTestMethod]
    [DataRow("AppLocationResource")]
    [DataRow("AppLocationResourceKeys")]
    public void Generator_ChecksConflictsInSelectedNamespace(string conflictingName)
    {
        string source = $$"""
            [assembly: Tryit.Wpf.LocationResource(typeof(Sample.Resources), "Custom", "App")]
            namespace Sample {
                internal static class Resources {
                    internal static System.Globalization.CultureInfo? Culture { get; set; }
                    internal static string Greeting => "Hello";
                }
                internal class AppLocationResource { }
            }
            namespace Custom { internal class {{conflictingName}} { } }
            """;
        IEnumerable<PortableExecutableReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourceAttribute).Assembly.Location) });
        CSharpCompilation compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new LocationResourcesGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out ImmutableArray<Diagnostic> diagnostics);
        StringAssert.Contains(diagnostics.Single(d => d.Id == "TRYIT002").GetMessage(), "conflict");
        Assert.AreEqual(0, driver.GetRunResult().GeneratedTrees.Length);
    }

    [TestMethod]
    public void Generator_IgnoresTypeConflictsOutsideSelectedNamespace()
    {
        const string source = """
            [assembly: Tryit.Wpf.LocationResource(typeof(Sample.Resources), "Custom", "App")]
            namespace Sample {
                internal static class Resources {
                    internal static System.Globalization.CultureInfo? Culture { get; set; }
                    internal static string Greeting => "Hello";
                }
                internal class AppLocationResource { }
                internal class AppLocationResourceKeys { }
            }
            """;
        IEnumerable<PortableExecutableReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourceAttribute).Assembly.Location) });
        CSharpCompilation compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new LocationResourcesGenerator().AsSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation? output, out ImmutableArray<Diagnostic> diagnostics);
        Assert.IsFalse(diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", diagnostics));
        Assert.IsFalse(output.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", output.GetDiagnostics()));
        Assert.IsNotNull(output.GetTypeByMetadataName("Custom.AppLocationResource"));
        Assert.IsNotNull(output.GetTypeByMetadataName("Custom.AppLocationResourceKeys"));
    }

    [TestMethod]
    public void Generator_MultipleAttributes_GenerateIndependentWorkingResources()
    {
        const string source = """
            [assembly: Tryit.Wpf.LocationResource(typeof(Sample.First), "Output", "One")]
            [assembly: Tryit.Wpf.LocationResource(typeof(Sample.Second), "Output", "Two")]
            [assembly: Tryit.Wpf.LocationResource(typeof(Sample.First), "Other")]
            namespace Sample {
                internal static class First {
                    internal static System.Globalization.CultureInfo? Culture { get; set; }
                    internal static string Greeting => "first-" + (Culture?.Name ?? "default");
                }
                internal static class Second {
                    internal static System.Globalization.CultureInfo? Culture { get; set; }
                    internal static string Greeting => "second-" + (Culture?.Name ?? "default");
                }
            }
            """;
        IEnumerable<PortableExecutableReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourceAttribute).Assembly.Location) });
        CSharpCompilation compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new LocationResourcesGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation? output, out ImmutableArray<Diagnostic> diagnostics);
        Assert.IsFalse(diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", diagnostics));
        Assert.IsFalse(output.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", output.GetDiagnostics()));
        Assert.AreEqual(3, driver.GetRunResult().GeneratedTrees.Length);
        using MemoryStream stream = new();
        EmitResult emit = output.Emit(stream);
        Assert.IsTrue(emit.Success, string.Join("\n", emit.Diagnostics));
        Assembly assembly = Assembly.Load(stream.ToArray());
        Type first = assembly.GetType("Output.OneLocationResource")!;
        Type second = assembly.GetType("Output.TwoLocationResource")!;
        Type other = assembly.GetType("Other.LocationResource")!;
        object? firstInstance = first.GetProperty("Instance")!.GetValue(null);
        object? secondInstance = second.GetProperty("Instance")!.GetValue(null);
        object? otherInstance = other.GetProperty("Instance")!.GetValue(null);
        Type secondEnum = assembly.GetType("Output.TwoLocationResourceKeys")!;
        Type otherEnum = assembly.GetType("Other.LocationResourceKeys")!;
        second.GetMethod("Refresh")!.Invoke(secondInstance, new object[] { CultureInfo.GetCultureInfo("fr-FR") });
        Assert.AreEqual("first-default", first.GetProperty("Greeting")!.GetValue(firstInstance));
        Assert.AreEqual("second-fr-FR", second.GetMethod("GetString")!.Invoke(null, new[] { Enum.Parse(secondEnum, "Greeting") }));
        first.GetMethod("Refresh")!.Invoke(firstInstance, new object[] { CultureInfo.GetCultureInfo("en-US") });
        Assert.AreEqual("first-en-US", other.GetMethod("GetString")!.Invoke(null, new[] { Enum.Parse(otherEnum, "Greeting") }));
        Assert.AreEqual("first-en-US", other.GetProperty("Greeting")!.GetValue(otherInstance));
    }

    [DataTestMethod]
    [DataRow("Shared", "App", "Shared", "App")]
    [DataRow("Shared", "App", "Shared.AppLocationResource", "Other")]
    [DataRow("Shared", "App", "Shared.AppLocationResourceKeys.Nested", "Other")]
    [DataRow("Shared.@class", "App", "Shared.@class", "App")]
    public void Generator_MultipleAttributes_ReportAllConflicts(string firstNamespace, string firstHeader, string secondNamespace, string secondHeader)
    {
        string source = $$"""
            [assembly: Tryit.Wpf.LocationResource(typeof(Resources), "{{firstNamespace}}", "{{firstHeader}}")]
            [assembly: Tryit.Wpf.LocationResource(typeof(Resources), "{{secondNamespace}}", "{{secondHeader}}")]
            [assembly: Tryit.Wpf.LocationResource(typeof(Resources), "Independent", "Ok")]
            internal static class Resources {
                internal static System.Globalization.CultureInfo? Culture { get; set; }
                internal static string Greeting => "Hello";
            }
            """;
        IEnumerable<PortableExecutableReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourceAttribute).Assembly.Location) });
        CSharpCompilation compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new LocationResourcesGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation? output, out ImmutableArray<Diagnostic> diagnostics);
        Diagnostic[] conflicts = diagnostics.Where(d => d.Id == "TRYIT002").ToArray();
        Assert.AreEqual(2, conflicts.Length, string.Join("\n", diagnostics));
        Assert.AreNotEqual(conflicts[0].Location.SourceSpan, conflicts[1].Location.SourceSpan);
        Assert.AreEqual(1, driver.GetRunResult().GeneratedTrees.Length);
        Assert.IsNotNull(output.GetTypeByMetadataName("Independent.OkLocationResource"));
        Assert.IsFalse(output.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", output.GetDiagnostics()));
    }

    [TestMethod]
    public void Generator_InvalidAttribute_DoesNotBlockValidAttribute()
    {
        const string source = """
            [assembly: Tryit.Wpf.LocationResource(typeof(Bad), "Output", "Bad")]
            [assembly: Tryit.Wpf.LocationResource(typeof(Good), "Output", "Good")]
            internal static class Bad { internal static string Greeting => "Bad"; }
            internal static class Good {
                internal static System.Globalization.CultureInfo? Culture { get; set; }
                internal static string Greeting => "Good";
            }
            """;
        IEnumerable<PortableExecutableReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourceAttribute).Assembly.Location) });
        CSharpCompilation compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new LocationResourcesGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation? output, out ImmutableArray<Diagnostic> diagnostics);
        Assert.AreEqual(1, diagnostics.Count(d => d.Id == "TRYIT002"));
        Assert.AreEqual(1, driver.GetRunResult().GeneratedTrees.Length);
        Assert.IsNotNull(output.GetTypeByMetadataName("Output.GoodLocationResource"));
    }

    [DataTestMethod]
    [DataRow("Instance")]
    [DataRow("GetString")]
    public void Generator_ReportsResourceMemberConflicts(string member)
    {
        string source = $$"""
            [assembly: Tryit.Wpf.LocationResource(typeof(Resources))]
            internal static class Resources {
                internal static System.Globalization.CultureInfo Culture { get; set; }
                internal static string {{member}} => "conflict";
            }
            """;
        IEnumerable<PortableExecutableReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourceAttribute).Assembly.Location) });
        CSharpCompilation compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new LocationResourcesGenerator().AsSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out ImmutableArray<Diagnostic> diagnostics);
        StringAssert.Contains(diagnostics.Single(d => d.Id == "TRYIT002").GetMessage(), member);
    }
}
