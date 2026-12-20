using System.CodeDom.Compiler;
using System.Globalization;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Tryit;
using Tryit.Generator;

namespace TryitTest.Localization;

[TestClass]
public class LocationResourcesTests
{
    [TestMethod]
    public void Resources_SwitchCultureAndNotifyBindings()
    {
        var resources = LocationResources.Instance;
        var changes = new List<string?>();
        System.ComponentModel.PropertyChangedEventHandler handler = (_, e) => changes.Add(e.PropertyName);
        var originalCulture = resources.Culture;
        var originalUiCulture = CultureInfo.CurrentUICulture;
        resources.PropertyChanged += handler;
        try
        {
            resources.Refresh(CultureInfo.InvariantCulture);
            Assert.AreEqual("Hello", resources.Greeting);
            Assert.AreEqual("Goodbye", resources.Farewell);
            Assert.AreEqual("Hello", LocationResources.GetString(LocationResourceItems.Greeting));
            Assert.AreEqual("Goodbye", LocationResources.GetString(LocationResourceItems.Farewell));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => LocationResources.GetString((LocationResourceItems)(-1)));
            changes.Clear();

            var french = CultureInfo.GetCultureInfo("fr-FR");
            var observedGreetings = new List<string?>();
            System.ComponentModel.PropertyChangedEventHandler observeValues = (_, _) => observedGreetings.Add(resources.Greeting);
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
            Assert.AreEqual("Bonjour", LocationResources.GetString(LocationResourceItems.Greeting));
            Assert.AreEqual("Goodbye", LocationResources.GetString(LocationResourceItems.Farewell));
            CollectionAssert.AreEquivalent(new[] { "Culture", "Greeting", "Farewell" }, changes);
            CollectionAssert.AreEqual(new[] { "Bonjour", "Bonjour", "Bonjour" }, observedGreetings);
            changes.Clear();
            resources.Refresh(french);
            CollectionAssert.AreEquivalent(new[] { "Culture", "Greeting", "Farewell" }, changes);
            Assert.IsNull(typeof(LocationResources).GetMethod("Refresh", Type.EmptyTypes));
            CollectionAssert.AreEquivalent(new[] { "Greeting", "Farewell" }, Enum.GetNames<LocationResourceItems>());

            resources.Refresh(CultureInfo.GetCultureInfo("es-ES"));
            Assert.AreEqual("Hello", resources.Greeting);
            Assert.AreEqual("Goodbye", resources.Farewell);
            Assert.AreEqual("Hello", LocationResources.GetString(LocationResourceItems.Greeting));
            Assert.AreEqual("Goodbye", LocationResources.GetString(LocationResourceItems.Farewell));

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
        var expectedVersion = typeof(LocationResourcesGenerator).Assembly.GetName().Version!.ToString();
        foreach (var type in new[] { typeof(LocationResources), typeof(LocationResourceItems) })
        {
            var attribute = type.GetCustomAttribute<GeneratedCodeAttribute>();
            Assert.IsNotNull(attribute);
            Assert.AreEqual("Tryit.Generator.LocationResourcesGenerator", attribute.Tool);
            Assert.AreEqual(expectedVersion, attribute.Version);
        }
    }

