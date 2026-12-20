using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using Tryit;

namespace TryitTest;

[TestClass]
public class PerceivableChangedCollectionTests
{
    private sealed class Item : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        public void Change(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private sealed class Nested : IPerceivableChanged
    {
        public event PerceivedChangedEventHandler? PerceivedChanged;
        public void Change(string name) => PerceivedChanged?.Invoke(name);
    }

    [TestMethod]
    public void AddRange_RaisesOneResetAndOneSetOfPropertyNotifications()
    {
        var collection = new PerceivableChangedCollection<int> { 1 };
        var events = new List<string>();
        ((INotifyPropertyChanged)collection).PropertyChanged += (_, e) => events.Add("property:" + e.PropertyName);
        collection.CollectionChanged += (_, e) => events.Add("collection:" + e.Action);
        collection.PerceivedChanged += name => events.Add("perceived:" + name);

        collection.AddRange(2, 3, 4);
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, collection.ToArray());
        CollectionAssert.AreEqual(new[] { "property:Count", "property:Item[]", "collection:Reset", "perceived:Count" }, events);
        events.Clear();
        collection.AddRange(Array.Empty<int>());
        Assert.AreEqual(0, events.Count);
    }

    [TestMethod]
    public void AddRange_Self_AppendsOriginalItemsOnce()
    {
        var collection = new PerceivableChangedCollection<int>(new[] { 1, 2 });
        collection.AddRange((IEnumerable<int>)collection);
        CollectionAssert.AreEqual(new[] { 1, 2, 1, 2 }, collection.ToArray());
    }

    [TestMethod]
    public void AddRange_FailingEnumerable_LeavesCollectionUnchanged()
    {
        var collection = new PerceivableChangedCollection<int>(new[] { 1, 2 });
        var count = 0;
        collection.CollectionChanged += (_, _) => count++;
        var exception = Assert.ThrowsException<InvalidOperationException>(() => collection.AddRange(FailingSequence()));
        Assert.AreEqual("failed", exception.Message);
        CollectionAssert.AreEqual(new[] { 1, 2 }, collection.ToArray());
        Assert.AreEqual(0, count);
    }

    private static IEnumerable<int> FailingSequence()
    {
        yield return 10;
        throw new InvalidOperationException("failed");
    }

    [TestMethod]
    public void DuplicateItems_RemainObservedUntilLastRemoval_AndReplacementDetachesOldItem()
    {
        var item = new Item();
        var replacement = new Item();
        var collection = new PerceivableChangedCollection<Item>(enablePropertyNotify: true);
        collection.Add(item);
        collection.Add(item);
        var changes = new List<string?>();
        collection.PerceivedChanged += changes.Add;
        item.Change("First");
        CollectionAssert.AreEqual(new[] { "First" }, changes);
        collection.RemoveAt(0);
        changes.Clear();
        item.Change("Remaining");
        CollectionAssert.AreEqual(new[] { "Remaining" }, changes);
        collection[0] = replacement;
        changes.Clear();
        item.Change("Old");
        replacement.Change("New");
        CollectionAssert.AreEqual(new[] { "New" }, changes);
        collection.Clear();
        changes.Clear();
        replacement.Change("Removed");
        Assert.AreEqual(0, changes.Count);
    }

    [TestMethod]
    public void SingleItemOperations_ProvideObservableCollectionNotifications()
    {
        var collection = new PerceivableChangedCollection<int>();
        var changes = new List<NotifyCollectionChangedEventArgs>();
        var properties = new List<string?>();
        collection.CollectionChanged += (_, e) => changes.Add(e);
        ((INotifyPropertyChanged)collection).PropertyChanged += (_, e) => properties.Add(e.PropertyName);
        ((IList)collection).Add(1);
        collection.Insert(0, 2);
        collection[0] = 3;
        collection.Move(0, 1);
        collection.RemoveAt(0);
        CollectionAssert.AreEqual(new[] { 3 }, collection.ToArray());
        CollectionAssert.AreEqual(new[] { NotifyCollectionChangedAction.Add, NotifyCollectionChangedAction.Add, NotifyCollectionChangedAction.Replace, NotifyCollectionChangedAction.Move, NotifyCollectionChangedAction.Remove }, changes.Select(x => x.Action).ToArray());
        Assert.AreEqual(2, changes[2].OldItems![0]);
        Assert.AreEqual(3, changes[2].NewItems![0]);
        Assert.AreEqual(0, changes[3].OldStartingIndex);
        Assert.AreEqual(1, changes[3].NewStartingIndex);
        CollectionAssert.AreEqual(new[] { "Count", "Item[]", "Count", "Item[]", "Item[]", "Item[]", "Count", "Item[]" }, properties);
    }

    [TestMethod]
    public void MultipleSubscribers_ReentrantMutationIsRejected()
    {
        var collection = new PerceivableChangedCollection<int>();
        var attempted = false;
        collection.CollectionChanged += (_, _) =>
        {
            if (attempted) return;
            attempted = true;
            collection.AddRange(2, 3);
        };
        collection.CollectionChanged += (_, _) => { };
        Assert.ThrowsException<InvalidOperationException>(() => collection.Add(1));
        CollectionAssert.AreEqual(new[] { 1 }, collection.ToArray());
    }

