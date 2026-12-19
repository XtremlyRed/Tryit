using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace Tryit;

/// <summary>
/// Defines a command interface with methods to check if it can execute and to execute the command. It also includes a
/// property to check if the command is currently executing.
/// </summary>
public interface IBindingCommand : ICommand
{
    /// <summary>
    /// Checks if the current command can be executed based on its state.
    /// </summary>
    /// <returns>Returns true if the command can be executed; otherwise, false.</returns>
    bool CanExecute();

    /// <summary>
    /// Executes a specific operation or task. It is typically called to perform the main functionality of a class.
    /// </summary>
    void Execute();

    /// <summary>
    /// Indicates whether a process is currently executing. Returns true if executing, otherwise false.
    /// </summary>
    bool IsExecuting { get; }
}

/// <summary>
/// Represents a command that can be executed and can determine if it can be executed. It allows for exception handling
/// during execution.
/// </summary>
public class BindingCommand : BindingCommandBase<object>, IBindingCommand, ICommand
{
    /// <summary>
    /// The field that stores the execute value.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly Action execute;

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly Func<bool>? canExecute;

    /// <summary>
    /// Initializes a new instance of the BindingCommand class, allowing for an action to be executed conditionally.
    /// </summary>
    /// <param name="execute">Specifies the action to be performed when the command is executed.</param>
    /// <param name="canExecute">Defines a function that determines whether the command can be executed.</param>
    /// <exception cref="ArgumentNullException">Thrown when the action to be executed is null.</exception>
    public BindingCommand(Action execute, Func<bool>? canExecute = null)
    {
        this.execute = execute ?? throw new ArgumentNullException(nameof(execute));
        this.canExecute = canExecute;
    }

    /// <summary>
    /// Executes a process by calling the internal _Execute method with a default parameter. It ensures the process runs
    /// without explicit arguments.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Execute()
    {
        execute.Invoke();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool CanExecute()
    {
        return !IsExecuting && (canExecute?.Invoke() ?? true);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal override bool CanExecuteInternal(object target)
    {
        return CanExecute();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal override TaskEx ExecuteInternalAsync(object target)
    {
        Execute();

        return TaskEx.CompletedTask;
    }

    /// <summary>
    /// Sets a callback function to handle exceptions that occur during command execution globally.
    /// </summary>
    /// <param name="globalCommandExceptionCallback">This parameter allows the registration of a function that processes exceptions.</param>
    public static void SetGlobalCommandExceptionCallback(Action<Exception> globalCommandExceptionCallback)
    {
        BindingCommandHelper.globalCommandExceptionCallback = globalCommandExceptionCallback;
    }

    /// <summary>
    /// Converts an Action delegate into a BindingCommand instance.
    /// </summary>
    /// <param name="commandAction">Represents the method to be executed when the command is invoked.</param>
    public static implicit operator BindingCommand(Action commandAction)
    {
        return new BindingCommand(commandAction);
    }
}
