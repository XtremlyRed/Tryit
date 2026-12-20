using System.Collections.Concurrent;
using Tryit;

namespace TryitTest;

[TestClass]
public class EventManagerTests
{
    [TestMethod]
    public async Task Manager_ConcurrentLookup_ReturnsSingleInstancePerType()
    {
        var manager = new EventManager();
        var results = await Task.WhenAll(Enumerable.Range(0, 100).Select(_ => Task.Run(() => (manager.GetEvent<int>(), manager.GetAsyncEvent<int>()))));
        foreach (var result in results)
        {
            Assert.AreSame(results[0].Item1, result.Item1);
            Assert.AreSame(results[0].Item2, result.Item2);
        }
        Assert.AreNotSame<object>(manager.GetEvent<int>(), manager.GetEvent<string>());
    }

    [TestMethod]
    public async Task ConcurrentSubscribeAndUnsubscribe_DoesNotLoseHandlers()
    {
        var source = new Event<int>();
        var calls = 0;
        var tokens = await Task.WhenAll(Enumerable.Range(0, 200).Select(_ => Task.Run(() =>
            source.Subscribe("channel", _ => Interlocked.Increment(ref calls), EventThreadPolicy.PublishThread))));
        source.Publish("channel", 1);
        Assert.AreEqual(200, calls);
        await Task.WhenAll(tokens.Select(token => Task.Run(() => { token.Unsubscribe(); token.Dispose(); })));
        source.Publish("channel", 1);
        Assert.AreEqual(200, calls);
    }

    [TestMethod]
    public async Task AsyncConcurrentSubscriptions_DoNotLoseHandlers()
    {
        var source = new AsyncEvent<int>();
        var calls = 0;
        var tokens = await Task.WhenAll(Enumerable.Range(0, 100).Select(_ => Task.Run(() =>
            source.Subscribe("channel", _ => { Interlocked.Increment(ref calls); return Task.CompletedTask; }, EventThreadPolicy.PublishThread))));
        await source.PublishAsync("channel", 1);
        Assert.AreEqual(100, calls);
        await Task.WhenAll(tokens.Select(token => Task.Run(token.Unsubscribe)));
        await source.PublishAsync("channel", 1);
        Assert.AreEqual(100, calls);
    }

    [TestMethod]
    public async Task ConcurrentChannelChurn_KeepsActiveSubscriptionsVisible()
    {
        var sync = new Event<int>();
        var asyncSource = new AsyncEvent<int>();
        var syncCalls = new int[8];
        var asyncCalls = new int[8];
        await Task.WhenAll(Enumerable.Range(0, syncCalls.Length).Select(id => Task.Run(async () =>
        {
            for (var i = 0; i < 250; i++)
            {
                using var syncToken = sync.Subscribe("channel", value =>
                {
                    if (value == id) Interlocked.Increment(ref syncCalls[id]);
                }, EventThreadPolicy.PublishThread);
                using var asyncToken = asyncSource.Subscribe("channel", value =>
                {
                    if (value == id) Interlocked.Increment(ref asyncCalls[id]);
                    return Task.CompletedTask;
                }, EventThreadPolicy.PublishThread);
                sync.Publish("channel", id);
                await asyncSource.PublishAsync("channel", id);
            }
        })));
        CollectionAssert.AreEqual(Enumerable.Repeat(250, syncCalls.Length).ToArray(), syncCalls);
        CollectionAssert.AreEqual(Enumerable.Repeat(250, asyncCalls.Length).ToArray(), asyncCalls);
    }

    [TestMethod]
    public void DuplicateSubscriptions_RemoveExactTokenAndSnapshotIsStable()
    {
        var source = new Event<int>();
        var calls = new List<string>();
        Action<int> duplicate = _ => calls.Add("duplicate");
        using var first = source.Subscribe(duplicate, EventThreadPolicy.PublishThread);
        using var middle = source.Subscribe(_ => calls.Add("middle"), EventThreadPolicy.PublishThread);
        var last = source.Subscribe(duplicate, EventThreadPolicy.PublishThread);
        last.Unsubscribe();
        source.Publish(1);
        CollectionAssert.AreEqual(new[] { "middle", "duplicate" }, calls);

        calls.Clear();
        using var remover = source.Subscribe(_ => { calls.Add("remover"); first.Unsubscribe(); middle.Unsubscribe(); }, EventThreadPolicy.PublishThread);
        source.Publish(1);
        CollectionAssert.AreEqual(new[] { "remover", "middle", "duplicate" }, calls);
        calls.Clear();
        source.Publish(1);
        CollectionAssert.AreEqual(new[] { "remover" }, calls);
    }

    [TestMethod]
    public async Task AsyncNewThread_IsAwaitedAndPropagatesFailure()
    {
        var source = new AsyncEvent<int>();
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var token = source.Subscribe(async _ =>
        {
            started.SetResult(true);
            await release.Task;
            throw new InvalidOperationException("failure");
        }, EventThreadPolicy.NewThread);
        var publishing = source.PublishAsync(1).AsTask();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsFalse(publishing.IsCompleted);
        release.SetResult(true);
        var error = await Assert.ThrowsExceptionAsync<InvalidOperationException>(async () => await publishing);
        Assert.AreEqual("failure", error.Message);
    }

