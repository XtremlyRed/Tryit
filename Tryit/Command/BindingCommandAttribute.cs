namespace Tryit;

/// <summary>Generates a lazily initialized command property for the annotated method.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class BindingCommandAttribute : Attribute
{
    /// <summary>Uses the method name to determine the command property name.</summary>
    public BindingCommandAttribute() { }

    /// <summary>Specifies the command property name and optional execution predicate method.</summary>
    /// <param name="commandName">The generated command property name.</param>
    /// <param name="canExecuteMethodName">The optional name of the method that determines executability.</param>
    public BindingCommandAttribute(string commandName, string? canExecuteMethodName = null)
    {
        CommandName = commandName;
        CanExecuteMethodName = canExecuteMethodName;
    }

    /// <summary>The generated property name, or null to derive it from the method name.</summary>
    public string? CommandName { get; }

    /// <summary>The name of a compatible Boolean predicate method, if specified.</summary>
    public string? CanExecuteMethodName { get; }
}
