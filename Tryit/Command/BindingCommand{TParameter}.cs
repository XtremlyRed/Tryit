using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace Tryit;

/// <summary>
/// Defines a command interface that can execute and check if it can execute based on a parameter.
/// </summary>
/// <typeparam name="TParameter">Specifies the type of parameter used to determine command execution eligibility and to execute the command.</typeparam>
public interface IBindingCommand<in TParameter> : ICommand
{
    /// <summary>
    /// Determines if a command can be executed based on the provided input.
    /// </summary>
    /// <param name="parameter">The input used to evaluate the command's executability.</param>
    /// <returns>Returns true if the command can be executed; otherwise, false.</returns>
    bool CanExecute(TParameter parameter);

    /// <summary>
    /// Executes a process using the provided input.
    /// </summary>
    /// <param name="parameter">The input used to carry out the execution of the process.</param>
    void Execute(TParameter parameter);

    /// <summary>
    /// Indicates whether a process is currently executing. Returns true if executing, otherwise false.
    /// </summary>
    bool IsExecuting { get; }
}

/// <summary>
/// Represents a command that can be executed with a parameter of a specified type. It supports execution and validation
/// of the command's ability to execute.
/// </summary>
/// <typeparam name="TParameter">Specifies the type of the parameter that the command will accept when executed.</typeparam>
public class BindingCommand<TParameter> : BindingCommandBase<TParameter>, ICommand, IBindingCommand<TParameter>
{
    /// <summary>
    /// The field that stores the execute value.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly Action<TParameter> execute;

    /// <summary>Optional predicate evaluated against the command parameter.</summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly Func<TParameter, bool>? canExecute;

    /// <summary>
    /// Initializes a new instance of the BindingCommand class, allowing execution of a specified action with an optional
    /// condition.
    /// </summary>
    /// <param name="execute">Specifies the action to be performed when the command is executed.</param>
    /// <param name="canExecute">Defines a condition that determines whether the command can be executed.</param>
    /// <exception cref="ArgumentNullException">Thrown when the action to be executed is null.</exception>
    public BindingCommand(Action<TParameter> execute, Func<TParameter, bool>? canExecute = null)
    {
        this.execute = execute ?? throw new ArgumentNullException(nameof(execute));
        this.canExecute = canExecute;
    }

    /// <summary>
    /// Determines whether the command can execute for the supplied parameter.
    /// </summary>
    /// <param name="parameter">The parameter to evaluate.</param>
    /// <returns><see langword="true"/> when the command is not executing and the parameter passes its predicate; otherwise, <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool CanExecute(TParameter parameter)
    {
        return !IsExecuting && CanExecuteInternal(parameter);
    }

    /// <summary>
    /// Executes the configured action with the supplied parameter.
    /// </summary>
    /// <param name="parameter">The parameter passed to the execution action.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Execute(TParameter parameter)
    {
        execute(parameter);
    }

    /// <summary>
    /// Determines whether the command can execute for the supplied parameter.
    /// </summary>
    /// <param name="target">The parameter to evaluate with the optional execution predicate.</param>
    /// <returns><see langword="true"/> when no predicate is configured or the predicate accepts the parameter; otherwise, <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal override bool CanExecuteInternal(TParameter target)
    {
        return canExecute?.Invoke(target) ?? true;
    }

    /// <summary>
    /// Executes the action synchronously and returns a completed task for the binding infrastructure.
    /// </summary>
    /// <param name="target">The parameter passed to <see cref="Execute(TParameter)"/>.</param>
    /// <returns>A completed task after the action has executed.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal override TaskEx ExecuteInternalAsync(TParameter target)
    {
        Execute(target);
        return TaskEx.CompletedTask;
    }

    /// <summary>
    /// Converts an action that takes a parameter into a BindingCommand that can be used for binding in a UI context.
    /// </summary>
    /// <param name="commandAction">An action that defines the logic to execute when the command is invoked.</param>
    /// <returns>A command wrapping the supplied action.</returns>
    public static implicit operator BindingCommand<TParameter>(Action<TParameter> commandAction)
    {
        return new BindingCommand<TParameter>(commandAction);
    }
}