    [TestMethod]
    public async Task AsyncPublish_UsesSnapshotAndStopsOnFailure()
    {
        var source = new AsyncEvent<int>();
        var calls = new List<string>();
        var first = source.Subscribe(_ => { calls.Add("first"); return Task.CompletedTask; }, EventThreadPolicy.PublishThread);
        using var second = source.Subscribe(_ => { calls.Add("second"); first.Unsubscribe(); return Task.CompletedTask; }, EventThreadPolicy.PublishThread);
        await source.PublishAsync(1);
        CollectionAssert.AreEqual(new[] { "second", "first" }, calls);
        calls.Clear();
        await source.PublishAsync(1);
        CollectionAssert.AreEqual(new[] { "second" }, calls);
        using var failure = source.Subscribe(_ => Task.FromException(new InvalidOperationException("failure")), EventThreadPolicy.PublishThread);
        calls.Clear();
        await Assert.ThrowsExceptionAsync<InvalidOperationException>(async () => await source.PublishAsync(1));
        Assert.AreEqual(0, calls.Count);
    }

    [TestMethod]
    public async Task CurrentPolicy_UsesCapturedContextAndAsyncWaits()
    {
        var original = SynchronizationContext.Current;
        var context = new RecordingContext();
        var sync = new Event<int>();
        var asyncSource = new AsyncEvent<int>();
        var calls = 0;
        IUnsubscrible syncToken;
        IUnsubscrible asyncToken;
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            syncToken = sync.Subscribe(_ => calls++, EventThreadPolicy.Current);
            asyncToken = asyncSource.Subscribe(_ => { calls++; return Task.CompletedTask; }, EventThreadPolicy.Current);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(original);
        }
        using (syncToken)
        using (asyncToken)
        {
            sync.Publish(1);
            syncToken.Unsubscribe();
            Assert.AreEqual(0, calls);
            context.RunOne();
            Assert.AreEqual(1, calls);
            sync.Publish(1);
            Assert.AreEqual(1, calls);
            var publishing = asyncSource.PublishAsync(1).AsTask();
            Assert.IsFalse(publishing.IsCompleted);
            context.RunOne();
            await publishing.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual(2, calls);
        }
    }

    [TestMethod]
    public async Task AsyncCurrentPolicy_PropagatesPostedFailure()
    {
        var original = SynchronizationContext.Current;
        var context = new RecordingContext();
        var source = new AsyncEvent<int>();
        IUnsubscrible token;
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            token = source.Subscribe(_ => Task.FromException(new InvalidOperationException("posted failure")));
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(original);
        }
        using (token)
        {
            var publishing = source.PublishAsync(1).AsTask();
            context.RunOne();
            var error = await Assert.ThrowsExceptionAsync<InvalidOperationException>(async () => await publishing.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.AreEqual("posted failure", error.Message);
        }
    }

    [TestMethod]
    public async Task AsyncCurrentPolicy_PropagatesCancellation()
    {
        var original = SynchronizationContext.Current;
        var context = new RecordingContext();
        var source = new AsyncEvent<int>();
        IUnsubscrible token;
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            token = source.Subscribe(_ => Task.FromCanceled(new CancellationToken(true)));
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(original);
        }
        using (token)
        {
            var publishing = source.PublishAsync(1).AsTask();
            context.RunOne();
            try
            {
                await publishing.WaitAsync(TimeSpan.FromSeconds(5));
                Assert.Fail("Expected cancellation.");
            }
            catch (OperationCanceledException)
            {
                Assert.IsTrue(publishing.IsCanceled);
            }
        }
    }

    [TestMethod]
    public void Channels_ValidateInputsAndKeepDefaultSeparate()
    {
        var sync = new Event<int>();
        var asyncSource = new AsyncEvent<int>();
        Assert.ThrowsException<ArgumentNullException>(() => sync.Subscribe(null!));
        Assert.ThrowsException<ArgumentNullException>(() => asyncSource.Subscribe(null!));
        Assert.ThrowsException<ArgumentNullException>(() => sync.Subscribe(null!, _ => { }));
        Assert.ThrowsException<ArgumentNullException>(() => asyncSource.Subscribe(null!, _ => Task.CompletedTask));
        Assert.ThrowsException<ArgumentNullException>(() => sync.Publish(null!, 1));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => sync.Subscribe(_ => { }, (EventThreadPolicy)99));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => asyncSource.Subscribe(_ => Task.CompletedTask, (EventThreadPolicy)99));
        var calls = 0;
        using var token = sync.Subscribe(_ => calls++, EventThreadPolicy.PublishThread);
        sync.Publish("{5466872F-B015-4CE0-A640-6FBE2A986B1F}", 1);
        Assert.AreEqual(0, calls);
        sync.Publish(1);
        Assert.AreEqual(1, calls);
    }

    private sealed class RecordingContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> queue = new();
        public override void Post(SendOrPostCallback callback, object? state) => queue.Enqueue((callback, state));
        public void RunOne()
        {
            Assert.IsTrue(queue.TryDequeue(out var work));
            work.Callback(work.State);
        }
    }
}
