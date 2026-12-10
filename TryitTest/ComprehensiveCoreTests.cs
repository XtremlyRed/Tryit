using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Threading;
using Tryit;

namespace TryitTest;

[TestClass]
[DoNotParallelize]
public class ComprehensiveCoreTests
{
    private sealed class NotifyItem : INotifyPropertyChanged
    {
        private int value;

        public int Value
        {
            get => value;
            set
            {
                if (this.value == value)
                {
                    return;
                }

                this.value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [TestMethod]
    public void EventManager_GetEvent_ReturnsSameInstanceForType()
    {
        var manager = new EventManager();
        Assert.AreSame(manager.GetEvent<string>(), manager.GetEvent<string>());
        Assert.AreNotEqual<object>(manager.GetEvent<string>(), manager.GetEvent<int>());
    }

    [TestMethod]
    public void EventManager_GetAsyncEvent_ReturnsSameInstanceForType()
    {
        var manager = new EventManager();
        Assert.AreSame(manager.GetAsyncEvent<string>(), manager.GetAsyncEvent<string>());
        Assert.AreNotEqual<object>(manager.GetAsyncEvent<string>(), manager.GetAsyncEvent<int>());
    }

    [TestMethod]
    public void Event_PublishInvokesSubscribedHandler()
    {
        var eventSource = new Event<string>();
        string? received = null;
        using var subscription = eventSource.Subscribe(value => received = value);

        eventSource.Publish("message");

        Assert.AreEqual("message", received);
    }

    [TestMethod]
    public void Event_ChannelPublishDoesNotReachOtherChannel()
    {
        var eventSource = new Event<int>();
        int received = 0;
        using var subscription = eventSource.Subscribe("one", value => received = value);

        eventSource.Publish("two", 42);

        Assert.AreEqual(0, received);
    }

    [TestMethod]
    public void Event_UnsubscribeStopsNotifications()
    {
        var eventSource = new Event<int>();
        int callCount = 0;
        var subscription = eventSource.Subscribe(value => callCount += value);

        subscription.Unsubscribe();
        eventSource.Publish(5);

        Assert.AreEqual(0, callCount);
    }

    [TestMethod]
    public async Task AsyncEvent_PublishAsyncInvokesSubscriber()
    {
        var eventSource = new AsyncEvent<int>();
        int received = 0;
        using var subscription = eventSource.Subscribe(async value =>
        {
            await Task.Yield();
            received = value;
        });

        await eventSource.PublishAsync(7);

        Assert.AreEqual(7, received);
    }

    [TestMethod]
    public async Task AsyncEvent_ChannelPublishAsyncOnlyUsesMatchingChannel()
    {
        var eventSource = new AsyncEvent<string>();
        string received = "";
        using var subscription = eventSource.Subscribe("target", async value =>
        {
            await Task.Yield();
            received = value;
        });

        await eventSource.PublishAsync("other", "ignored");
        await eventSource.PublishAsync("target", "accepted");

        Assert.AreEqual("accepted", received);
    }

    [TestMethod]
    public void Enumerable_IsNullOrEmptyHandlesNullArrayAndList()
    {
        IEnumerable<int>? nullSource = null;
        IEnumerable<int> emptyArray = Array.Empty<int>();
        IEnumerable<int> populated = new[] { 1 };

        Assert.IsTrue(nullSource.IsNullOrEmpty());
        Assert.IsTrue(emptyArray.IsNullOrEmpty());
        Assert.IsFalse(populated.IsNullOrEmpty());
    }

    [TestMethod]
    public void Enumerable_IsNotNullOrEmptyHandlesEnumerators()
    {
        IEnumerable<int> singleItem = Enumerable.Range(1, 1);
        IEnumerable<int> emptyEnumerator = Enumerable.Empty<int>();

        Assert.IsTrue(singleItem.IsNotNullOrEmpty());
        Assert.IsFalse(emptyEnumerator.IsNotNullOrEmpty());
    }

    [TestMethod]
    public void Enumerable_WhereIfReturnsOriginalDataWhenDisabled()
    {
        var source = new[] { 1, 2, 3 };

        var unchanged = source.WhereIf(false, value => value > 2).ToArray();
        var filtered = source.WhereIf(true, value => value > 1).ToArray();

        CollectionAssert.AreEqual(source, unchanged);
        CollectionAssert.AreEqual(new[] { 2, 3 }, filtered);
    }

    [TestMethod]
    public void Enumerable_IndexOfFindsListAndEnumerableMatches()
    {
        var list = new List<string> { "zero", "one", "two" };
        IEnumerable<string> enumerable = list.Where(_ => true);

        Assert.AreEqual(1, list.IndexOf(value => value == "one"));
        Assert.AreEqual(2, enumerable.IndexOf(value => value == "two"));
        Assert.AreEqual(-1, list.IndexOf(value => value == "missing"));
    }

    [TestMethod]
    public void Enumerable_TryIndexOfReturnsIndexAndFailure()
    {
        var source = new[] { 10, 20, 30 };

        Assert.IsTrue(source.TryIndexOf(value => value == 20, out int index));
        Assert.AreEqual(1, index);
        Assert.IsFalse(source.TryIndexOf(value => value == 99, out index));
        Assert.AreEqual(-1, index);
    }

    [TestMethod]
    public void Enumerable_IndexOfManyReturnsAllMatchingIndices()
    {
        var source = new[] { 1, 2, 2, 3 };

        CollectionAssert.AreEqual(new[] { 1, 2 }, source.IndexOfMany(value => value == 2).ToArray());
    }

    [TestMethod]
    public void Enumerable_PaginateReturnsRequestedPage()
    {
        var source = Enumerable.Range(1, 10);

        CollectionAssert.AreEqual(new[] { 4, 5, 6 }, source.Paginate(2, 3).ToArray());
    }

    [TestMethod]
    public void Enumerable_ForEachAndIndexedForEachVisitAllItems()
    {
        var source = new[] { 2, 4, 6 };
        int sum = 0;
        int indexSum = 0;

        source.ForEach(value => sum += value);
        source.ForEach((value, index) => indexSum += value + index);

        Assert.AreEqual(12, sum);
        Assert.AreEqual(15, indexSum);
    }

    [TestMethod]
    public async Task Enumerable_ForEachAsyncVisitsAllItems()
    {
        var source = new[] { 1, 2, 3 };
        int sum = 0;

        await source.ForEachAsync(async value =>
        {
            await Task.Yield();
            sum += value;
        });

        Assert.AreEqual(6, sum);
    }

    [TestMethod]
    public void DateTime_BeginAndEndMethodsMatchBoundaries()
    {
        var value = new DateTime(2024, 6, 15, 13, 27, 42, 123);

        Assert.AreEqual(new DateTime(2024, 6, 15, 13, 27, 0), value.GetMinuteBegin());
        Assert.AreEqual(new DateTime(2024, 6, 15, 13, 27, 59, 999), value.GetMinuteEnd());
        Assert.AreEqual(new DateTime(2024, 6, 15, 13, 0, 0), value.GetHourBegin());
        Assert.AreEqual(new DateTime(2024, 6, 15, 13, 59, 59, 999), value.GetHourEnd());
        Assert.AreEqual(new DateTime(2024, 6, 15), value.GetDayBegin());
        Assert.AreEqual(new DateTime(2024, 6, 15, 23, 59, 59, 999), value.GetDayEnd());
    }

    [TestMethod]
    public void DateTime_MonthAndYearBoundariesAreCorrect()
    {
        var value = new DateTime(2024, 2, 15, 10, 20, 30);

        Assert.AreEqual(new DateTime(2024, 2, 1), value.GetMonthBegin());
        Assert.AreEqual(new DateTime(2024, 2, 29, 23, 59, 59, 999), value.GetMonthEnd());
        Assert.AreEqual(new DateTime(2024, 1, 1), value.GetYearBegin());
        Assert.AreEqual(new DateTime(2024, 12, 31, 23, 59, 59, 999), value.GetYearEnd());
    }

    [TestMethod]
    public void StringExtensions_NullEmptyAndWhitespaceAreClassified()
    {
        string? nullText = null;

        Assert.IsTrue(nullText.IsNullOrEmpty());
        Assert.IsTrue(nullText.IsNullOrWhiteSpace());
        Assert.IsTrue(string.Empty.IsNullOrEmpty());
        Assert.IsTrue("   ".IsNullOrWhiteSpace());
        Assert.IsTrue("text".IsNotNullOrEmpty());
        Assert.IsTrue("text".IsNotNullOrWhiteSpace());
    }

    [TestMethod]
    public void SyncNotify_WaitAsyncReceivesNotifiedItem()
    {
        var notify = new SyncNotify<int>();
        var waitTask = notify.WaitAsync();

        notify.Notify(42);

        Assert.AreEqual(42, waitTask.GetAwaiter().GetResult());
    }

    [TestMethod]
    public async Task SyncNotify_MultipleItemsPreserveQueueOrder()
    {
        var notify = new SyncNotify<string>();

        notify.Notify("first");
        notify.Notify("second");

        Assert.AreEqual("first", await notify.WaitAsync());
        Assert.AreEqual("second", await notify.WaitAsync());
    }

    [TestMethod]
    public async Task SyncNotify_AsyncWaitAndNotifyWithTimeout()
    {
        var notify = new SyncNotify<Guid>();
        var value = Guid.NewGuid();
        var waitTask = notify.WaitAsync();

        notify.Notify(value);

        Task completed = await Task.WhenAny(waitTask, Task.Delay(TimeSpan.FromSeconds(1)));
        Assert.AreSame(waitTask, completed);
        Assert.AreEqual(value, await waitTask);
    }

    [TestMethod]
    public void PerceivableCollector_AddAndClearRaiseCountNotifications()
    {
        var collector = new PerceivableChangedCollector<int>();
        var names = new List<string?>();
        collector.PerceivedChanged += name => names.Add(name);

        collector.Add(1);
        collector.Clear();

        CollectionAssert.AreEqual(new[] { "Count", "Count" }, names.ToArray());
    }

    [TestMethod]
    public void PerceivableCollector_PropertyChangeRaisesPropertyNotification()
    {
        var item = new NotifyItem();
        var collector = new PerceivableChangedCollector<NotifyItem>();
        string? changedProperty = null;
        collector.PerceivedChanged += name => changedProperty = name;

        collector.Add(item);
        item.Value = 10;

        Assert.AreEqual(nameof(NotifyItem.Value), changedProperty);
    }

    [TestMethod]
    public void PerceivableCollector_DisabledPropertyNotificationsAreIgnored()
    {
        var item = new NotifyItem();
        var collector = new PerceivableChangedCollector<NotifyItem> { EnablePropertyChangedNotify = false };
        int notificationCount = 0;
        collector.PerceivedChanged += _ => notificationCount++;

        collector.Add(item);
        int before = notificationCount;
        item.Value = 5;

        Assert.AreEqual(before, notificationCount);
    }

    [TestMethod]
    public void PerceivableCollector_RemoveDetachesPropertyNotifications()
    {
        var item = new NotifyItem();
        var collector = new PerceivableChangedCollector<NotifyItem> { item };
        int notificationCount = 0;
        collector.PerceivedChanged += _ => notificationCount++;

        collector.Remove(item);
        int countAfterRemove = notificationCount;
        item.Value = 3;

        Assert.AreEqual(countAfterRemove, notificationCount);
    }

    [TestMethod]
    public void ThreadPoolExtensions_ActionOverloadsInvokeCallbacks()
    {
        using var oneReady = new ManualResetEventSlim();
        using var twoReady = new ManualResetEventSlim();

        ThreadPoolExtensions.QueueUserWorkItem(() => oneReady.Set());
        ThreadPoolExtensions.QueueUserWorkItem(5, value =>
        {
            Assert.AreEqual(5, value);
            twoReady.Set();
        });

        Assert.IsTrue(oneReady.Wait(TimeSpan.FromSeconds(2)));
        Assert.IsTrue(twoReady.Wait(TimeSpan.FromSeconds(2)));
    }

    [TestMethod]
    public void ThreadPoolExtensions_TwoAndThreeArgumentOverloadsInvokeCallbacks()
    {
        using var twoReady = new ManualResetEventSlim();
        using var threeReady = new ManualResetEventSlim();

        ThreadPoolExtensions.QueueUserWorkItem(2, 3, (a, b) =>
        {
            Assert.AreEqual(5, a + b);
            twoReady.Set();
        });
        ThreadPoolExtensions.QueueUserWorkItem(1, 2, 3, (a, b, c) =>
        {
            Assert.AreEqual(6, a + b + c);
            threeReady.Set();
        });

        Assert.IsTrue(twoReady.Wait(TimeSpan.FromSeconds(2)));
        Assert.IsTrue(threeReady.Wait(TimeSpan.FromSeconds(2)));
    }

    [TestMethod]
    public async Task ThreadPoolExtensions_AsyncOverloadsCompleteSuccessfully()
    {
        var noArgument = ThreadPoolExtensions.QueueUserWorkItemAsync(async () =>
        {
            await Task.Yield();
        });
        var oneArgument = ThreadPoolExtensions.QueueUserWorkItemAsync(12, async value =>
        {
            await Task.Yield();
            Assert.AreEqual(12, value);
        });

        await noArgument.Task;
        await oneArgument.Task;
    }

    [TestMethod]
    public void ThreadPoolExtensions_NullCallbackThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => ThreadPoolExtensions.QueueUserWorkItem((Action)null!));
        Assert.ThrowsException<ArgumentNullException>(() => ThreadPoolExtensions.QueueUserWorkItem(1, (Action<int>)null!));
        Assert.ThrowsException<ArgumentNullException>(() => ThreadPoolExtensions.QueueUserWorkItemAsync((Func<Task>)null!));
    }

