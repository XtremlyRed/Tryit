using System.Diagnostics;
using System.Windows.Input;

namespace Tryit;

/// <summary>
/// An interface for asynchronous command binding that allows execution based on input parameters. It provides methods
/// to check executability and execute operations asynchronously.
/// </summary>
/// <typeparam name="TParameter">The input type used to determine if the command can be executed and to perform the asynchronous operation.</typeparam>
public interface IBindingCommandAsync<in TParameter> : ICommand
{
    /// <summary>
    /// Determines if a command can be executed based on the provided input.
    /// </summary>
    /// <param name="parameter">The input used to evaluate the command's executability.</param>
    /// <returns>Returns true if the command can be executed; otherwise, false.</returns>
    bool CanExecute(TParameter parameter);

    /// <summary>
    /// Executes an asynchronous operation using the provided input.
    /// </summary>
    /// <param name="parameter">The input required to perform the operation.</param>
    /// <returns>A task representing the asynchronous operation's completion.</returns>
    TaskEx ExecuteAsync(TParameter parameter);

    /// <summary>
    /// Indicates whether a process is currently executing. Returns true if executing, otherwise false.
    /// </summary>
    bool IsExecuting { get; }
}

/// <summary>
/// Represents an asynchronous command that can be executed with a parameter, allowing for conditional execution.
/// </summary>
/// <typeparam name="TParameter">The type of the parameter used when executing the asynchronous command.</typeparam>
public class BindingCommandAsync<TParameter> : BindingCommandBase<TParameter>, IBindingCommandAsync<TParameter>
{
    /// <summary>
    /// The field that stores the execute value.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly Func<TParameter, TaskEx> execute;

    /// <summary>Optional predicate evaluated against the command parameter.</summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly Func<TParameter, bool>? canExecute;

    /// <summary>
    /// Initializes a new instance of the BindingCommandAsync class with specified execution and conditional execution
    /// logic.
    /// </summary>
    /// <param name="execute">Defines the action to be performed asynchronously when the command is invoked.</param>
    /// <param name="canExecute">Specifies a function that determines whether the command can be executed based on certain conditions.</param>
    /// <exception cref="ArgumentNullException">Thrown when the action to be performed is not provided.</exception>
    public BindingCommandAsync(Func<TParameter, TaskEx> execute, Func<TParameter, bool>? canExecute = null)
    {
        this.execute = execute ?? throw new ArgumentNullException(nameof(execute));
        this.canExecute = canExecute;
    }

    /// <summary>
    /// Determines whether the command can execute for the supplied parameter.
    /// </summary>
    /// <param name="target">The parameter to evaluate with the optional execution predicate.</param>
    /// <returns><see langword="true"/> when no predicate is configured or the predicate accepts the parameter; otherwise, <see langword="false"/>.</returns>
    internal override bool CanExecuteInternal(TParameter target)
    {
        return canExecute?.Invoke(target) ?? true;
    }

    /// <summary>
    /// Executes the configured asynchronous operation with the supplied parameter.
    /// </summary>
    /// <param name="target">The parameter passed to the execution delegate.</param>
    /// <returns>The task returned by the execution delegate.</returns>
    internal override TaskEx ExecuteInternalAsync(TParameter target)
    {
        return execute(target);
    }

    /// <summary>
    /// Determines whether the command can execute for the supplied parameter.
    /// </summary>
    /// <param name="parameter">The parameter to evaluate.</param>
    /// <returns><see langword="true"/> when the command is not executing and the parameter passes its predicate; otherwise, <see langword="false"/>.</returns>
    public bool CanExecute(TParameter parameter)
    {
        return !IsExecuting && CanExecuteInternal(parameter);
    }

    /// <summary>
    /// Executes the asynchronous command operation with the supplied parameter.
    /// </summary>
    /// <param name="parameter">The parameter passed to the execution delegate.</param>
    /// <returns>The task returned by the execution delegate.</returns>
    public TaskEx ExecuteAsync(TParameter parameter)
    {
        return ExecuteInternalAsync(parameter);
    }

    /// <summary>
    /// Converts a function that takes a parameter and returns a task into a BindingCommandAsync instance.
    /// </summary>
    /// <param name="commandAction">The function that will be executed asynchronously with a specified parameter.</param>
    /// <returns>A command wrapping the supplied asynchronous function.</returns>
    public static implicit operator BindingCommandAsync<TParameter>(Func<TParameter, TaskEx> commandAction)
    {
        return new BindingCommandAsync<TParameter>(commandAction);
    }
}
