using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace Tryit;

/// <summary>
/// An abstract class that implements ICommand and INotifyPropertyChanged for command binding with a specified input
/// type.
/// </summary>
/// <typeparam name="T">Represents the type of input that influences the command's executability and execution.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class BindingCommandBase<T> : ICommand
{
    /// <summary>Atomic execution flag: zero when idle and one while a command is active.</summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private int executionState;

    /// <summary>
    /// Indicates whether a process is currently executing.
    /// </summary>
    public bool IsExecuting => Volatile.Read(ref executionState) != 0;

    /// <summary>Atomically starts execution if the command is idle.</summary>
    /// <returns>True if execution was started; false if another execution is active.</returns>
    private bool TryBeginExecution()
    {
        return Interlocked.CompareExchange(ref executionState, 1, 0) == 0;
    }

    /// <summary>Atomically clears the command execution flag.</summary>
    private void EndExecution()
    {
        Interlocked.Exchange(ref executionState, 0);
    }

    /// <summary>
    /// Raises the CanExecuteChanged event, notifying that the ability to execute a command may have changed. This allows
    /// UI elements to update their enabled state.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    private void RaiseCanExecuteChanged()
    {
        EventHandler? handler = CanExecuteChanged;
        handler?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// An event that occurs when the ability of a command to execute changes. It allows subscribers to be notified when
    /// the command's execution status updates.
    /// </summary>
    public event EventHandler? CanExecuteChanged;

    /// <summary>
    /// Determines if a command can be executed based on the provided input.
    /// </summary>
    /// <param name="parameter">An optional input that may influence the command's executability.</param>
    /// <returns>A boolean indicating whether the command can be executed.</returns>
    bool ICommand.CanExecute(object? parameter)
    {
        if (IsExecuting)
        {
            return false;
        }

        T param = ParameterParser(ref parameter!);

        return CanExecuteInternal(param);
    }

    /// <summary>Executes through the binding interface, preventing concurrent execution and reporting exceptions.</summary>
    /// <param name="parameter">The binding value, converted to the command parameter type or its default value.</param>
    async void ICommand.Execute(object? parameter)
    {
        T param = ParameterParser(ref parameter!);

        await InnerExecuteAsync(this, param);

        static async TaskEx InnerExecuteAsync(BindingCommandBase<T> binding, T param)
        {
            if (!binding.TryBeginExecution())
            {
                return;
            }

            try
            {
                binding.RaiseCanExecuteChanged();
                await binding.ExecuteInternalAsync(param);
            }
            catch (Exception ex)
            {
                if (BindingCommandHelper.TryCommandExceptionHandler(ex) == false)
                {
                    throw;
                }
            }
            finally
            {
                binding.EndExecution();
                binding.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>
    /// Converts an object supplied by the command binding to the command parameter type.
    /// </summary>
    /// <param name="parameter">The binding parameter to convert; on return, this value is unchanged.</param>
    /// <returns>The parameter when it is compatible with <typeparamref name="T"/>; otherwise, the default value of <typeparamref name="T"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal T ParameterParser(ref object parameter)
    {
        T param = parameter is T target ? target : default!;
        return param;
    }

    /// <summary>
    /// Determines whether the command can execute for the specified typed parameter.
    /// </summary>
    /// <param name="target">The typed parameter to evaluate.</param>
    /// <returns><see langword="true"/> when the command can execute; otherwise, <see langword="false"/>.</returns>
    internal abstract bool CanExecuteInternal(T target);

    /// <summary>
    /// Executes the command asynchronously for the specified typed parameter.
    /// </summary>
    /// <param name="target">The typed parameter used for execution.</param>
    /// <returns>A task representing the command execution.</returns>
    internal abstract TaskEx ExecuteInternalAsync(T target);
}

/// <summary>
/// Provides shared storage and handling for global binding-command exceptions.
/// </summary>
internal static class BindingCommandHelper
{
    /// <summary>
    /// Holds a callback action for handling exceptions in global commands. It is marked as internal and not visible in
    /// the debugger or editor.
    /// </summary>
    internal static Action<Exception>? globalCommandExceptionCallback;

    /// <summary>
    /// Passes an exception to the globally registered command exception callback, if one exists.
    /// </summary>
    /// <param name="ex">The exception raised while executing a command.</param>
    /// <returns><see langword="true"/> when a global callback handled the exception; otherwise, <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryCommandExceptionHandler(Exception ex)
    {
        if (globalCommandExceptionCallback is not null)
        {
            globalCommandExceptionCallback.Invoke(ex);

            return true;
        }

        return false;
    }
}
