using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Tryit;
using Tryit.Generator;

namespace TryitTest.Command;

[TestClass]
public class BindingCommandGeneratorAttributeTests
{
    [TestMethod]
    public void GeneratedMembers_HaveExpectedVisibilityAndAttributes()
    {
        var type = typeof(AttributeTestModel);
        var field = type.GetField("__bindingCommand_RunCommand", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field);
        Assert.IsTrue(field.IsPrivate);
        Assert.AreEqual(DebuggerBrowsableState.Never, field.GetCustomAttribute<DebuggerBrowsableAttribute>()?.State);
        Assert.AreEqual(EditorBrowsableState.Never, field.GetCustomAttribute<EditorBrowsableAttribute>()?.State);

        var property = type.GetProperty("RunCommand", BindingFlags.Instance | BindingFlags.Public);
        Assert.IsNotNull(property);
        Assert.IsNull(property.GetCustomAttribute<EditorBrowsableAttribute>());

        var version = typeof(BindingCommandGenerator).Assembly.GetName().Version!.ToString();
        var fieldGeneratedCode = field.GetCustomAttribute<GeneratedCodeAttribute>();
        var propertyGeneratedCode = property.GetCustomAttribute<GeneratedCodeAttribute>();
        Assert.IsNotNull(fieldGeneratedCode);
        Assert.IsNotNull(propertyGeneratedCode);
        Assert.AreEqual("Tryit.Generator.BindingCommandGenerator", fieldGeneratedCode.Tool);
        Assert.AreEqual(version, fieldGeneratedCode.Version);
        Assert.AreEqual(fieldGeneratedCode.Tool, propertyGeneratedCode.Tool);
        Assert.AreEqual(version, propertyGeneratedCode.Version);

        var model = new AttributeTestModel();
        model.RunCommand.Execute();
        Assert.IsTrue(model.Ran);
    }

    [TestMethod]
    public void GeneratedCommandMembers_UseCommandInterfaces()
    {
        AssertGeneratedCommandType(typeof(GeneratedCommands), "SaveCommand", typeof(IBindingCommand));
        AssertGeneratedCommandType(typeof(GeneratedCommands), "SelectCommand", typeof(IBindingCommand<int>));
        AssertGeneratedCommandType(typeof(GeneratedCommands), "LoadCommand", typeof(IBindingCommandAsync));
        AssertGeneratedCommandType(typeof(GeneratedCommands), "FetchCommand", typeof(IBindingCommandAsync<int>));
        AssertGeneratedCommandType(typeof(AttributeTestModel), "RunCommand", typeof(IBindingCommand));
    }

    private static void AssertGeneratedCommandType(Type modelType, string commandName, Type expectedType)
    {
        var field = modelType.GetField("__bindingCommand_" + commandName, BindingFlags.Instance | BindingFlags.NonPublic);
        var property = modelType.GetProperty(commandName, BindingFlags.Instance | BindingFlags.Public);

        Assert.IsNotNull(field);
        Assert.IsNotNull(property);
        Assert.AreEqual(expectedType, field.FieldType);
        Assert.AreEqual(expectedType, property.PropertyType);
    }

    [DataTestMethod]
    [DataRow(typeof(GeneratedCommands), "SaveCommand")]
    [DataRow(typeof(GeneratedCommands), "SelectCommand")]
    [DataRow(typeof(GeneratedCommands), "LoadCommand")]
    [DataRow(typeof(ConstructorCommandModel), "Persist")]
    [DataRow(typeof(ConstructorCommandModel), "RemoveItem")]
    [DataRow(typeof(ConstructorCommandModel), "FetchData")]
    public void GeneratedCommandFields_ExposeExpectedMetadata(Type modelType, string commandName)
    {
        var field = modelType.GetField("__bindingCommand_" + commandName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field, $"Missing generated field for {modelType.Name}.{commandName}.");
        Assert.IsTrue(field.IsPrivate);
        Assert.AreEqual(DebuggerBrowsableState.Never, field.GetCustomAttribute<DebuggerBrowsableAttribute>()?.State);
        Assert.AreEqual(EditorBrowsableState.Never, field.GetCustomAttribute<EditorBrowsableAttribute>()?.State);
        var generated = field.GetCustomAttribute<GeneratedCodeAttribute>();
        Assert.IsNotNull(generated);
        Assert.AreEqual("Tryit.Generator.BindingCommandGenerator", generated.Tool);
        Assert.AreEqual(typeof(BindingCommandGenerator).Assembly.GetName().Version!.ToString(), generated.Version);
    }
}

public partial class AttributeTestModel
{
    public bool Ran { get; private set; }

    [BindingCommand]
    private void Run() => Ran = true;
}
