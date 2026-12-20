namespace Tryit;

#if NETSTANDARD2_0

public sealed class TaskCompletionSource : TaskCompletionSource<bool>
{
    public void TrySetResult()
    {
        base.TrySetResult(true);
    }
}

#endif
