using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using PropertyChanged;

namespace Tryit;

/// <summary>
/// Delegate representing a perceived change notification for a property.
/// The optional  <paramref name="propertyName"/>  parameter indicates which property changed.
/// </summary>
/// <param name="propertyName">Name of the property that was perceived to change. May be null.</param>
public delegate void PerceivedChangedEventHandler(string? propertyName = null);

/// <summary>
/// Interface for a collector that can raise perceived-change notifications.
/// Implementers expose the <see cref="PerceivedChanged"/> event to allow subscribers to react when
/// a property or the collection itself has changed in a way that is relevant to observers.
/// </summary>
public interface IPerceivableChanged
{
    /// <summary>
    /// Event raised when a property or the collection is perceived to have changed.
    /// Subscribers receive the name of the changed property when available.
    /// </summary>
    event PerceivedChangedEventHandler? PerceivedChanged;
}

/// <summary>
/// An ObservableCollection that listens to property changes on its items and exposes a
/// perceived-change event. Useful for UI scenarios where consumers need a single notification
/// when either the collection changes (items added/removed) or when properties of contained
/// items change.
/// </summary>
/// <typeparam name="T">Type of the items stored in the collection. Items that implement
/// <see cref="INotifyPropertyChanged"/> will be monitored for property changes.</typeparam>
public class PerceivableChangedCollection<T> : ObservableCollection<T>, IPerceivableChanged
{
    /// <summary>
    /// A list of property names that should be ignored when raising perceived-change notifications.
    /// When a property in this list changes on any item, the collector will not notify subscribers.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly HashSet<string> ignoreNotifyMaps = [];

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly bool enablePropertyNotify;

    /// <summary>
    /// Initializes a new instance of <see cref="PerceivableChangedCollection{T}"/> and adds the
    /// provided sequence of values to the collection.
    /// </summary>
    /// <param name="enablePropertyNotify"></param>
    /// <param name="values">Initial items to add to the collection. If null, no items are added.</param>
    public PerceivableChangedCollection(IEnumerable<T> values, bool enablePropertyNotify = false)
        : this(enablePropertyNotify)
    {
        AddRange(values);
    }

    /// <summary>
    /// Default constructor. Creates an empty collector.
    /// </summary>
    public PerceivableChangedCollection(bool enablePropertyNotify = false)
        : base()
    {
        this.enablePropertyNotify = enablePropertyNotify;
    }

    /// <summary>
    /// Event raised when the collection or a monitored property on an item is perceived to have changed.
    /// Handlers receive the name of the affected property where available; when the collection changes the
    /// <c>Count</c> property name is used.
    /// </summary>
    public event PerceivedChangedEventHandler? PerceivedChanged;

    /// <summary>
    /// Adds multiple sequences of values to the collection. Each parameter is an <see cref="IEnumerable{T}"/>
    /// instance and will be enumerated and added. Null parameter is ignored.
    /// </summary>
    /// <param name="datas">One or more sequences of items to add.</param>
    public void AddRange(params IEnumerable<T> datas)
    {
        if (datas is null)
        {
            return;
        }

        int counter = 0;

        if (datas is IList<T> list)
        {
            for (int i = 0, length = list.Count; i < length; i++)
            {
                counter++;
                base.Items.Add(list[i]);
            }
        }
        else if (datas is IReadOnlyList<T> readOnlyList)
        {
            for (int i = 0, length = readOnlyList.Count; i < length; i++)
            {
                counter++;
                base.Items.Add(readOnlyList[i]);
            }
        }
        else
        {
            foreach (T? item in datas)
            {
                counter++;
                base.Items.Add(item);
            }
        }

        if (counter > 0)
        {
            base.OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }
    }

    /// <summary>
    /// Adds an array of items to the collection. This overload is provided for convenience when callers
    /// have a simple array of items to add.
    /// </summary>
    /// <param name="datas">Array of items to add. Null or empty arrays are ignored.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AddRange(params T[] datas)
    {
        AddRange((IEnumerable<T>)datas);
    }

    /// <summary>
    /// Overridden to raise a perceived-change notification for the collection Count when items are added or removed.
    /// The attribute suppresses property-changed analyzer warnings for this override.
    /// </summary>
    /// <param name="e">Event arguments for the collection change.</param>
    [SuppressPropertyChangedWarnings]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        base.OnCollectionChanged(e);