    [TestMethod]
    public void StringBuilderPool_ReturnClearsAndReusesBuilder()
    {
        var pool = SimpleObjectPool.StringBuilder;
        var builder = pool.Rent();

        builder.Append("hello").AppendLine(" world");
        pool.Return(builder);
        var reused = pool.Rent();

        Assert.AreSame(builder, reused);
        Assert.AreEqual(0, reused.Length);
    }

    [TestMethod]
    public void StringBuilderPool_FluentOperationsProduceExpectedText()
    {
        var pool = SimpleObjectPool.StringBuilder;
        var builder = pool.Rent();

        builder.Append("Hello").Append(' ').Append("World").Replace("World", "Tryit");

        Assert.AreEqual("Hello Tryit", builder.StringBuilder.ToString());
        Assert.AreEqual('T', builder[6]);
        pool.Return(builder);
    }

    [TestMethod]
    public void StringBuilderPool_RemoveInsertClearBehaviorWorks()
    {
        var pool = SimpleObjectPool.StringBuilder;
        var builder = pool.Rent();

        builder.Append("ABCD").Remove(1, 2).Insert(1, "X");
        Assert.AreEqual("AXD", builder.StringBuilder.ToString());

        builder.Clear();
        Assert.AreEqual(0, builder.Length);
        pool.Return(builder);
    }
}
