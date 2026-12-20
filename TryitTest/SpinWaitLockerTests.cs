using Tryit;

namespace TryitTest;

[TestClass]
public class SpinWaitLockerTests
{
    private sealed class SharedState
    {
        public SpinWaitLocker Locker;
        public int Value;
    }

    [TestMethod]
    public void DefaultInstance_CanBeAcquiredReleasedAndReused()
    {
        SpinWaitLocker locker = default;
        locker.Lock();
        locker.Unlock();
        locker.Lock();
        locker.Unlock();
    }

    [TestMethod]
    public async Task ConcurrentOwners_ProtectSharedUpdates()
    {
        const int workers = 8;
        const int iterations = 2000;
        var state = new SharedState();
        var tasks = Enumerable.Range(0, workers).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < iterations; i++)
            {
                state.Locker.Lock();
                try
                {
                    state.Value++;
                }
                finally
                {
                    state.Locker.Unlock();
                }
            }
        })).ToArray();

        await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(workers * iterations, state.Value);
    }

    [TestMethod]
    public async Task Lock_WaitsUntilAnotherOwnerReleases()
    {
        var state = new SharedState();
        using var started = new ManualResetEventSlim();
        var acquired = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        state.Locker.Lock();
        var worker = Task.Run(() =>
        {
            started.Set();
            state.Locker.Lock();
            try
            {
                acquired.SetResult(true);
            }
            finally
            {
                state.Locker.Unlock();
            }
        });

        try
        {
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(5)));
            Assert.IsFalse(acquired.Task.IsCompleted);
        }
        finally
        {
            state.Locker.Unlock();
        }
        await worker.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.IsTrue(await acquired.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }
}