    [TestMethod]
    public void ItemFiltering_AndConstructorSetting_ArePreserved()
    {
        var item = new Item();
        var enabled = new PerceivableChangedCollection<Item>(enablePropertyNotify: true) { item };
        var disabled = new PerceivableChangedCollection<Item>(enablePropertyNotify: false) { item };
        var enabledChanges = new List<string?>();
        var disabledChanges = new List<string?>();
        enabled.PerceivedChanged += enabledChanges.Add;
        disabled.PerceivedChanged += disabledChanges.Add;
        enabled.IgnoreProperty("Ignored");
        item.Change("Ignored");
        item.Change("Visible");
        CollectionAssert.AreEqual(new[] { "Visible" }, enabledChanges);
        Assert.AreEqual(0, disabledChanges.Count);
    }

    [TestMethod]
    public void AddRange_AllSequenceShapes_RaiseSingleResetAndPerceivedNotification()
    {
        IEnumerable<int>[] sources =
        [
            new[] { 1, 2 },
            new List<int> { 1, 2 }.AsReadOnly(),
            Enumerable.Range(1, 2).Where(_ => true)
        ];
        foreach (var source in sources)
        {
            var collection = new PerceivableChangedCollection<int>();
            var notifications = new List<NotifyCollectionChangedAction>();
            var perceived = new List<string?>();
            collection.CollectionChanged += (_, e) => notifications.Add(e.Action);
            collection.PerceivedChanged += perceived.Add;

            collection.AddRange(source);

            CollectionAssert.AreEqual(new[] { 1, 2 }, collection.ToArray());
            CollectionAssert.AreEqual(new[] { NotifyCollectionChangedAction.Reset }, notifications);
            CollectionAssert.AreEqual(new[] { "Count" }, perceived);
        }
    }

    [TestMethod]
    public void ConstructorAndAddRange_RegisterItemNotifications()
    {
        var initial = new Item();
        var added = new Item();
        var collection = new PerceivableChangedCollection<Item>(new[] { initial }, enablePropertyNotify: true);
        collection.AddRange(added);
        var changes = new List<string?>();
        collection.PerceivedChanged += changes.Add;

        initial.Change("Initial");
        added.Change("Added");
        CollectionAssert.AreEqual(new[] { "Initial", "Added" }, changes);
    }

    [TestMethod]
    public void ReplaceAndClear_DetachOldItemsAndObserveReplacement()
    {
        var old = new Item();
        var replacement = new Item();
        var collection = new PerceivableChangedCollection<Item>(enablePropertyNotify: true) { old };
        var changes = new List<string?>();
        collection.PerceivedChanged += changes.Add;
        collection[0] = replacement;
        changes.Clear();
        old.Change("Old");
        replacement.Change("New");
        CollectionAssert.AreEqual(new[] { "New" }, changes);
        collection.Clear();
        changes.Clear();
        replacement.Change("Removed");
        Assert.AreEqual(0, changes.Count);
    }

    [TestMethod]
    public void NestedPerceivedChanges_ForwardUntilRemoved()
    {
        var item = new Nested();
        var collection = new PerceivableChangedCollection<Nested> { item };
        var changes = new List<string?>();
        collection.PerceivedChanged += changes.Add;
        item.Change("Nested");
        CollectionAssert.AreEqual(new[] { "Nested" }, changes);
        collection.Remove(item);
        changes.Clear();
        item.Change("Removed");
        Assert.AreEqual(0, changes.Count);
    }

    [TestMethod]
    public void AddRange_NullAndEmpty_DoNotNotify()
    {
        var collection = new PerceivableChangedCollection<int>();
        var notifications = 0;
        collection.CollectionChanged += (_, _) => notifications++;
        collection.PerceivedChanged += _ => notifications++;
        ((INotifyPropertyChanged)collection).PropertyChanged += (_, _) => notifications++;
        collection.AddRange((IEnumerable<int>)null!);
        collection.AddRange((int[])null!);
        collection.AddRange(Array.Empty<int>());
        Assert.AreEqual(0, collection.Count);
        Assert.AreEqual(0, notifications);
    }

    [TestMethod]
    public void EventToken_TemporarilyDetachesAndRestoresHandler()
    {
        var first = new PerceivableChangedCollection<int>();
        var second = new PerceivableChangedCollection<string>();
        var firstChanges = new List<string?>();
        var secondChanges = new List<string?>();
        var firstToken = first.GenerateEventHandlerToken(firstChanges.Add);
        var secondToken = second.GenerateEventHandlerToken(secondChanges.Add);

        first.Add(1);
        second.Add("a");
        using (firstToken.EventApply())
        {
            first.Add(2);
            second.Add("b");
        }
        first.Add(3);

        CollectionAssert.AreEqual(new[] { "Count", "Count" }, firstChanges);
        CollectionAssert.AreEqual(new[] { "Count", "Count" }, secondChanges);
    }
}
