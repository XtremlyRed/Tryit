using System.Diagnostics;

namespace Tryit;

/// <summary>
/// Provides disposal-based extension methods for acquiring <see cref="ReaderWriterLockSlim"/> locks.
/// </summary>
/// <remarks>
/// Each method returns a token that automatically releases the acquired lock when it is disposed.
/// The recommended usage is to wrap the token in a <c>using</c> statement or declaration.
/// </remarks>
public static class ReaderWriterLockSlimExtensions
{
    /// <summary>Provides scoped acquisition operations for a reader-writer lock.</summary>
    /// <param name="readerWriterLockSlim">The lock to acquire through these operations.</param>
    extension(ReaderWriterLockSlim readerWriterLockSlim)
    {
        /// <summary>
        /// Acquires this lock in write mode and returns a token that releases it when disposed.
        /// </summary>
        /// <returns>
        /// A <see cref="ReaderWriterLockSlimToken"/> that exits write mode when disposed.
        /// </returns>
        /// <remarks>
        /// Write mode is exclusive: no other thread can enter read or write mode while the lock is held.
        /// Use this mode for operations that modify data protected by the lock.
        /// </remarks>
        public ReaderWriterLockSlimToken UseWriteLock()
        {
            _ = readerWriterLockSlim ?? throw new ArgumentNullException(nameof(readerWriterLockSlim), "readerWriterLockSlim is null");

            return new ReaderWriterLockSlimToken(readerWriterLockSlim, LockType.Write);
        }

        /// <summary>
        /// Acquires this lock in read mode and returns a token that releases it when disposed.
        /// </summary>
        /// <returns>
        /// A <see cref="ReaderWriterLockSlimToken"/> that exits read mode when disposed.
        /// </returns>
        /// <remarks>
        /// Read mode permits multiple threads to read protected data concurrently, but blocks writers
        /// until all read locks held by active tokens have been released.
        /// </remarks>
        public ReaderWriterLockSlimToken UseReadLock()
        {
            _ = readerWriterLockSlim ?? throw new ArgumentNullException(nameof(readerWriterLockSlim), "readerWriterLockSlim is null");

            return new ReaderWriterLockSlimToken(readerWriterLockSlim, LockType.Read);
        }

        /// <summary>
        /// Acquires this lock in upgradeable-read mode and returns a token that releases it when disposed.
        /// </summary>
        /// <returns>
        /// A <see cref="ReaderWriterLockSlimToken"/> that exits upgradeable-read mode when disposed.
        /// </returns>
        /// <remarks>
        /// Upgradeable-read mode allows the thread to hold a read lock while reserving the option to
        /// upgrade to write mode. Use this mode when an operation may need to modify protected state
        /// after inspecting it. Only one thread can hold upgradeable-read mode at a time.
        /// </remarks>
        public ReaderWriterLockSlimToken UseUpgradeableReadLock()
        {
            _ = readerWriterLockSlim ?? throw new ArgumentNullException(nameof(readerWriterLockSlim), "readerWriterLockSlim is null");

            return new ReaderWriterLockSlimToken(readerWriterLockSlim, LockType.UpgradeableRead);
        }

    }


    /// <summary>
    /// Represents a <see cref="ReaderWriterLockSlim"/> lock acquired for a scoped operation.
    /// </summary>
    /// <remarks>
    /// A token releases the matching lock mode through explicit <see cref="IDisposable.Dispose"/>.
    /// Use the token with a <c>using</c> statement or declaration so that the lock is released even
    /// when the scoped operation throws an exception.
    /// </remarks>
    public readonly struct ReaderWriterLockSlimToken : IDisposable
    {

        /// <summary>The lock whose acquired mode is released when this token is disposed.</summary>
        [DebuggerBrowsable(DebuggerBrowsableState.Never)]
        private readonly ReaderWriterLockSlim readerWriterLockSlim;


        /// <summary>
        /// Gets the lock mode held by this token.
        /// </summary>
        [DebuggerBrowsable(DebuggerBrowsableState.Never)]
        public readonly LockType LockType;

        /// <summary>
        /// Initializes a token and immediately enters the requested lock mode.
        /// </summary>
        /// <param name="readerWriterLockSlim">The lock to acquire.</param>
        /// <param name="lockType">The lock mode to acquire.</param>
        internal ReaderWriterLockSlimToken(ReaderWriterLockSlim readerWriterLockSlim, LockType lockType)
        {
            LockType = lockType;

            this.readerWriterLockSlim = readerWriterLockSlim;

            if (lockType == LockType.Write)
            {
                this.readerWriterLockSlim.EnterWriteLock();
            }
            else if (lockType == LockType.Read)
            {
                this.readerWriterLockSlim.EnterReadLock();
            }
            else if (lockType == LockType.UpgradeableRead)
            {
                this.readerWriterLockSlim.EnterUpgradeableReadLock();
            }
            else
            {
                throw new InvalidOperationException($"invalid lock type : {lockType}");
            }

        }

        /// <summary>
        /// Releases the lock mode held by this token.
        /// </summary>
        /// <remarks>
        /// This member is implemented explicitly by <see cref="IDisposable.Dispose"/>. It exits the
        /// lock mode recorded at construction time. Dispose the token exactly once.
        /// </remarks>
        void IDisposable.Dispose()
        {
            if (LockType == LockType.Write)
            {
                readerWriterLockSlim.ExitWriteLock();
            }
            else if (LockType == LockType.Read)
            {
                readerWriterLockSlim.ExitReadLock();
            }
            else if (LockType == LockType.UpgradeableRead)
            {
                readerWriterLockSlim.ExitUpgradeableReadLock();
            }
        }
    }


    /// <summary>
    /// Specifies the lock mode represented by a <see cref="ReaderWriterLockSlimToken"/>.
    /// </summary>
    public enum LockType
    {
        /// <summary>
        /// Exclusive write mode. No other reader or writer can hold the lock concurrently.
        /// </summary>
        Write,

        /// <summary>
        /// Shared read mode. Other readers may hold the lock concurrently, while writers are excluded.
        /// </summary>
        Read,

        /// <summary>
        /// Upgradeable read mode that allows a future upgrade to write mode.
        /// </summary>
        UpgradeableRead
    }

}