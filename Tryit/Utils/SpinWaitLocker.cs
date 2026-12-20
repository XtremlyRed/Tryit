using System.Diagnostics;

namespace Tryit;

/// <summary>Provides a lightweight, non-reentrant lock that spins while waiting for availability.</summary>
/// <remarks>
/// <para>Use this lock only for short, synchronous critical sections. Contention can consume CPU and no fairness is guaranteed.</para>
/// <para>This is a mutable value type: copying it creates an independent lock. Store it in a mutable field and do not
/// use it through a readonly field, property, or other expression that creates a copy. Both the default value and the
/// parameterless constructor create an unlocked instance.</para>
/// <para>The lock does not track ownership. Call <see cref="Unlock"/> exactly once after a successful <see cref="Lock"/>,
/// preferably in a <see langword="finally"/> block, and never enter it recursively or hold it across an await.</para>
/// </remarks>
public struct SpinWaitLocker
{
    /// <summary>Initializes an unlocked instance.</summary>
    public SpinWaitLocker() { }

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private int locker = 0;

    /// <summary>Waits until the lock is available and acquires it.</summary>
    /// <remarks>This method does not support cancellation or timeouts and may wait indefinitely.</remarks>
    public void Lock()
    {
        var spinWait = new SpinWait();
        while (true)
        {
            if (Volatile.Read(ref locker) == 0 && Interlocked.CompareExchange(ref locker, 1, 0) == 0)
            {
                return;
            }

            spinWait.SpinOnce();
        }
    }

    /// <summary>Releases the lock and makes preceding writes visible to a subsequent owner.</summary>
    /// <remarks>The caller must have acquired the lock and must not release it more than once.</remarks>
    public void Unlock()
    {
        Volatile.Write(ref locker, 0);
    }
}
