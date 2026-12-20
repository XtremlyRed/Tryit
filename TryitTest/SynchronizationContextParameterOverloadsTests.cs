using System.Collections.Generic;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace TryitTest;

[TestClass]
public class SynchronizationContextParameterOverloadsTests
{
    private sealed class QueuedContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> queue = new();

        public override void Post(SendOrPostCallback callback, object? state) => queue.Enqueue((callback, state));

        public object? PeekState() => queue.Peek().State;

        public void RunOne()
        {
            var (callback, state) = queue.Dequeue();
            callback(state);
        }
    }

    [TestMethod]
    public void Post_AllParameterCounts_PreserveArgumentsAndQueue()
    {
        var context = new QueuedContext();
        var results = new List<string>();
        context.Post(1, "2", (int a, string b) => results.Add($"{a}{b}"));
        context.Post(1, "2", 3, (int a, string b, int c) => results.Add($"{a}{b}{c}"));
        context.Post(1, "2", 3, 4, (int a, string b, int c, int d) => results.Add($"{a}{b}{c}{d}"));
        context.Post(1, "2", 3, 4, 5, (int a, string b, int c, int d, int e) => results.Add($"{a}{b}{c}{d}{e}"));
        context.Post(1, "2", 3, 4, 5, 6, (int a, string b, int c, int d, int e, int f) => results.Add($"{a}{b}{c}{d}{e}{f}"));
        context.Post(1, "2", 3, 4, 5, 6, 7, (int a, string b, int c, int d, int e, int f, int g) => results.Add($"{a}{b}{c}{d}{e}{f}{g}"));

        Assert.AreEqual(0, results.Count);
        for (var i = 0; i < 6; i++) context.RunOne();
        CollectionAssert.AreEqual(new[] { "12", "123", "1234", "12345", "123456", "1234567" }, results);
    }

    [TestMethod]
    public async Task PostAsync_AllParameterCounts_PreserveArgumentsAndAwaitDelegate()
    {
        var context = new QueuedContext();
        var results = new List<string>();
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var operations = new[]
        {
            context.PostAsync(1, "2", async (int a, string b) => { results.Add($"{a}{b}"); await release.Task; }).AsTask(),
            context.PostAsync(1, "2", 3, async (int a, string b, int c) => { results.Add($"{a}{b}{c}"); await release.Task; }).AsTask(),
            context.PostAsync(1, "2", 3, 4, async (int a, string b, int c, int d) => { results.Add($"{a}{b}{c}{d}"); await release.Task; }).AsTask(),
            context.PostAsync(1, "2", 3, 4, 5, async (int a, string b, int c, int d, int e) => { results.Add($"{a}{b}{c}{d}{e}"); await release.Task; }).AsTask(),
            context.PostAsync(1, "2", 3, 4, 5, 6, async (int a, string b, int c, int d, int e, int f) => { results.Add($"{a}{b}{c}{d}{e}{f}"); await release.Task; }).AsTask(),
            context.PostAsync(1, "2", 3, 4, 5, 6, 7, async (int a, string b, int c, int d, int e, int f, int g) => { results.Add($"{a}{b}{c}{d}{e}{f}{g}"); await release.Task; }).AsTask()
        };

        Assert.AreEqual(0, results.Count);
        for (var i = 0; i < operations.Length; i++) context.RunOne();
        CollectionAssert.AreEqual(new[] { "12", "123", "1234", "12345", "123456", "1234567" }, results);
        foreach (var operation in operations) Assert.IsFalse(operation.IsCompleted);
        release.SetResult(true);
        await Task.WhenAll(operations).WaitAsync(TimeSpan.FromSeconds(5));
    }

    [TestMethod]
    public async Task PostAsync_SevenParameters_PropagatesDelegateFailure()
    {
        var context = new QueuedContext();
        var operation = context.PostAsync(1, 2, 3, 4, 5, 6, 7,
            (int a, int b, int c, int d, int e, int f, int g) => new ValueTask(Task.FromException(new InvalidOperationException("failed")))).AsTask();
        context.RunOne();
        var error = await Assert.ThrowsExceptionAsync<InvalidOperationException>(async () => await operation.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.AreEqual("failed", error.Message);
    }

    [TestMethod]
    public async Task SevenParameters_PostsOriginalDelegatesDirectly()
    {
        var context = new QueuedContext();
        Action<int, int, int, int, int, int, int> action = (_, _, _, _, _, _, _) => { };
        context.Post(1, 2, 3, 4, 5, 6, 7, action);
        var syncState = (System.Runtime.CompilerServices.ITuple)context.PeekState()!;
        Assert.AreEqual(8, syncState.Length);
        Assert.AreSame(action, syncState[0]);
        context.RunOne();

        Func<int, int, int, int, int, int, int, ValueTask> asyncAction = (_, _, _, _, _, _, _) => ValueTask.CompletedTask;
        var operation = context.PostAsync(1, 2, 3, 4, 5, 6, 7, asyncAction).AsTask();
        var asyncState = (System.Runtime.CompilerServices.ITuple)context.PeekState()!;
        Assert.AreEqual(9, asyncState.Length);
        Assert.AreSame(asyncAction, asyncState[0]);
        context.RunOne();
        await operation.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [TestMethod]
    public async Task NullDelegates_AreRejected()
    {
        var context = new QueuedContext();
        Assert.ThrowsException<ArgumentNullException>(() => context.Post(1, 2, 3, 4, 5, 6, 7, (Action<int, int, int, int, int, int, int>)null!));
        await Assert.ThrowsExceptionAsync<ArgumentNullException>(async () => await context.PostAsync(1, 2, 3, 4, 5, 6, 7, (Func<int, int, int, int, int, int, int, ValueTask>)null!));
    }
}
