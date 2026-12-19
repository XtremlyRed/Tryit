using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace Tryit;

/// <summary>
/// Defines an asynchronous command interface with methods to check execution capability and execute commands. It also
/// indicates if a command is currently executing.
/// </summary>
public interface IBindingCommandAsync : ICommand
{
    /// <summary>
    /// Checks if the current command can be executed based on its state.
    /// </summary>
    /// <returns>Returns true if the command can be executed; otherwise, false.</returns>
    bool CanExecute();

    /// <summary>
    /// Executes an asynchronous operation.
    /// </summary>
    /// <returns>Returns a Task representing the asynchronous operation.</returns>
    TaskEx ExecuteAsync();

    /// <summary>
    /// Indicates whether a process is currently executing. Returns true if executing, otherwise false.
    /// </summary>
    bool IsExecuting { get; }
}

/// <summary>
/// Represents an asynchronous command that can be executed and checked for execution status. It handles exceptions
/// during execution.
/// </summary>
public class BindingCommandAsync : BindingCommandBase<object>, IBindingCommandAsync
{
    /// <summary>
    /// The field that stores the execute value.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly Func<TaskEx> execute;

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly Func<bool>? canExecute;

    /// <summary>
    /// Initializes a command that can be executed asynchronously. It optionally checks if the command can be executed
    /// before running it.
    /// </summary>
    /// <param name="execute">Defines the asynchronous operation to be performed when the command is executed.</param>
    /// <param name="canExecute">Specifies a condition that determines whether the command can be executed.</param>
    /// <exception cref="ArgumentNullException">Thrown when the asynchronous operation to be executed is null.</exception>
    public BindingCommandAsync(Func<TaskEx> execute, Func<bool>? canExecute = null)
    {
        this.execute = execute ?? throw new ArgumentNullException(nameof(execute));
        this.canExecute = canExecute;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool CanExecute()
    {
        return !IsExecuting && (canExecute?.Invoke() ?? true);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TaskEx ExecuteAsync()
    {
        return execute();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal override bool CanExecuteInternal(object target)
    {
        return CanExecute();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal override TaskEx ExecuteInternalAsync(object target)
    {
        return ExecuteAsync();
    }

    /// <summary>
    ///
    /// </summary>
    /// <param name="commandAction"></param>
    public static implicit operator BindingCommandAsync(Func<TaskEx> commandAction)
    {
        return new BindingCommandAsync(commandAction);
    }
}
