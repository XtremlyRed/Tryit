using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Tryit;
using Tryit.Generator;

namespace TryitTest.Command;

[TestClass]
public class BindingCommandGeneratorConstructorTests
{
    [TestMethod]
    public void OneArgument_GeneratesCommandWithSpecifiedName()
    {
        var model = new ConstructorCommandModel();
        var attribute = typeof(ConstructorCommandModel).GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetCustomAttribute<BindingCommandAttribute>();

        Assert.IsNotNull(attribute);
        Assert.AreEqual("Persist", attribute.CommandName);
        Assert.IsNull(attribute.CanExecuteMethodName);
        Assert.IsNull(typeof(ConstructorCommandModel).GetProperty("SaveCommand"));
        Assert.AreSame(model.Persist, model.Persist);
        Assert.IsTrue(model.Persist.CanExecute());
        model.Persist.Execute();
        Assert.AreEqual(1, model.SaveCount);
    }

    [TestMethod]
    public void TwoArguments_UsesNamedPredicateAndSpecifiedCommandName()
    {
        var model = new ConstructorCommandModel();
        var attribute = typeof(ConstructorCommandModel).GetMethod("Delete", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetCustomAttribute<BindingCommandAttribute>();

        Assert.IsNotNull(attribute);
        Assert.AreEqual("RemoveItem", attribute.CommandName);
        Assert.AreEqual("CanDelete", attribute.CanExecuteMethodName);
        Assert.IsNull(typeof(ConstructorCommandModel).GetProperty("DeleteCommand"));
        Assert.IsFalse(model.RemoveItem.CanExecute(-1));
        Assert.IsTrue(model.RemoveItem.CanExecute(5));
        model.RemoveItem.Execute(5);
        Assert.AreEqual(5, model.DeletedItem);
    }

    [TestMethod]
    public async Task NamedConstructorArguments_GenerateAsyncCommandWithPredicate()
    {
        var model = new ConstructorCommandModel();
        Assert.IsNull(typeof(ConstructorCommandModel).GetProperty("LoadCommand"));
        Assert.IsFalse(model.FetchData.CanExecute());
        model.CanLoad = true;
        Assert.IsTrue(model.FetchData.CanExecute());
        await model.FetchData.ExecuteAsync();
        Assert.AreEqual(1, model.LoadCount);
    }

    [DataTestMethod]
    [DataRow("[BindingCommand(\"\")]", "void Execute() { }", "command name must be a valid C# identifier")]
    [DataRow("[BindingCommand(null)]", "void Execute() { }", "command name must be a valid C# identifier")]
    [DataRow("[BindingCommand(\"Invalid Name\")]", "void Execute() { }", "command name must be a valid C# identifier")]
    [DataRow("[BindingCommand(\"Run\", \"\")]", "void Execute() { }", "CanExecute method name must be a valid C# identifier")]
    [DataRow("[BindingCommand(\"Run\", \"Missing\")]", "void Execute() { }", "CanExecute method must be an instance method")]
    [DataRow("[BindingCommand(\"Run\", \"CanRun\")]", "void Execute(int value) { } bool CanRun(string value) => true;", "CanExecute method must be an instance method")]
    public void InvalidConstructorArguments_ReportSpecificDiagnostic(string attribute, string method, string expectedMessage)
    {
        var source = "using Tryit; public partial class Example { " + attribute + " " + method + " }";
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Concat(new[] { MetadataReference.CreateFromFile(typeof(BindingCommandAttribute).Assembly.Location) });
        var compilation = CSharpCompilation.Create("ConstructorDiagnostics", new[] { CSharpSyntaxTree.ParseText(source) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new BindingCommandGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics);

        var diagnostic = diagnostics.Single(d => d.Id == "TRYIT001");
        StringAssert.Contains(diagnostic.GetMessage(), "Execute");
        StringAssert.Contains(diagnostic.GetMessage(), expectedMessage);
        Assert.AreEqual(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.AreEqual(0, driver.GetRunResult().GeneratedTrees.Length);
    }
}

public partial class ConstructorCommandModel
{
    public int SaveCount { get; private set; }
    public int DeletedItem { get; private set; }
    public bool CanLoad { get; set; }
    public int LoadCount { get; private set; }

    [BindingCommand("Persist")]
    private void Save() => SaveCount++;

    [BindingCommand("RemoveItem", nameof(CanDelete))]
    private void Delete(int item) => DeletedItem = item;
    private bool CanDelete(int item) => item > 0;

    [BindingCommand(commandName: "FetchData", canExecuteMethodName: nameof(IsLoadAllowed))]
    private async Task LoadAsync()
    {
        await Task.Yield();
        LoadCount++;
    }

    private bool IsLoadAllowed() => CanLoad;
}
