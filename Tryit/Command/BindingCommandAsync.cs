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

    /// <summary>Optional predicate determining whether the asynchronous command may execute.</summary>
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

    /// <summary>
    /// Determines whether the asynchronous command can execute based on the command state and optional predicate.
    /// </summary>
    /// <returns><see langword="true"/> when the command is not executing and its predicate allows execution; otherwise, <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool CanExecute()
    {
        return !IsExecuting && (canExecute?.Invoke() ?? true);
    }

    /// <summary>
    /// Invokes the asynchronous execution delegate.
    /// </summary>
    /// <returns>The task returned by the configured execution delegate.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TaskEx ExecuteAsync()
    {
        return execute();
    }

    /// <summary>
    /// Determines whether this command can execute for the supplied target.
    /// </summary>
    /// <param name="target">The target value supplied by the command binding. It is not used by this parameterless command.</param>
    /// <returns><see langword="true"/> when the command can execute; otherwise, <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal override bool CanExecuteInternal(object target)
    {
        return CanExecute();
    }

    /// <summary>
    /// Executes the configured asynchronous delegate for the supplied target.
    /// </summary>
    /// <param name="target">The target value supplied by the command binding. It is not used by this parameterless command.</param>
    /// <returns>The task returned by <see cref="ExecuteAsync"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal override TaskEx ExecuteInternalAsync(object target)
    {
        return ExecuteAsync();
    }

    /// <summary>
    /// Converts an asynchronous function into a <see cref="BindingCommandAsync"/>.
    /// </summary>
    /// <param name="commandAction">The asynchronous operation to execute when the command is invoked.</param>
    /// <returns>A command wrapping the supplied asynchronous function.</returns>
    public static implicit operator BindingCommandAsync(Func<TaskEx> commandAction)
    {
        return new BindingCommandAsync(commandAction);
    }
}