        PerceivedChangedEventHandler? handler = PerceivedChanged;
        handler?.Invoke(nameof(Count));
    }

    /// <summary>
    /// Clears the collection and detaches property-change handlers from all items previously in the collection.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected override void ClearItems()
    {
        for (int index = 0; index < Count; index++)
        {
            EventUnregister(this[index]);
        }

        base.ClearItems();
    }

    /// <summary>
    /// Inserts an item at the specified index and attaches a property-change handler if the item implements
    /// <see cref="INotifyPropertyChanged"/>. Existing handlers are removed before attaching to avoid duplicates.
    /// </summary>
    /// <param name="index">Index at which to insert the item.</param>
    /// <param name="item">Item to insert.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected override void InsertItem(int index, T item)
    {
        EventRegister(item);

        base.InsertItem(index, item!);
    }

    /// <summary>
    /// Replaces the item at the specified index, detaching and re-attaching property-change handlers as needed.
    /// </summary>
    /// <param name="index">Index of the item to replace.</param>
    /// <param name="item">New item to set.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected override void SetItem(int index, T item)
    {
        EventUnregister(this[index]);

        EventRegister(item);

        base.SetItem(index, item!);
    }

    /// <summary>
    /// Removes the item at the specified index and detaches its property-change handler if present.
    /// </summary>
    /// <param name="index">Index of the item to remove.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected override void RemoveItem(int index)
    {
        EventUnregister(this[index]);

        base.RemoveItem(index);
    }

    /// <summary>
    /// Executes the perceivable changed_perceived changed operation.
    /// </summary>
    /// <param name="propertyName">The property name value supplied to the operation.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void PerceivableChanged_PerceivedChanged(string? propertyName = null)
    {
        PerceivedChangedEventHandler? handler = PerceivedChanged;

        handler?.Invoke(propertyName!);
    }

    /// <summary>
    /// Internal handler that is attached to each item's <see cref="INotifyPropertyChanged.PropertyChanged"/>
    /// event. It forwards the property change as a perceived-change notification unless the property is
    /// configured to be ignored or notifications are disabled.
    /// </summary>
    /// <param name="sender">Item that raised the property change.</param>
    /// <param name="e">Event arguments describing the property that changed.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RaiseCollectorItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ignoreNotifyMaps.Count > 0 && ignoreNotifyMaps.Contains(e.PropertyName!))
        {
            return;
        }

        PerceivedChangedEventHandler? handler = PerceivedChanged;

        handler?.Invoke(e.PropertyName!);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EventRegister(T item)
    {
        if (enablePropertyNotify && item is INotifyPropertyChanged notifyProperty)
        {
            notifyProperty.PropertyChanged -= RaiseCollectorItemPropertyChanged;
            notifyProperty.PropertyChanged += RaiseCollectorItemPropertyChanged;
        }

        if (item is IPerceivableChanged perceivableChanged)
        {
            perceivableChanged.PerceivedChanged -= PerceivableChanged_PerceivedChanged;
            perceivableChanged.PerceivedChanged += PerceivableChanged_PerceivedChanged;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EventUnregister(T item)
    {
        if (enablePropertyNotify && item is INotifyPropertyChanged notifyProperty)
        {
            notifyProperty.PropertyChanged -= RaiseCollectorItemPropertyChanged;
        }

        if (item is IPerceivableChanged perceivableChanged)
        {
            perceivableChanged.PerceivedChanged -= PerceivableChanged_PerceivedChanged;
        }
    }

    /// <summary>
    /// Registers a property name to be ignored by perceived-change notifications. Useful when certain
    /// property updates are noisy and should not trigger UI refreshes or other reactions.
    /// </summary>
    /// <param name="propertyName">Property name to ignore. Null values are ignored.</param>
    /// <returns>The current collector instance to allow fluent calls.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public virtual PerceivableChangedCollection<T> IgnoreProperty(string propertyName)
    {
        if (propertyName is not null)
        {
            ignoreNotifyMaps.Add(propertyName);
        }

        return this;
    }

    /// <summary>
    /// Generates a disposable token that manages subscription to the collector's perceived-changed event.
    /// The returned token can be used to temporarily detach the handler (via <see cref="PerceivedChangedEventHandlerToken.EventApply"/>)
    /// and will re-attach the handler when disposed.
    /// </summary>
    /// <param name="perceivedChangedEventHandler">Handler to attach to the collector.</param>
    /// <returns>A token that controls the lifetime and temporary detachment of the handler.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public virtual PerceivedChangedEventHandlerToken GenerateEventHandlerToken(PerceivedChangedEventHandler perceivedChangedEventHandler)
    {
        _ = perceivedChangedEventHandler ?? throw new ArgumentNullException(nameof(perceivedChangedEventHandler));
        return new PerceivedChangedEventHandlerToken(this, perceivedChangedEventHandler);
    }
}

/// <summary>
/// Token object returned by <see cref="PerceivableChangedCollection{T}.GenerateEventHandlerToken"/>.
/// The token registers the supplied handler on construction. Calling <see cref="EventApply"/> will
/// temporarily detach the handler. Disposing the token will re-attach the handler.
/// </summary>
public sealed class PerceivedChangedEventHandlerToken : IDisposable
{
    /// <summary>
    /// The field that stores the collector value.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly IPerceivableChanged Collector;

    /// <summary>
    /// The field that stores the perceived changed event handler value.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly PerceivedChangedEventHandler perceivedChangedEventHandler;

    /// <summary>
    /// Initializes a new instance of the PerceivedChangedEventHandlerToken class.
    /// </summary>
    /// <param name="Collector">The collector value used during initialization.</param>
    /// <param name="perceivedChangedEventHandler">The perceived changed event handler value used during initialization.</param>
    internal PerceivedChangedEventHandlerToken(IPerceivableChanged Collector, PerceivedChangedEventHandler perceivedChangedEventHandler)
    {
        this.Collector = Collector;
        this.perceivedChangedEventHandler = perceivedChangedEventHandler;

        // Attach the handler immediately on construction.
        Collector.PerceivedChanged += this.perceivedChangedEventHandler;
    }

    /// <summary>
    /// Temporarily removes the handler from the collector. The method removes the handler twice to ensure
    /// it is fully detached in cases where it might have been attached multiple times by mistake.
    /// Returns this token so callers can chain calls if needed.
    /// </summary>
    /// <returns>Returns the token instance for fluent usage.</returns>
    public IDisposable EventApply()
    {
        for (int i = 0; i < 2; i++)
        {
            Collector.PerceivedChanged -= perceivedChangedEventHandler;
        }

        return this;
    }

    /// <summary>
    /// Dispose re-attaches the handler to the collector. This pairs with <see cref="EventApply"/>
    /// to allow a scope-based temporary detachment.
    /// </summary>
    void IDisposable.Dispose()
    {
        Collector.PerceivedChanged += perceivedChangedEventHandler;
    }
}
