using System.Windows.Input;
using Tryit;

namespace TryitTest.Command;

[TestClass]
[DoNotParallelize]
public class BindingCommandAsyncTests
{
    [TestMethod]
    public void NullDelegates_ThrowArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new BindingCommandAsync(null!));
        Assert.ThrowsException<ArgumentNullException>(() => new BindingCommandAsync<int>(null!));
    }

    [TestMethod]
    public async Task ICommandExecute_TracksAsyncExecutionUntilCompletion()
    {
        TaskCompletionSource<bool> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        BindingCommandAsync command = new(async () =>
        {
            started.TrySetResult(true);
            await release.Task;
        });
        int changes = 0;
        command.CanExecuteChanged += (_, _) =>
        {
            changes++;
            if (!command.IsExecuting)
            {
                finished.TrySetResult(true);
            }
        };

        ((ICommand)command).Execute(null);
        await started.Task;
        bool isExecuting = command.IsExecuting;
        bool canExecute = command.CanExecute();

        release.SetResult(true);
        await finished.Task;
        Assert.IsTrue(isExecuting);
        Assert.IsFalse(canExecute);
        Assert.IsFalse(command.IsExecuting);
        Assert.IsTrue(command.CanExecute());
        Assert.AreEqual(2, changes);
    }

    [TestMethod]
    public async Task ICommandExecute_IgnoresExecutionAttemptsWhileAlreadyRunning()
    {
        TaskCompletionSource<bool> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int executionCount = 0;
        BindingCommandAsync command = new(async () =>
        {
            Interlocked.Increment(ref executionCount);
            started.TrySetResult(true);
            await release.Task;
        });
        command.CanExecuteChanged += (_, _) =>
        {
            if (!command.IsExecuting)
            {
                finished.TrySetResult(true);
            }
        };

        ((ICommand)command).Execute(null);
        await started.Task;
        ((ICommand)command).Execute(null);
        Assert.AreEqual(1, executionCount);
        Assert.IsTrue(command.IsExecuting);

        release.SetResult(true);
        await finished.Task;
        Assert.IsFalse(command.IsExecuting);

        TaskCompletionSource<bool> genericStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> genericRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> genericFinished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int genericExecutionCount = 0;
        BindingCommandAsync<int> genericCommand = new(async parameter =>
        {
            Interlocked.Increment(ref genericExecutionCount);
            Assert.AreEqual(1, parameter);
            genericStarted.TrySetResult(true);
            await genericRelease.Task;
        });
        genericCommand.CanExecuteChanged += (_, _) =>
        {
            if (!genericCommand.IsExecuting)
            {
                genericFinished.TrySetResult(true);
            }
        };

        ((ICommand)genericCommand).Execute(1);
        await genericStarted.Task;
        ((ICommand)genericCommand).Execute(2);
        Assert.AreEqual(1, genericExecutionCount);

        genericRelease.SetResult(true);
        await genericFinished.Task;
        Assert.IsFalse(genericCommand.IsExecuting);
    }

    [TestMethod]
    public async Task AsyncExecuteAsync_DirectCall_BypassesICommandExecutionStateAdapter()
    {
        TaskCompletionSource<bool> release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        BindingCommandAsync command = new(async () => await release.Task);

        var execution = command.ExecuteAsync();
        bool isExecuting = command.IsExecuting;
        bool canExecute = command.CanExecute();

        release.SetResult(true);
        await execution;

        Assert.IsFalse(isExecuting, "Direct ExecuteAsync should not enter the ICommand execution-state adapter.");
        Assert.IsTrue(canExecute, "Direct ExecuteAsync should leave the ICommand adapter's CanExecute state unchanged.");
        Assert.IsFalse(command.IsExecuting);
    }

    [TestMethod]
    public async Task GenericAsyncExecuteAsync_DirectCall_BypassesICommandExecutionStateAdapter()
    {
        TaskCompletionSource<bool> release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        BindingCommandAsync<int> command = new(async _ => await release.Task);

        var execution = command.ExecuteAsync(1);
        bool isExecuting = command.IsExecuting;
        bool canExecute = command.CanExecute(1);

        release.SetResult(true);
        await execution;

        Assert.IsFalse(isExecuting, "Direct ExecuteAsync should not enter the ICommand execution-state adapter.");
        Assert.IsTrue(canExecute, "Direct ExecuteAsync should leave the ICommand adapter's CanExecute state unchanged.");
        Assert.IsFalse(command.IsExecuting);
    }

    [TestMethod]
    public async Task ICommandExecute_UsesGlobalExceptionHandlerAndResetsState()
    {
        InvalidOperationException expected = new("command failure");
        Exception? receivedException = null;
        BindingCommand.SetGlobalCommandExceptionCallback(exception => receivedException = exception);
        BindingCommandAsync command = new(async () => await Task.FromException(expected));

        ((ICommand)command).Execute(null);
        await Task.Yield();

        Assert.AreSame(expected, receivedException);
        Assert.IsFalse(command.IsExecuting);
    }

    [TestMethod]
    public async Task AsyncExecuteAsync_DirectCall_PropagatesException()
    {
        InvalidOperationException expected = new("failure");
        BindingCommandAsync command = new(async () => await Task.FromException(expected));

        InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(async () => await command.ExecuteAsync());

        Assert.AreSame(expected, exception);
    }

    [TestMethod]
    public async Task GenericAsyncCommand_UsesGlobalExceptionHandlerAndResetsState()
    {
        InvalidOperationException expected = new("failure");
        Exception? received = null;
        BindingCommand.SetGlobalCommandExceptionCallback(ex => received = ex);
        try
        {
            BindingCommandAsync<int> command = new(_ => ValueTask.FromException(expected));
            ((ICommand)command).Execute(1);
            Assert.AreSame(expected, received);
            Assert.IsFalse(command.IsExecuting);
        }
        finally
        {
            BindingCommand.SetGlobalCommandExceptionCallback(null!);
        }
    }
}
