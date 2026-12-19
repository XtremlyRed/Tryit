using System.Diagnostics;

namespace Tryit;

/// <summary>
/// Extension helpers for <see cref="SemaphoreSlim"/> that provide an IDisposable-based
/// exclusive lock pattern. The extensions return an <see cref="IDisposable"/> token which
/// will release the semaphore when disposed. This allows usage like:
/// <code>
/// using (semaphore.UseExclusiveLock()) { /* critical section */ }
/// </code>
/// An object pool is used internally to avoid allocating disposable tokens repeatedly.
/// </summary>
internal static class SemaphoreSlimExtensions
{
    /// <summary>
    /// Synchronously waits to enter the provided <see cref="SemaphoreSlim"/> and returns
    /// an <see cref="IDisposable"/> token that will release the semaphore (and return
    /// the token to the internal pool) when disposed.
    /// </summary>
    /// <param name="semaphoreSlim">The semaphore to enter. Must not be null.</param>
    /// <returns>An IDisposable which releases the semaphore on disposal.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="semaphoreSlim"/> is null.</exception>
    public static ExclusiveLock UseExclusiveLock(this SemaphoreSlim semaphoreSlim)
    {
        _ = semaphoreSlim ?? throw new ArgumentNullException(nameof(semaphoreSlim));

        // Wait synchronously for the semaphore slot.
        semaphoreSlim.Wait();

        ExclusiveLock exclusiveLock = new(semaphoreSlim);

        return exclusiveLock;
    }

    /// <summary>
    /// Asynchronously waits to enter the provided <see cref="SemaphoreSlim"/> and returns
    /// an <see cref="IDisposable"/> token that will release the semaphore (and return
    /// the token to the internal pool) when disposed. The return type uses <see cref="Task"/>
    /// on modern frameworks to avoid allocations when the wait completes synchronously.
    /// </summary>
    /// <param name="semaphoreSlim">The semaphore to enter. Must not be null.</param>
    /// <returns>A task-like object that yields an IDisposable token to release the semaphore.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="semaphoreSlim"/> is null.</exception>
    public static async TaskExIDisposable UseExclusiveLockAsync(this SemaphoreSlim semaphoreSlim)
    {
        _ = semaphoreSlim ?? throw new ArgumentNullException(nameof(semaphoreSlim));

        await semaphoreSlim.WaitAsync().ConfigureAwait(false);

        ExclusiveLock exclusiveLock = new(semaphoreSlim);

        return exclusiveLock;
    }

    /// <summary>
    /// Lightweight token returned by the extension methods. It holds a reference to the acquired
    /// semaphore and releases it when disposed.
    /// </summary>
    /// <param name="semaphore">The acquired semaphore to release when the token is disposed, or null.</param>
    public struct ExclusiveLock(SemaphoreSlim? semaphore) : IDisposable
    {
        /// <summary>
        /// Semaphore associated with this token. Cleared on dispose to avoid releasing it twice
        /// through the same token instance.
        /// </summary>
        [DebuggerBrowsable(DebuggerBrowsableState.Never)]
        private SemaphoreSlim? semaphore = semaphore;

        /// <summary>
        /// Releases the semaphore once through this token instance. The implementation exchanges
        /// the semaphore field to null before releasing it, preventing concurrent calls on the same
        /// instance from releasing it more than once.
        /// </summary>
        void IDisposable.Dispose()
        {
            if (Interlocked.Exchange(ref semaphore, null) is SemaphoreSlim slim)
            {
                slim.Release();
            }
        }
    }
}
