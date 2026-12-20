using System.Collections.Concurrent;
using System.Diagnostics;

namespace Tryit;

/// <summary>
/// Manages asynchronous and synchronous events, allowing retrieval or creation of events of specified types. Ensures
/// thread safety during event creation.
/// </summary>
public class EventManager : IEventManager
{
    /// <summary>
    /// The field that stores the async events value.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly ConcurrentDictionary<Type, object> asyncEvents = new();

    /// <summary>
    /// The field that stores the sync events value.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly ConcurrentDictionary<Type, object> syncEvents = new();

    /// <summary>
    /// Retrieves or creates an asynchronous event of a specified type.
    /// </summary>
    /// <typeparam name="T">Specifies the type of the asynchronous event to retrieve or create.</typeparam>
    /// <returns>An instance of an asynchronous event for the specified type.</returns>
    public IAsyncEvent<T> GetAsyncEvent<T>()
    {
        return (IAsyncEvent<T>)asyncEvents.GetOrAdd(typeof(T), _ => new AsyncEvent<T>());
    }

    /// <summary>
    /// Retrieves or creates an event of a specified type, ensuring thread safety during the creation process.
    /// </summary>
    /// <typeparam name="T">Specifies the type of the event to retrieve or create.</typeparam>
    /// <returns>Returns an instance of the event for the specified type.</returns>
    public IEvent<T> GetEvent<T>()
    {
        return (IEvent<T>)syncEvents.GetOrAdd(typeof(T), _ => new Event<T>());
    }
}

/// <summary>
/// Handles event publishing and subscription management for a specified channel, allowing actions to be triggered on
/// event occurrences.
/// </summary>
/// <typeparam name="T">Represents the type of event data that can be published and subscribed to within the event system.</typeparam>
public class Event<T> : IEvent<T>
{
    /// <summary>
    /// The field that stores the event maps value.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly SubscriptionStore<Subscription<T>> subscriptions = new();

    /// <summary>
    /// Sends an event to a predefined common channel for processing.
    /// </summary>
    /// <param name="event">The event to be published for handling in the system.</param>
    public void Publish(T @event)
    {
        PublishCore(null, @event);
    }

    /// <summary>
    /// Publishes an event to a specified channel, invoking all subscriptions associated with that channel.
    /// </summary>
    /// <param name="channel">Specifies the channel to which the event is published.</param>
    /// <param name="event">Represents the event data that will be sent to subscribers.</param>
    /// <exception cref="ArgumentNullException">Thrown when the channel parameter is null.</exception>
    public void Publish(string channel, T @event)
    {
        _ = channel ?? throw new ArgumentNullException(nameof(channel));
        PublishCore(channel, @event);
    }

    private void PublishCore(string? channel, T value)
    {
        Subscription<T>[] snapshot = subscriptions.Snapshot(channel);
        for (int i = snapshot.Length - 1; i >= 0; i--)
        {
            snapshot[i].Invoke(value);
        }
    }

    /// <summary>
    /// Subscribes to an event with a specified action and thread policy. It returns an unsubscribe interface for
    /// managing the subscription.
    /// </summary>
    /// <param name="subscribe">The action to be executed when the event is triggered.</param>
    /// <param name="threadPolicy">Determines the thread context in which the action will be executed.</param>
    /// <returns>An interface that allows for unsubscribing from the event.</returns>
    public IUnsubscrible Subscribe(Action<T> subscribe, EventThreadPolicy threadPolicy = EventThreadPolicy.Current)
    {
        return SubscribeCore(null, subscribe, threadPolicy);
    }

    /// <summary>
    /// Subscribes to a specified channel with a callback action and a threading policy.
    /// </summary>
    /// <param name="channel">Specifies the channel to which the subscription is made.</param>
    /// <param name="subscribe">Defines the action to be executed when an event is published on the specified channel.</param>
    /// <param name="threadPolicy">Indicates the threading policy for executing the callback action.</param>
    /// <returns>Returns an object that allows for unsubscribing from the channel.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the channel parameter is null.</exception>
    public IUnsubscrible Subscribe(string channel, Action<T> subscribe, EventThreadPolicy threadPolicy = EventThreadPolicy.Current)
    {
        _ = channel ?? throw new ArgumentNullException(nameof(channel));
        return SubscribeCore(channel, subscribe, threadPolicy);
    }

    private IUnsubscrible SubscribeCore(string? channel, Action<T> subscribe, EventThreadPolicy threadPolicy)
    {
        _ = subscribe ?? throw new ArgumentNullException(nameof(subscribe));
        EventPolicy.Validate(threadPolicy);
        return subscriptions.Add(channel, new Subscription<T>(subscribe, threadPolicy, SynchronizationContext.Current));
    }

