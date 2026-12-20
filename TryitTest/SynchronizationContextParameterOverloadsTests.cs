namespace TryitTest;

[TestClass]
public class SynchronizationContextParameterOverloadsTests
{
    private sealed class QueuedContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> queue = new();

        public override void Post(SendOrPostCallback callback, object? state)
        {
            queue.Enqueue((callback, state));
        }

        public object? PeekState()
        {
            return queue.Peek().State;
        }

        public void RunOne()
        {
            (SendOrPostCallback? callback, object? state) = queue.Dequeue();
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
        for (var i = 0; i < 6; i++)
        {
            context.RunOne();
        }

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
            context.PostAsync(1, "2", async (int a, string b) => { results.Add($"{a}{b}"); await release.Task; }).Task,
            context.PostAsync(1, "2", 3, async (int a, string b, int c) => { results.Add($"{a}{b}{c}"); await release.Task; }).Task,
            context.PostAsync(1, "2", 3, 4, async (int a, string b, int c, int d) => { results.Add($"{a}{b}{c}{d}"); await release.Task; }).Task,
            context.PostAsync(1, "2", 3, 4, 5, async (int a, string b, int c, int d, int e) => { results.Add($"{a}{b}{c}{d}{e}"); await release.Task; }).Task,
            context.PostAsync(1, "2", 3, 4, 5, 6, async (int a, string b, int c, int d, int e, int f) => { results.Add($"{a}{b}{c}{d}{e}{f}"); await release.Task; }).Task,
            context.PostAsync(1, "2", 3, 4, 5, 6, 7, async (int a, string b, int c, int d, int e, int f, int g) => { results.Add($"{a}{b}{c}{d}{e}{f}{g}"); await release.Task; }).Task
        };
        Assert.AreEqual(0, results.Count);
        foreach (var operation in operations)
        {
            context.RunOne();
            Assert.IsFalse(operation.IsCompleted);
        }
        CollectionAssert.AreEqual(new[] { "12", "123", "1234", "12345", "123456", "1234567" }, results);
        release.SetResult(true);
        await Task.WhenAll(operations).WaitAsync(TimeSpan.FromSeconds(5));
    }

    [TestMethod]
    public void SevenParameters_PostsOriginalDelegateDirectly()
    {
        var context = new QueuedContext();
        Action<int, int, int, int, int, int, int> callback = (_, _, _, _, _, _, _) => { };
        context.Post(1, 2, 3, 4, 5, 6, 7, callback);
        var state = (System.Runtime.CompilerServices.ITuple)context.PeekState()!;
        Assert.AreEqual(8, state.Length);
        Assert.AreSame(callback, state[0]);
        context.RunOne();
    }
}
