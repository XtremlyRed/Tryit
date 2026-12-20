using System.Diagnostics;

namespace Tryit;

#if NETSTANDARD2_0

/// <summary>
/// Represents the completion of a task without a meaningful result.
/// </summary>
public sealed class TaskCompletionSource : TaskCompletionSource<bool>
{
    /// <summary>
    /// Attempts to complete the task successfully.
    /// </summary>
    public void TrySetResult()
    {
        base.TrySetResult(true);
    }
}

#endif
