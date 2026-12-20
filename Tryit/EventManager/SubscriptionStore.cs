namespace Tryit;

internal sealed class SubscriptionStore<TSubscription>
    where TSubscription : class
{
    private readonly object gate = new();
    private readonly Channel common = new();

    // Published dictionaries and subscription arrays must never be mutated.
    private Dictionary<string, Channel> channels = new(StringComparer.Ordinal);

    public IUnsubscrible Add(string? channel, TSubscription subscription)
    {
        lock (gate)
        {
            if (channel is null)
            {
                Add(common, subscription);
            }
            else if (channels.TryGetValue(channel, out Channel? existing))
            {
                Add(existing, subscription);
            }
            else
            {
                Channel entry = new();
                Add(entry, subscription);
                Dictionary<string, Channel> updated = new(channels, StringComparer.Ordinal) { [channel] = entry };
                Volatile.Write(ref channels, updated);
            }
        }

        return new Unsubscrible(() => Remove(channel, subscription));
    }

    public TSubscription[] Snapshot(string? channel)
    {
        if (channel is null)
        {
            return Volatile.Read(ref common.Subscriptions);
        }

        Dictionary<string, Channel> snapshot = Volatile.Read(ref channels);
        return snapshot.TryGetValue(channel, out Channel? entry) ? Volatile.Read(ref entry.Subscriptions) : Array.Empty<TSubscription>();
    }

    private static void Add(Channel channel, TSubscription subscription)
    {
        TSubscription[] current = channel.Subscriptions;
        TSubscription[] updated = new TSubscription[current.Length + 1];
        Array.Copy(current, updated, current.Length);
        updated[current.Length] = subscription;
        Volatile.Write(ref channel.Subscriptions, updated);
    }

    private void Remove(string? channel, TSubscription subscription)
    {
        lock (gate)
        {
            Channel entry;
            if (channel is null)
            {
                entry = common;
            }
            else if (!channels.TryGetValue(channel, out entry!))
            {
                return;
            }

            TSubscription[] current = entry.Subscriptions;
            for (var i = 0; i < current.Length; i++)
            {
                if (!ReferenceEquals(current[i], subscription))
                {
                    continue;
                }

                TSubscription[] updated = new TSubscription[current.Length - 1];
                Array.Copy(current, 0, updated, 0, i);
                Array.Copy(current, i + 1, updated, i, current.Length - i - 1);
                Volatile.Write(ref entry.Subscriptions, updated);
                if (channel is not null && updated.Length == 0)
                {
                    Dictionary<string, Channel> updatedChannels = new(channels, StringComparer.Ordinal);
                    updatedChannels.Remove(channel);
                    Volatile.Write(ref channels, updatedChannels);
                }
                return;
            }
        }
    }

    private sealed class Channel
    {
        public TSubscription[] Subscriptions = Array.Empty<TSubscription>();
    }
}

internal static class EventPolicy
{
    public static void Validate(EventThreadPolicy policy)
    {
        if (policy is not EventThreadPolicy.Current and not EventThreadPolicy.PublishThread and not EventThreadPolicy.NewThread)
        {
            throw new ArgumentOutOfRangeException(nameof(policy), policy, "Unknown event thread policy.");
        }
    }
}
