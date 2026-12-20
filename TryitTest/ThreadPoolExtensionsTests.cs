using System.Threading;

namespace TryitTest;

[TestClass]
public class ThreadPoolExtensionsTests
{
    [TestMethod]
    public async Task QueueUserWorkItem_AllArities_PassArgumentsInOrder()
    {
        var results = Enumerable.Range(0, 9)
            .Select(_ => new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously)).ToArray();
        ThreadPoolExtensions.QueueUserWorkItem(() => results[0].SetResult(""));
        ThreadPoolExtensions.QueueUserWorkItem(1, a => results[1].SetResult($"{a}"));
        ThreadPoolExtensions.QueueUserWorkItem(1, "2", (a, b) => results[2].SetResult($"{a}{b}"));
        ThreadPoolExtensions.QueueUserWorkItem(1, "2", 3, (a, b, c) => results[3].SetResult($"{a}{b}{c}"));
        ThreadPoolExtensions.QueueUserWorkItem(1, "2", 3, 4, (a, b, c, d) => results[4].SetResult($"{a}{b}{c}{d}"));
        ThreadPoolExtensions.QueueUserWorkItem(1, "2", 3, 4, 5, (a, b, c, d, e) => results[5].SetResult($"{a}{b}{c}{d}{e}"));
        ThreadPoolExtensions.QueueUserWorkItem(1, "2", 3, 4, 5, 6, (a, b, c, d, e, f) => results[6].SetResult($"{a}{b}{c}{d}{e}{f}"));
        ThreadPoolExtensions.QueueUserWorkItem(1, "2", 3, 4, 5, 6, 7, (a, b, c, d, e, f, g) => results[7].SetResult($"{a}{b}{c}{d}{e}{f}{g}"));
        ThreadPoolExtensions.QueueUserWorkItem(1, "2", 3, 4, 5, 6, 7, 8, (a, b, c, d, e, f, g, h) => results[8].SetResult($"{a}{b}{c}{d}{e}{f}{g}{h}"));

        var actual = await Task.WhenAll(results.Select(result => result.Task)).WaitAsync(TimeSpan.FromSeconds(5));
        CollectionAssert.AreEqual(new[] { "", "1", "12", "123", "1234", "12345", "123456", "1234567", "12345678" }, actual);
    }

    [TestMethod]
    public async Task QueueUserWorkItemAsync_AllArities_PassArgumentsAndWaitForCompletion()
    {
        var results = Enumerable.Range(0, 9)
            .Select(_ => new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously)).ToArray();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sources = new[]
        {
            ThreadPoolExtensions.QueueUserWorkItemAsync(async () => { results[0].SetResult(""); await release.Task; }),
            ThreadPoolExtensions.QueueUserWorkItemAsync(1, async a => { results[1].SetResult($"{a}"); await release.Task; }),
            ThreadPoolExtensions.QueueUserWorkItemAsync(1, "2", async (a, b) => { results[2].SetResult($"{a}{b}"); await release.Task; }),
            ThreadPoolExtensions.QueueUserWorkItemAsync(1, "2", 3, async (a, b, c) => { results[3].SetResult($"{a}{b}{c}"); await release.Task; }),
            ThreadPoolExtensions.QueueUserWorkItemAsync(1, "2", 3, 4, async (a, b, c, d) => { results[4].SetResult($"{a}{b}{c}{d}"); await release.Task; }),
            ThreadPoolExtensions.QueueUserWorkItemAsync(1, "2", 3, 4, 5, async (a, b, c, d, e) => { results[5].SetResult($"{a}{b}{c}{d}{e}"); await release.Task; }),
            ThreadPoolExtensions.QueueUserWorkItemAsync(1, "2", 3, 4, 5, 6, async (a, b, c, d, e, f) => { results[6].SetResult($"{a}{b}{c}{d}{e}{f}"); await release.Task; }),
            ThreadPoolExtensions.QueueUserWorkItemAsync(1, "2", 3, 4, 5, 6, 7, async (a, b, c, d, e, f, g) => { results[7].SetResult($"{a}{b}{c}{d}{e}{f}{g}"); await release.Task; }),
            ThreadPoolExtensions.QueueUserWorkItemAsync(1, "2", 3, 4, 5, 6, 7, 8, async (a, b, c, d, e, f, g, h) => { results[8].SetResult($"{a}{b}{c}{d}{e}{f}{g}{h}"); await release.Task; })
        };

        var actual = await Task.WhenAll(results.Select(result => result.Task)).WaitAsync(TimeSpan.FromSeconds(5));
        CollectionAssert.AreEqual(new[] { "", "1", "12", "123", "1234", "12345", "123456", "1234567", "12345678" }, actual);
        foreach (var source in sources) Assert.IsFalse(source.Task.IsCompleted);
        release.SetResult();
        await Task.WhenAll(sources.Select(source => source.Task)).WaitAsync(TimeSpan.FromSeconds(5));
    }

    [TestMethod]
    public async Task QueueUserWorkItemAsync_PropagatesFailureAndFaultsOnCancellation()
    {
        var failed = ThreadPoolExtensions.QueueUserWorkItemAsync(1, 2, 3, 4, 5, 6, 7, 8,
            (a, b, c, d, e, f, g, h) => new ValueTask(Task.FromException(new InvalidOperationException("failed"))));
        var error = await Assert.ThrowsExceptionAsync<InvalidOperationException>(async () => await failed.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.AreEqual("failed", error.Message);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var canceled = ThreadPoolExtensions.QueueUserWorkItemAsync(1, 2, (a, b) => new ValueTask(Task.FromCanceled(cancellation.Token)));
        await Assert.ThrowsExceptionAsync<TaskCanceledException>(async () => await canceled.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.IsTrue(canceled.Task.IsFaulted);
    }

    [TestMethod]
    public void NullCallbacks_Throw()
    {
        Assert.ThrowsException<ArgumentNullException>(() => ThreadPoolExtensions.QueueUserWorkItem(1, 2, 3, 4, 5, 6, 7, 8, (Action<int, int, int, int, int, int, int, int>)null!));
        Assert.ThrowsException<ArgumentNullException>(() => ThreadPoolExtensions.QueueUserWorkItemAsync(1, 2, 3, 4, 5, 6, 7, 8, (Func<int, int, int, int, int, int, int, int, ValueTask>)null!));
    }

    [TestMethod]
    public async Task QueueUserWorkItem_FlowsExecutionContext()
    {
        var local = new AsyncLocal<string?> { Value = "caller" };
        var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        ThreadPoolExtensions.QueueUserWorkItem(local, result, static (value, completion) => completion.SetResult(value.Value));
        Assert.AreEqual("caller", await result.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }
}
