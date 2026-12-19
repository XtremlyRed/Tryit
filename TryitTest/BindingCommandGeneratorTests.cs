using System.ComponentModel;
using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Tryit;
using Tryit.Generator;

namespace TryitTest.Command;

[TestClass]
public class BindingCommandGeneratorTests
{
    [TestMethod]
    public async Task GeneratedCommands_ExecuteAndCacheAllSupportedShapes()
    {
        GeneratedCommands model = new();
        Assert.AreSame(model.SaveCommand, model.SaveCommand);
        Assert.IsFalse(model.SaveCommand.CanExecute());
        model.Allowed = true;
        Assert.IsTrue(model.SaveCommand.CanExecute());
        model.SaveCommand.Execute();
        model.SelectCommand.Execute(42);
        await model.LoadCommand.ExecuteAsync();
        await model.FetchCommand.ExecuteAsync(7);
        await model.ValueCommand.ExecuteAsync();
        await model.CalculateCommand.ExecuteAsync();
        await model.ComputeCommand.ExecuteAsync(3);
        Container<int>.Nested nested = new();
        nested.SetCommand.Execute(8);
        Assert.AreEqual(8, nested.Value);
        IContainer<int>.Nested interfaceNested = new();
        interfaceNested.RunCommand.Execute();
        Assert.IsTrue(interfaceNested.Ran);
        Assert.AreEqual(1, model.Saves);
        Assert.AreEqual(42, model.Selection);
        Assert.AreEqual(1, model.Loads);
        Assert.AreEqual(7, model.Fetched);
        Assert.AreEqual(1, model.Values);
        Assert.AreEqual(4, model.Calculated);
        Assert.IsFalse(model.SelectCommand.CanExecute(-1));
        Assert.IsTrue(model.SelectCommand.CanExecute(1));
    }

    [TestMethod]
    public void InvalidCommands_ReportDiagnostics()
    {
        const string source =
            @"
using Tryit;
public class NotPartial { [BindingCommand] void Run() {} }
public partial class Invalid {
    [BindingCommand] static void Static() {}
    [BindingCommand] async void AsyncVoid() { await System.Threading.Tasks.Task.Yield(); }
    [BindingCommand(""Bad Name"")] void Bad() {}
    [BindingCommand(""CustomCommand"", ""Missing"")] void MissingPredicate() {}
    [BindingCommand] void Duplicate() {}
    [BindingCommand(""DuplicateCommand"")] void Other() {}
}";
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(System.IO.Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path)).Concat(new[] { MetadataReference.CreateFromFile(typeof(BindingCommandAttribute).Assembly.Location) });
        CSharpCompilation compilation = CSharpCompilation.Create("GeneratorTests", new[] { CSharpSyntaxTree.ParseText(source) }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new BindingCommandGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics);
        Assert.AreEqual(6, diagnostics.Count(d => d.Id == "TRYIT001"));
    }
}

public partial class GeneratedCommands
{
    public bool Allowed { get; set; }
    public int Saves { get; private set; }
    public int Selection { get; private set; }
    public int Loads { get; private set; }
    public int Fetched { get; private set; }
    public int Values { get; private set; }
    public int Calculated { get; private set; }

    [BindingCommand("SaveCommand", nameof(CanSave))]
    private void Save()
    {
        Saves++;
    }

    private bool CanSave()
    {
        return Allowed;
    }

    [BindingCommand("SelectCommand", nameof(CanSelect))]
    private void Select(int value)
    {
        Selection = value;
    }

    private bool CanSelect(int value)
    {
        return value > 0;
    }

    [BindingCommand]
    private async Task LoadAsync()
    {
        await Task.Yield();
        Loads++;
    }

    [BindingCommand]
    private async Task FetchAsync(int value)
    {
        await Task.Yield();
        Fetched = value;
    }

    [BindingCommand]
    private async ValueTask ValueAsync()
    {
        await Task.Yield();
        Values++;
    }

    [BindingCommand]
    private async Task<int> CalculateAsync()
    {
        await Task.Yield();
        return ++Calculated;
    }

    [BindingCommand]
    private async ValueTask<int> ComputeAsync(int value)
    {
        await Task.Yield();
        Calculated += value;
        return Calculated;
    }
}

public partial class Container<T>
{
    public partial class Nested
    {
        public T? Value { get; private set; }

        [BindingCommand]
        private void Set(T value)
        {
            Value = value;
        }
    }
}

public partial interface IContainer<T>
{
    partial class Nested
    {
        [DebuggerBrowsable(DebuggerBrowsableState.Never)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool Ran { get; private set; }

        [BindingCommand]
        private void Run()
        {
            Ran = true;
        }
    }
}