    /// <summary>
    /// Handles subscriptions to a specified channel with a defined threading policy for execution.
    /// </summary>
    /// <typeparam name="TE">Represents the type of the input value used during the subscription process.</typeparam>
    /// <param name="Subscribe">Defines the action to be executed when a subscription event occurs.</param>
    /// <param name="ThreadPolicy">Indicates the threading policy that determines how the subscription action is executed.</param>
    /// <param name="Context">Provides the synchronization context for executing the subscription action if needed.</param>
    private record Subscription<TE>(Action<TE> Subscribe, EventThreadPolicy ThreadPolicy, SynchronizationContext? Context)
    {
        /// <summary>
        /// Executes a subscription method based on the specified threading policy.
        /// </summary>
        /// <param name="parameter">The input value used for the subscription process.</param>
        public void Invoke(TE parameter)
        {
            switch (ThreadPolicy)
            {
                case EventThreadPolicy.Current:
                    if (Context is null)
                    {
                        Subscribe(parameter);
                    }
                    else
                    {
                        Context.Post((_) => Subscribe(parameter), null);
                    }
                    break;
                case EventThreadPolicy.PublishThread:
                    Subscribe(parameter);
                    break;
                case EventThreadPolicy.NewThread:
                    if (!ThreadPool.QueueUserWorkItem(_ => Subscribe(parameter)))
                    {
                        throw new InvalidOperationException("Unable to queue the event callback.");
                    }

                    break;
            }
        }
    }
}

/// <summary>
/// Handles asynchronous event publishing and subscription management across specified channels.
/// </summary>
/// <typeparam name="T">Represents the type of event data that will be published and subscribed to.</typeparam>
public class AsyncEvent<T> : IAsyncEvent<T>
{
    /// <summary>
    /// The field that stores the event maps value.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly SubscriptionStore<SubscriptionAsync<T>> subscriptions = new();

    /// <summary>
    /// Asynchronously publishes an event to a common channel.
    /// </summary>
    /// <param name="event">The event to be published to the specified channel.</param>
    /// <returns>This method returns a Task representing the asynchronous operation.</returns>
    public TaskEx PublishAsync(T @event)
    {
        return PublishCoreAsync(null, @event);
    }

    /// <summary>
    /// Asynchronously publishes an event to a specified channel, invoking all relevant subscriptions.
    /// </summary>
    /// <param name="channel">Specifies the channel to which the event will be published.</param>
    /// <param name="event">Represents the event data that will be sent to the subscribers.</param>
    /// <returns>This method returns a Task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the channel parameter is null.</exception>
    public TaskEx PublishAsync(string channel, T @event)
    {
        _ = channel ?? throw new ArgumentNullException(nameof(channel));
        return PublishCoreAsync(channel, @event);
    }

