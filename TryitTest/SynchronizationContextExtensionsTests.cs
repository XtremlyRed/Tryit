using System.Collections.Concurrent;

namespace TryitTest;

[TestClass]
[DoNotParallelize]
public class SynchronizationContextExtensionsTests
{
    private sealed class TestSynchronizationContext : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];
        private readonly Thread _thread;
        private readonly ManualResetEventSlim _started = new(false);
        private volatile bool _disposed;

        public int ContextThreadId { get; private set; }

        public TestSynchronizationContext()
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "TestSynchronizationContextThread" };
            _thread.Start();
            _started.Wait(TimeSpan.FromSeconds(3));
        }

        private void Run()
        {
            ContextThreadId = Thread.CurrentThread.ManagedThreadId;
            _started.Set();

            try
            {
                foreach ((SendOrPostCallback Callback, object? State) in _queue.GetConsumingEnumerable())
                {
                    Callback(State);
                }
            }
            catch (ObjectDisposedException)
            {
                // The context may be disposed while a callback is unwinding.
            }
        }

        public override void Post(SendOrPostCallback d, object? state)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                _queue.Add((d, state));
            }
            catch (InvalidOperationException)
            {
                // The context was completed concurrently with posting.
            }
        }

        public void Dispose()
        {
            _disposed = true;
            _queue.CompleteAdding();
            _thread.Join(TimeSpan.FromSeconds(3));
            _started.Dispose();
            _queue.Dispose();
        }
    }

    private static async Task AwaitWithTimeout(Task task, int milliseconds = 5000)
    {
        Task completed = await Task.WhenAny(task, Task.Delay(milliseconds));
        Assert.AreSame(task, completed, "Operation timed out.");
        await task;
    }

    private sealed class QueuedContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> queue = new();

        public override void Post(SendOrPostCallback callback, object? state)
        {
            queue.Enqueue((callback, state));
        }

        public void RunOne()
        {
            (SendOrPostCallback? callback, object? state) = queue.Dequeue();
            callback(state);
        }
    }

    private sealed class ThrowingContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback callback, object? state)
        {
            throw new InvalidOperationException("post failed");
        }
    }

    [ThreadStatic]
    private static bool inPostedCallback;

    [TestMethod]
    public void Post_Action_ShouldExecuteOnContextThread()
    {
        using var context = new TestSynchronizationContext();
        var mre = new ManualResetEventSlim(false);
        var invoked = false;
        var threadId = -1;

        context.Post(() =>
        {
            invoked = true;
            threadId = Thread.CurrentThread.ManagedThreadId;
            mre.Set();
        });

        Assert.IsTrue(mre.Wait(TimeSpan.FromSeconds(3)));
        Assert.IsTrue(invoked);
        Assert.AreEqual(context.ContextThreadId, threadId);
    }

    [TestMethod]
    public void Post_T1_ShouldPassParameter_AndExecuteOnContextThread()
    {
        using var context = new TestSynchronizationContext();
        var mre = new ManualResetEventSlim(false);
        var captured = "";
        var threadId = -1;

        context.Post("hello", value =>
        {
            captured = value;
            threadId = Thread.CurrentThread.ManagedThreadId;
            mre.Set();
        });

        Assert.IsTrue(mre.Wait(TimeSpan.FromSeconds(3)));
        Assert.AreEqual("hello", captured);
        Assert.AreEqual(context.ContextThreadId, threadId);
    }

    [TestMethod]
    public void Post_T1T2_ShouldPassParameters_AndExecuteOnContextThread()
    {
        using var context = new TestSynchronizationContext();
        var mre = new ManualResetEventSlim(false);
        var sum = 0;
        var threadId = -1;

        context.Post(2, 3, (a, b) =>
        {
            sum = a + b;
            threadId = Thread.CurrentThread.ManagedThreadId;
            mre.Set();
        });

        Assert.IsTrue(mre.Wait(TimeSpan.FromSeconds(3)));
        Assert.AreEqual(5, sum);
        Assert.AreEqual(context.ContextThreadId, threadId);
    }

    [TestMethod]
    public async Task PostAsync_InvokesOnContextThread_AndPassesParameters()
    {
        using var context = new TestSynchronizationContext();
        var threadIds = new int[3];
        var result = "";
        await context.PostAsync(() => { threadIds[0] = Environment.CurrentManagedThreadId; return ValueTask.CompletedTask; }).Task.WaitAsync(TimeSpan.FromSeconds(5));
        await context.PostAsync("abc", value => { result = value; threadIds[1] = Environment.CurrentManagedThreadId; return ValueTask.CompletedTask; }).Task.WaitAsync(TimeSpan.FromSeconds(5));
        await context.PostAsync(7, 8, (a, b) => { result += a * b; threadIds[2] = Environment.CurrentManagedThreadId; return ValueTask.CompletedTask; }).Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual("abc56", result);
        CollectionAssert.AreEqual(new[] { context.ContextThreadId, context.ContextThreadId, context.ContextThreadId }, threadIds);
    }

    [TestMethod]
    public async Task PostAsync_FuncTask_ShouldAwaitInnerTask()
    {
        using var context = new TestSynchronizationContext();
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        Task running = context
            .PostAsync(async () =>
            {
                entered.SetResult(true);
                await gate.Task;
            })
            .Task;

        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsFalse(running.IsCompleted, "Returned task should wait for inner task completion.");

        gate.SetResult(true);
        await AwaitWithTimeout(running);
    }

    [TestMethod]
    public async Task PostAsync_FuncTask_T1_ShouldPassParameter_AndAwait()
    {
        using var context = new TestSynchronizationContext();
        var entered = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        Task running = context
            .PostAsync("param", async p =>
            {
                entered.SetResult(p);
                await gate.Task;
            })
            .Task;

        Assert.AreEqual("param", await entered.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.IsFalse(running.IsCompleted);

        gate.SetResult(true);
        await AwaitWithTimeout(running);
    }

    [TestMethod]
    public async Task PostAsync_FuncTask_T1T2_ShouldPassParameters_AndAwait()
    {
        using var context = new TestSynchronizationContext();
        var entered = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        Task running = context
            .PostAsync(4, 5, async (a, b) =>
            {
                entered.SetResult(a + b);
                await gate.Task;
            })
            .Task;

        Assert.AreEqual(9, await entered.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.IsFalse(running.IsCompleted);

        gate.SetResult(true);
        await AwaitWithTimeout(running);
    }

    [TestMethod]
    public void NullContext_ForPostOverloads_ShouldThrowArgumentNullException()
    {
        SynchronizationContext? context = null;

        Assert.ThrowsException<ArgumentNullException>(() => context!.Post(() => { }));
        Assert.ThrowsException<ArgumentNullException>(() => context!.Post(1, _ => { }));
        Assert.ThrowsException<ArgumentNullException>(() => context!.Post(1, 2, (_, _) => { }));
    }

    [TestMethod]
    public void NullContext_ForPostAsyncOverloads_ShouldThrowArgumentNullException()
    {
        SynchronizationContext? context = null;
        Assert.ThrowsException<ArgumentNullException>(() => context!.PostAsync(() => ValueTask.CompletedTask));
        Assert.ThrowsException<ArgumentNullException>(() => context!.PostAsync(1, _ => ValueTask.CompletedTask));
        Assert.ThrowsException<ArgumentNullException>(() => context!.PostAsync(1, 2, (_, _) => ValueTask.CompletedTask));
    }

    [TestMethod]
    public void NullAction_ForPostOverloads_ShouldThrowArgumentNullException()
    {
        using var context = new TestSynchronizationContext();

        Assert.ThrowsException<ArgumentNullException>(() => context.Post(null!));
        Assert.ThrowsException<ArgumentNullException>(() => context.Post(1, null!));
        Assert.ThrowsException<ArgumentNullException>(() => context.Post(1, 2, null!));
    }

    [TestMethod]
    public void NullAction_ForPostAsyncOverloads_ShouldThrowArgumentNullException()
    {
        using var context = new TestSynchronizationContext();
        Assert.ThrowsException<ArgumentNullException>(() => context.PostAsync((Func<ValueTask>)null!));
        Assert.ThrowsException<ArgumentNullException>(() => context.PostAsync(1, (Func<int, ValueTask>)null!));
        Assert.ThrowsException<ArgumentNullException>(() => context.PostAsync(1, 2, (Func<int, int, ValueTask>)null!));
    }

    [TestMethod]
    public async Task PostAsync_PropagatesSynchronousAndAsynchronousDelegateExceptions()
    {
        var context = new QueuedContext();
        var synchronous = context.PostAsync(() => throw new InvalidOperationException("synchronous")).Task;
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var asynchronous = context.PostAsync(async () => { await gate.Task; throw new InvalidOperationException("asynchronous"); }).Task;
        context.RunOne();
        context.RunOne();
        Assert.IsFalse(asynchronous.IsCompleted);
        gate.SetResult(true);
        var first = await Assert.ThrowsExceptionAsync<InvalidOperationException>(async () => await synchronous.WaitAsync(TimeSpan.FromSeconds(5)));
        var second = await Assert.ThrowsExceptionAsync<InvalidOperationException>(async () => await asynchronous.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.AreEqual("synchronous", first.Message);
        Assert.AreEqual("asynchronous", second.Message);
    }

    [TestMethod]
    public void Post_WhenDelegateThrows_PropagatesOnTheContext()
    {
        var context = new QueuedContext();
        context.Post(1, 2, (int first, int second) => throw new InvalidOperationException($"{first + second}"));

        InvalidOperationException exception = Assert.ThrowsException<InvalidOperationException>(context.RunOne);
        Assert.AreEqual("3", exception.Message);
    }

    [TestMethod]
    public async Task PostAsync_CompletionDoesNotRunContinuationInlineOnContext()
    {
        var context = new QueuedContext();
        Task operation = context.PostAsync(() => ValueTask.CompletedTask).Task;
        Task<bool> continuation = operation.ContinueWith(_ => inPostedCallback, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

        inPostedCallback = true;
        try
        {
            context.RunOne();
        }
        finally
        {
            inPostedCallback = false;
        }

        Assert.IsFalse(await continuation.WaitAsync(TimeSpan.FromSeconds(5)));
        await operation.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [TestMethod]
    public async Task PostAsync_DelegateRetainsContextAcrossAwait()
    {
        var context = new QueuedContext();
        SynchronizationContext? before = null;
        SynchronizationContext? after = null;
        Task operation = context
            .PostAsync(async () =>
            {
                before = SynchronizationContext.Current;
                await Task.Yield();
                after = SynchronizationContext.Current;
            })
            .Task;

        SynchronizationContext? original = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            context.RunOne();
            Assert.IsFalse(operation.IsCompleted);
            context.RunOne();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(original);
        }

        await operation.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreSame(context, before);
        Assert.AreSame(context, after);
    }

    [TestMethod]
    public void PostAsync_WhenPostingFails_PropagatesFailure()
    {
        var context = new ThrowingContext();
        var exception = Assert.ThrowsException<InvalidOperationException>(() => context.PostAsync(() => ValueTask.CompletedTask));
        Assert.AreEqual("post failed", exception.Message);
    }

    [TestMethod]
    public async Task PostAsync_CanceledDelegate_ProducesCanceledOperation()
    {
        var context = new QueuedContext();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Task operation = context.PostAsync(() => new ValueTask(Task.FromCanceled(cancellation.Token))).Task;

        context.RunOne();
        try
        {
            await operation.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Fail("Expected cancellation.");
        }
        catch (OperationCanceledException exception)
        {
            Assert.IsTrue(operation.IsCanceled);
            Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        }
    }
}