    [TestMethod]
    public void GeneratedProperties_ExposeGeneratorMetadata()
    {
        var expectedVersion = typeof(LocationResourcesGenerator).Assembly.GetName().Version!.ToString();
        var properties = typeof(LocationResources).GetProperties(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        CollectionAssert.AreEquivalent(new[] { "Instance", "Culture", "Greeting", "Farewell" }, properties.Select(property => property.Name).ToArray());
        Assert.IsFalse(typeof(LocationResources).GetProperty("Culture")!.CanWrite);
        foreach (var property in properties)
        {
            var attribute = property.GetCustomAttribute<GeneratedCodeAttribute>();
            Assert.IsNotNull(attribute, $"Missing GeneratedCodeAttribute on {property.Name}.");
            Assert.AreEqual("Tryit.Generator.LocationResourcesGenerator", attribute.Tool);
            Assert.AreEqual(expectedVersion, attribute.Version);
        }
    }

    [TestMethod]
    public void InvalidResourceType_ReportsDiagnostic()
    {
        const string source = "[assembly: Tryit.LocationResources(typeof(Invalid))] public class Invalid { public static string Text => \"x\"; }";
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourcesAttribute).Assembly.Location) });
        var compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new LocationResourcesGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics);
        Assert.AreEqual(1, diagnostics.Count(d => d.Id == "TRYIT002"));
        StringAssert.Contains(diagnostics.Single(d => d.Id == "TRYIT002").GetMessage(), "Culture");
    }

    [TestMethod]
    public void Generator_HandlesKeywordsAndPreservesResourceTypes()
    {
        const string source = """
            #nullable enable
            [assembly: Tryit.LocationResources(typeof(Sample.Resources))]
            namespace Sample {
                internal static class Resources {
                    internal static System.Globalization.CultureInfo? Culture { get; set; }
                    internal static string? @class => null;
                    internal static int Count => 1;
                }
            }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourcesAttribute).Assembly.Location) });
        var compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new LocationResourcesGenerator().AsSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        Assert.IsFalse(diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", diagnostics));
        Assert.IsFalse(output.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", output.GetDiagnostics()));
        var generated = output.GetTypeByMetadataName("Sample.LocationResources");
        Assert.IsNotNull(generated);
        Assert.AreEqual(NullableAnnotation.Annotated, ((IPropertySymbol)generated.GetMembers("class").Single()).Type.NullableAnnotation);
        Assert.AreEqual(SpecialType.System_Int32, ((IPropertySymbol)generated.GetMembers("Count").Single()).Type.SpecialType);
        var items = output.GetTypeByMetadataName("Sample.LocationResourceItems");
        Assert.IsNotNull(items);
        Assert.IsNotNull(items.GetMembers("class").SingleOrDefault());
        Assert.IsNotNull(items.GetMembers("Count").SingleOrDefault());

        using var stream = new MemoryStream();
        var emit = output.Emit(stream);
        Assert.IsTrue(emit.Success, string.Join("\n", emit.Diagnostics));
        var assembly = Assembly.Load(stream.ToArray());
        var generatedType = assembly.GetType("Sample.LocationResources")!;
        var itemsType = assembly.GetType("Sample.LocationResourceItems")!;
        var getString = generatedType.GetMethod("GetString")!;
        var metadata = getString.GetCustomAttribute<GeneratedCodeAttribute>();
        Assert.IsNotNull(metadata);
        Assert.AreEqual("Tryit.Generator.LocationResourcesGenerator", metadata.Tool);
        Assert.AreEqual(typeof(LocationResourcesGenerator).Assembly.GetName().Version!.ToString(), metadata.Version);
        Assert.IsNull(getString.Invoke(null, new[] { Enum.Parse(itemsType, "class") }));
        var exception = Assert.ThrowsException<TargetInvocationException>(() => getString.Invoke(null, new[] { Enum.Parse(itemsType, "Count") }));
        Assert.IsInstanceOfType(exception.InnerException, typeof(InvalidOperationException));
    }

    [TestMethod]
    public void Generator_CopiesResourceDocumentationToPropertyAndEnum()
    {
        const string source = """
            using System;
            [assembly: Tryit.LocationResources(typeof(Sample.Resources))]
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
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourcesAttribute).Assembly.Location) });
        var options = new CSharpParseOptions(documentationMode: DocumentationMode.Diagnose);
        var compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source, options) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new[] { new LocationResourcesGenerator().AsSourceGenerator() }, parseOptions: options);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        Assert.IsFalse(diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", diagnostics));
        var generatedTree = driver.GetRunResult().GeneratedTrees.Single();
        var generatedWarnings = output.GetDiagnostics().Where(d => d.Location.SourceTree == generatedTree && d.Severity >= DiagnosticSeverity.Warning && d.Id != "CS1591").ToArray();
        Assert.AreEqual(0, generatedWarnings.Length, string.Join("\n", generatedWarnings.Select(d => d.ToString())));
        var generatedSource = generatedTree.GetText().ToString();
        var expectedComment = string.Join("\n", new[]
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
            "        /// </example>"
        });
        Assert.AreEqual(2, generatedSource.Split(new[] { expectedComment }, StringSplitOptions.None).Length - 1, generatedSource);
        var generatedType = output.GetTypeByMetadataName("Sample.LocationResources")!;
        var enumType = output.GetTypeByMetadataName("Sample.LocationResourceItems")!;
        foreach (var type in new[] { generatedType, enumType })
        {
            var docs = type.GetMembers("Greeting").Single().GetDocumentationCommentXml();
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
        var source = hasNamespace
            ? "[assembly: Tryit.LocationResources(typeof(Sample.Resources))] namespace Sample { internal static class Resources { internal static System.Globalization.CultureInfo Culture { get; set; } internal static string @class => \"x\"; } }"
            : "[assembly: Tryit.LocationResources(typeof(Resources))] internal static class Resources { internal static System.Globalization.CultureInfo Culture { get; set; } internal static string @class => \"x\"; }";
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourcesAttribute).Assembly.Location) });
        var compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new LocationResourcesGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        Assert.IsFalse(diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", diagnostics));
        Assert.IsFalse(output.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), string.Join("\n", output.GetDiagnostics()));

        var generated = driver.GetRunResult().Results.Single().GeneratedSources.Single().SourceText.ToString();
        var indent = hasNamespace ? "    " : "";
        var typeName = hasNamespace ? "global::Sample.Resources" : "global::Resources";
        var version = typeof(LocationResourcesGenerator).Assembly.GetName().Version!.ToString();
        var generatedCode = indent + "[global::System.CodeDom.Compiler.GeneratedCodeAttribute(\"Tryit.Generator.LocationResourcesGenerator\", \"" + version + "\")]";
        var expected = new[]
        {
            "// <auto-generated/>", "#nullable enable", "",
            hasNamespace ? "namespace Sample\n{" : null,
            generatedCode, indent + "public enum LocationResourceItems", indent + "{", indent + "    @class,", indent + "}", "",
            generatedCode, indent + "public sealed class LocationResources : global::System.ComponentModel.INotifyPropertyChanged", indent + "{",
            indent + "    private LocationResources()", indent + "    {", indent + "    }", "",
            "    " + generatedCode, indent + "    public static LocationResources Instance { get; } = new LocationResources();", "",
            indent + "    public event global::System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;", "",
            "    " + generatedCode, indent + "    public global::System.Globalization.CultureInfo? Culture => " + typeName + ".Culture;", "",
            indent + "    public void Refresh(global::System.Globalization.CultureInfo? culture)", indent + "    {",
            indent + "        " + typeName + ".Culture = culture;", "",
            indent + "        PropertyChanged?.Invoke(this, new global::System.ComponentModel.PropertyChangedEventArgs(nameof(Culture)));",
            indent + "        PropertyChanged?.Invoke(this, new global::System.ComponentModel.PropertyChangedEventArgs(nameof(@class)));",
            indent + "    }", "", "    " + generatedCode,
            indent + "    public static string? GetString(LocationResourceItems item)", indent + "    {",
            indent + "        return item switch", indent + "        {",
            indent + "            LocationResourceItems.@class => " + typeName + ".@class,",
            indent + "            _ => throw new global::System.ArgumentOutOfRangeException(nameof(item), item, \"Unknown resource item.\"),",
            indent + "        };", indent + "    }", "",
            "    " + generatedCode, indent + "    public string @class => " + typeName + ".@class;", indent + "}",
            hasNamespace ? "}" : null, ""
        };
        Assert.AreEqual(string.Join("\n", expected.Where(line => line is not null)), generated);
    }

    [DataTestMethod]
    [DataRow("Instance")]
    [DataRow("GetString")]
    public void Generator_ReportsResourceMemberConflicts(string member)
    {
        var source = $$"""
            [assembly: Tryit.LocationResources(typeof(Resources))]
            internal static class Resources {
                internal static System.Globalization.CultureInfo Culture { get; set; }
                internal static string {{member}} => "conflict";
            }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(LocationResourcesAttribute).Assembly.Location) });
        var compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new LocationResourcesGenerator().AsSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics);
        StringAssert.Contains(diagnostics.Single(d => d.Id == "TRYIT002").GetMessage(), member);
    }
}