    private async TaskEx PublishCoreAsync(string? channel, T value)
    {
        SubscriptionAsync<T>[] snapshot = subscriptions.Snapshot(channel);
        for (int i = snapshot.Length - 1; i >= 0; i--)
        {
            await snapshot[i].InvokeAsync(value).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Subscribes to an event with an asynchronous callback and a specified threading policy.
    /// </summary>
    /// <param name="subscribe">The asynchronous callback function to be invoked when the event occurs.</param>
    /// <param name="threadPolicy">Determines the threading context in which the callback will be executed.</param>
    /// <returns>An object that allows for unsubscribing from the event.</returns>
    public IUnsubscrible Subscribe(Func<T, Task> subscribe, EventThreadPolicy threadPolicy = EventThreadPolicy.Current)
    {
        return SubscribeCore(null, subscribe, threadPolicy);
    }

    /// <summary>
    /// Allows subscribing to a specified channel with an asynchronous callback and a defined threading policy.
    /// </summary>
    /// <param name="channel">Specifies the channel to which the subscription is made.</param>
    /// <param name="subscribe">Defines the asynchronous callback to be invoked when an event occurs on the specified channel.</param>
    /// <param name="threadPolicy">Indicates the threading policy to be used for executing the callback.</param>
    /// <returns>Returns an object that allows for unsubscribing from the channel.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the channel parameter is null.</exception>
    public IUnsubscrible Subscribe(string channel, Func<T, Task> subscribe, EventThreadPolicy threadPolicy = EventThreadPolicy.Current)
    {
        _ = channel ?? throw new ArgumentNullException(nameof(channel));
        return SubscribeCore(channel, subscribe, threadPolicy);
    }

    private IUnsubscrible SubscribeCore(string? channel, Func<T, Task> subscribe, EventThreadPolicy threadPolicy)
    {
        _ = subscribe ?? throw new ArgumentNullException(nameof(subscribe));
        EventPolicy.Validate(threadPolicy);
        return subscriptions.Add(channel, new SubscriptionAsync<T>(subscribe, threadPolicy, SynchronizationContext.Current));
    }

    /// <summary>
    /// Handles asynchronous subscriptions to a specified channel with a defined threading policy.
    /// </summary>
    /// <typeparam name="TE">Represents the type of the input value used in the subscription process.</typeparam>
    /// <param name="Subscribe">Defines the asynchronous action to be executed when an event occurs.</param>
    /// <param name="ThreadPolicy">Determines the threading behavior for executing the subscription action.</param>
    /// <param name="Context">Provides the synchronization context for managing thread execution.</param>
    private record SubscriptionAsync<TE>(Func<TE, Task> Subscribe, EventThreadPolicy ThreadPolicy, SynchronizationContext? Context)
    {
        /// <summary>
        /// Executes an asynchronous operation based on the specified threading policy.
        /// </summary>
        /// <param name="parameter">The input value used in the subscription process.</param>
        /// <returns>A task representing the asynchronous operation.</returns>
        public Task InvokeAsync(TE parameter)
        {
            switch (ThreadPolicy)
            {
                case EventThreadPolicy.Current:
                    if (Context is null)
                    {
                        return Subscribe(parameter);
                    }
                    else
                    {
                        TaskCompletionSource<bool> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

                        (SubscriptionAsync<TE>, TaskCompletionSource<bool>, TE) valueTuple = ValueTuple.Create(this, completion, parameter);

                        Context.Post(
                            static async o =>
                            {
                                (SubscriptionAsync<TE> subscription, TaskCompletionSource<bool> completion, TE parameter) = ((SubscriptionAsync<TE>, TaskCompletionSource<bool>, TE))o!;

                                try
                                {
                                    await subscription.Subscribe(parameter);

                                    completion.TrySetResult(true);
                                }
                                catch (OperationCanceledException)
                                {
                                    completion.TrySetCanceled();
                                }
                                catch (Exception exception)
                                {
                                    completion.TrySetException(exception);
                                }
                            },
                            valueTuple
                        );

                        return completion.Task;
                    }
                case EventThreadPolicy.PublishThread:
                {
                    return Subscribe(parameter);
                }
                case EventThreadPolicy.NewThread:
                {
                    (SubscriptionAsync<TE>, TE) valueTuple = ValueTuple.Create(this, parameter);

                    return Task.Factory.StartNew(
                        static (o) =>
                        {
                            (SubscriptionAsync<TE> subscription, TE parameter) = ((SubscriptionAsync<TE>, TE))o!;

                            subscription.Subscribe(parameter);
                        },
                        valueTuple
                    );
                }
                default:
                {
                    return Task.CompletedTask;
                }
            }
        }
    }
}

/// <summary>
/// Handles unsubscribing from events using a list of event mappings and a specific event. It releases resources by
/// removing the event from the list.
/// </summary>
public class Unsubscrible : IUnsubscrible
{
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private Action? unsubscribe;

    /// <summary>
    /// Initializes an instance for unsubscribing from events using a list of event mappings and a specific event.
    /// </summary>
    /// <param name="eventMaps">A collection of mappings that define the events to unsubscribe from.</param>
    /// <param name="event">The specific event that is targeted for unsubscription.</param>
    public Unsubscrible(List<object> eventMaps, object @event)
    {
        _ = eventMaps ?? throw new ArgumentNullException(nameof(eventMaps));
        _ = @event ?? throw new ArgumentNullException(nameof(@event));
        unsubscribe = () =>
        {
            lock (eventMaps)
            {
                for (int i = 0; i < eventMaps.Count; i++)
                {
                    if (ReferenceEquals(eventMaps[i], @event))
                    {
                        eventMaps.RemoveAt(i);
                        break;
                    }
                }
            }
        };
    }

    internal Unsubscrible(Action unsubscribe)
    {
        this.unsubscribe = unsubscribe;
    }

    /// <summary>Removes the subscription once and releases its references.</summary>
    void IDisposable.Dispose()
    {
        Interlocked.Exchange(ref unsubscribe, null)?.Invoke();
    }

    /// <summary>
    /// Unsubscribes from an event or service by calling the Dispose method on the IDisposable interface. This
    /// effectively releases resources.
    /// </summary>
    void IUnsubscrible.Unsubscribe()
    {
        ((IDisposable)this).Dispose();
    }
}
