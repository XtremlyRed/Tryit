using Tryit;

namespace System.Threading;

/// <summary>
/// Provides methods for posting synchronous actions and asynchronous operations to a <see cref="SynchronizationContext"/>.
/// </summary>
/// <remarks>
/// <para>
/// Each method delegates scheduling to the target context; execution order and threading depend on that context.
/// <c>Post</c> does not explicitly wait for completion. The context determines when the action runs and how its exceptions
/// are handled; a context may invoke it inline and propagate its exception to the caller.
/// </para>
/// <para>
/// <c>PostAsync</c> completes after the posted delegate finishes and propagates delegate or posting exceptions to the caller.
/// An <see cref="OperationCanceledException"/> results in a canceled returned operation. If the context discards a callback,
/// the returned operation cannot complete. Avoid synchronously blocking a thread needed by the target context.
/// </para>
/// <para>The asynchronous methods return <see cref="Task"/> on .NET Standard 2.0 and <c>ValueTask</c> on other targets.</para>
/// </remarks>
public static class SynchronizationContextExtensions
{
    extension(SynchronizationContext synchronizationContext)
    {
        /// <summary>Posts an action to the synchronization context without waiting for it to finish.</summary>
        /// <param name="action">The action to invoke on the context.</param>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
        public void Post(Action action)
        {
            _ = action ?? throw new ArgumentNullException(nameof(action), $"{nameof(action)} is null");
            synchronizationContext.Post(static action => ((Action)action!)(), action);
        }

        /// <summary>Posts an asynchronous operation to the synchronization context.</summary>
        /// <param name="funcTask">The delegate to invoke on the context, returning an operation to await.</param>
        /// <returns>An awaitable that completes when the delegate's operation finishes.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="funcTask"/> is <see langword="null"/>.</exception>
        public TaskCompletionSource PostAsync(Func<TaskEx> funcTask)
        {
            _ = funcTask ?? throw new ArgumentNullException(nameof(funcTask), $"{nameof(funcTask)} is null");

            TaskCompletionSource taskCompletionSource = new();

            ValueTuple<Func<TaskEx>, TaskCompletionSource> valueTuple = ValueTuple.Create(funcTask, taskCompletionSource);

            synchronizationContext.Post(
                static async valueTuple =>
                {
                    (Func<TaskEx> funcTask, TaskCompletionSource completion) = (ValueTuple<Func<TaskEx>, TaskCompletionSource>)valueTuple!;

                    try
                    {
                        await funcTask().ConfigureAwait(false);
                        completion.TrySetResult();
                    }
                    catch (Exception ex)
                    {
                        completion.TrySetException(ex);
                    }
                },
                valueTuple
            );

            return taskCompletionSource;
        }

        /// <summary>Posts an action with one argument to the synchronization context without waiting for it to finish.</summary>
        /// <typeparam name="TParameter">The type of the argument.</typeparam>
        /// <param name="parameter">The argument passed to the action.</param>
        /// <param name="action">The action to invoke on the context.</param>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
        public void Post<TParameter>(TParameter parameter, Action<TParameter> action)
        {
            _ = action ?? throw new ArgumentNullException(nameof(action), $"{nameof(action)} is null");

            ValueTuple<Action<TParameter>, TParameter> valueTuple = ValueTuple.Create(action, parameter);

            synchronizationContext.Post(
                static valueTuple =>
                {
                    (Action<TParameter> action, TParameter parameter) = (ValueTuple<Action<TParameter>, TParameter>)valueTuple!;

                    action(parameter);
                },
                valueTuple
            );
        }

        /// <summary>Posts an asynchronous operation with one argument to the synchronization context.</summary>
        /// <typeparam name="TParameter">The type of the argument.</typeparam>
        /// <param name="parameter">The argument passed to the delegate.</param>
        /// <param name="funcTask">The delegate to invoke on the context, returning an operation to await.</param>
        /// <returns>An awaitable that completes when the delegate's operation finishes.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="funcTask"/> is <see langword="null"/>.</exception>
        public TaskCompletionSource PostAsync<TParameter>(TParameter parameter, Func<TParameter, TaskEx> funcTask)
        {
            _ = funcTask ?? throw new ArgumentNullException(nameof(funcTask), $"{nameof(funcTask)} is null");

            TaskCompletionSource taskCompletionSource = new();

            ValueTuple<Func<TParameter, TaskEx>, TParameter, TaskCompletionSource> valueTuple = ValueTuple.Create(funcTask, parameter, taskCompletionSource);

            synchronizationContext.Post(
                static async valueTuple =>
                {
                    (Func<TParameter, TaskEx> funcTask, TParameter parameter, TaskCompletionSource completion) = (ValueTuple<Func<TParameter, TaskEx>, TParameter, TaskCompletionSource>)valueTuple!;

                    try
                    {
                        await funcTask(parameter).ConfigureAwait(false);

                        completion.TrySetResult();
                    }
                    catch (Exception ex)
                    {
                        completion.TrySetException(ex);
                    }
                },
                valueTuple
            );

            return taskCompletionSource;
        }

        /// <summary>Posts an action with two arguments to the synchronization context without waiting for it to finish.</summary>
        /// <typeparam name="T1">The type of the first argument.</typeparam>
        /// <typeparam name="T2">The type of the second argument.</typeparam>
        /// <param name="parameter1">The first argument passed to the action.</param>
        /// <param name="parameter2">The second argument passed to the action.</param>
        /// <param name="action">The action to invoke on the context.</param>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
        public void Post<T1, T2>(T1 parameter1, T2 parameter2, Action<T1, T2> action)
        {
            _ = action ?? throw new ArgumentNullException(nameof(action), $"{nameof(action)} is null");

            synchronizationContext.Post(
                static state =>
                {
                    (Action<T1, T2>? callback, T1? p1, T2? p2) = ((Action<T1, T2>, T1, T2))state!;
                    callback(p1, p2);
                },
                (action, parameter1, parameter2)
            );
        }

        /// <summary>Posts an asynchronous operation with two arguments to the synchronization context.</summary>
        /// <typeparam name="T1">The type of the first argument.</typeparam>
        /// <typeparam name="T2">The type of the second argument.</typeparam>
        /// <param name="parameter1">The first argument passed to the delegate.</param>
        /// <param name="parameter2">The second argument passed to the delegate.</param>
        /// <param name="funcTask">The delegate to invoke on the context, returning an operation to await.</param>
        /// <returns>An awaitable that completes when the delegate's operation finishes.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="funcTask"/> is <see langword="null"/>.</exception>
        public TaskCompletionSource PostAsync<T1, T2>(T1 parameter1, T2 parameter2, Func<T1, T2, TaskEx> funcTask)
        {
            _ = funcTask ?? throw new ArgumentNullException(nameof(funcTask), $"{nameof(funcTask)} is null");

            TaskCompletionSource taskCompletionSource = new();
            synchronizationContext.Post(
                static async state =>
                {
                    (Func<T1, T2, TaskEx>? callback, T1? p1, T2? p2, TaskCompletionSource? completion) = ((Func<T1, T2, TaskEx>, T1, T2, TaskCompletionSource))state!;
                    try
                    {
                        await callback(p1, p2).ConfigureAwait(false);
                        completion.TrySetResult();
                    }
                    catch (Exception ex)
                    {
                        completion.TrySetException(ex);
                    }
                },
                (funcTask, parameter1, parameter2, taskCompletionSource)
            );
            return taskCompletionSource;
        }

        /// <summary>Posts an action with three arguments to the synchronization context without waiting for it to finish.</summary>
        /// <typeparam name="T1">The type of the first argument.</typeparam>
        /// <typeparam name="T2">The type of the second argument.</typeparam>
        /// <typeparam name="T3">The type of the third argument.</typeparam>
        /// <param name="parameter1">The first argument passed to the action.</param>
        /// <param name="parameter2">The second argument passed to the action.</param>
        /// <param name="parameter3">The third argument passed to the action.</param>
        /// <param name="action">The action to invoke on the context.</param>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
        public void Post<T1, T2, T3>(T1 parameter1, T2 parameter2, T3 parameter3, Action<T1, T2, T3> action)
        {
            _ = action ?? throw new ArgumentNullException(nameof(action), $"{nameof(action)} is null");

            synchronizationContext.Post(
                static state =>
                {
                    (Action<T1, T2, T3>? callback, T1? p1, T2? p2, T3? p3) = ((Action<T1, T2, T3>, T1, T2, T3))state!;
                    callback(p1, p2, p3);
                },
                (action, parameter1, parameter2, parameter3)
            );
        }

        /// <summary>Posts an asynchronous operation with three arguments to the synchronization context.</summary>
        /// <typeparam name="T1">The type of the first argument.</typeparam>
        /// <typeparam name="T2">The type of the second argument.</typeparam>
        /// <typeparam name="T3">The type of the third argument.</typeparam>
        /// <param name="parameter1">The first argument passed to the delegate.</param>
        /// <param name="parameter2">The second argument passed to the delegate.</param>
        /// <param name="parameter3">The third argument passed to the delegate.</param>
        /// <param name="funcTask">The delegate to invoke on the context, returning an operation to await.</param>
        /// <returns>An awaitable that completes when the delegate's operation finishes.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="funcTask"/> is <see langword="null"/>.</exception>
        public TaskCompletionSource PostAsync<T1, T2, T3>(T1 parameter1, T2 parameter2, T3 parameter3, Func<T1, T2, T3, TaskEx> funcTask)
        {
            _ = funcTask ?? throw new ArgumentNullException(nameof(funcTask), $"{nameof(funcTask)} is null");

            TaskCompletionSource taskCompletionSource = new();
            synchronizationContext.Post(
                static async state =>
                {
                    (Func<T1, T2, T3, TaskEx>? callback, T1? p1, T2? p2, T3? p3, TaskCompletionSource? completion) = ((Func<T1, T2, T3, TaskEx>, T1, T2, T3, TaskCompletionSource))state!;
                    try
                    {
                        await callback(p1, p2, p3).ConfigureAwait(false);
                        completion.TrySetResult();
                    }
                    catch (Exception ex)
                    {
                        completion.TrySetException(ex);
                    }
                },
                (funcTask, parameter1, parameter2, parameter3, taskCompletionSource)
            );
            return taskCompletionSource;
        }

        /// <summary>Posts an action with four arguments to the synchronization context without waiting for it to finish.</summary>
        /// <typeparam name="T1">The type of the first argument.</typeparam>
        /// <typeparam name="T2">The type of the second argument.</typeparam>
        /// <typeparam name="T3">The type of the third argument.</typeparam>
        /// <typeparam name="T4">The type of the fourth argument.</typeparam>
        /// <param name="parameter1">The first argument passed to the action.</param>
        /// <param name="parameter2">The second argument passed to the action.</param>
        /// <param name="parameter3">The third argument passed to the action.</param>
        /// <param name="parameter4">The fourth argument passed to the action.</param>
        /// <param name="action">The action to invoke on the context.</param>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
        public void Post<T1, T2, T3, T4>(T1 parameter1, T2 parameter2, T3 parameter3, T4 parameter4, Action<T1, T2, T3, T4> action)
        {
            _ = action ?? throw new ArgumentNullException(nameof(action), $"{nameof(action)} is null");

            synchronizationContext.Post(
                static state =>
                {
                    (Action<T1, T2, T3, T4>? callback, T1? p1, T2? p2, T3? p3, T4? p4) = ((Action<T1, T2, T3, T4>, T1, T2, T3, T4))state!;
                    callback(p1, p2, p3, p4);
                },
                (action, parameter1, parameter2, parameter3, parameter4)
            );
        }

        /// <summary>Posts an asynchronous operation with four arguments to the synchronization context.</summary>
        /// <typeparam name="T1">The type of the first argument.</typeparam>
        /// <typeparam name="T2">The type of the second argument.</typeparam>
        /// <typeparam name="T3">The type of the third argument.</typeparam>
        /// <typeparam name="T4">The type of the fourth argument.</typeparam>
        /// <param name="parameter1">The first argument passed to the delegate.</param>
        /// <param name="parameter2">The second argument passed to the delegate.</param>
        /// <param name="parameter3">The third argument passed to the delegate.</param>
        /// <param name="parameter4">The fourth argument passed to the delegate.</param>
        /// <param name="funcTask">The delegate to invoke on the context, returning an operation to await.</param>
        /// <returns>An awaitable that completes when the delegate's operation finishes.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="funcTask"/> is <see langword="null"/>.</exception>
        public TaskCompletionSource PostAsync<T1, T2, T3, T4>(T1 parameter1, T2 parameter2, T3 parameter3, T4 parameter4, Func<T1, T2, T3, T4, TaskEx> funcTask)
        {
            _ = funcTask ?? throw new ArgumentNullException(nameof(funcTask), $"{nameof(funcTask)} is null");

            TaskCompletionSource taskCompletionSource = new();
            synchronizationContext.Post(
                static async state =>
                {
                    (Func<T1, T2, T3, T4, TaskEx>? callback, T1? p1, T2? p2, T3? p3, T4? p4, TaskCompletionSource? completion) = ((Func<T1, T2, T3, T4, TaskEx>, T1, T2, T3, T4, TaskCompletionSource))state!;
                    try
                    {
                        await callback(p1, p2, p3, p4).ConfigureAwait(false);
                        completion.TrySetResult();
                    }
                    catch (Exception ex)
                    {
                        completion.TrySetException(ex);
                    }
                },
                (funcTask, parameter1, parameter2, parameter3, parameter4, taskCompletionSource)
            );
            return taskCompletionSource;
        }

        /// <summary>Posts an action with five arguments to the synchronization context without waiting for it to finish.</summary>
        /// <typeparam name="T1">The type of the first argument.</typeparam>
        /// <typeparam name="T2">The type of the second argument.</typeparam>
        /// <typeparam name="T3">The type of the third argument.</typeparam>
        /// <typeparam name="T4">The type of the fourth argument.</typeparam>
        /// <typeparam name="T5">The type of the fifth argument.</typeparam>
        /// <param name="parameter1">The first argument passed to the action.</param>
        /// <param name="parameter2">The second argument passed to the action.</param>
        /// <param name="parameter3">The third argument passed to the action.</param>
        /// <param name="parameter4">The fourth argument passed to the action.</param>
        /// <param name="parameter5">The fifth argument passed to the action.</param>
        /// <param name="action">The action to invoke on the context.</param>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
        public void Post<T1, T2, T3, T4, T5>(T1 parameter1, T2 parameter2, T3 parameter3, T4 parameter4, T5 parameter5, Action<T1, T2, T3, T4, T5> action)
        {
            _ = action ?? throw new ArgumentNullException(nameof(action), $"{nameof(action)} is null");

            synchronizationContext.Post(
                static state =>
                {
                    (Action<T1, T2, T3, T4, T5>? callback, T1? p1, T2? p2, T3? p3, T4? p4, T5? p5) = ((Action<T1, T2, T3, T4, T5>, T1, T2, T3, T4, T5))state!;
                    callback(p1, p2, p3, p4, p5);
                },
                (action, parameter1, parameter2, parameter3, parameter4, parameter5)
            );
        }

        /// <summary>Posts an asynchronous operation with five arguments to the synchronization context.</summary>
        /// <typeparam name="T1">The type of the first argument.</typeparam>
        /// <typeparam name="T2">The type of the second argument.</typeparam>
        /// <typeparam name="T3">The type of the third argument.</typeparam>
        /// <typeparam name="T4">The type of the fourth argument.</typeparam>
        /// <typeparam name="T5">The type of the fifth argument.</typeparam>
        /// <param name="parameter1">The first argument passed to the delegate.</param>
        /// <param name="parameter2">The second argument passed to the delegate.</param>
        /// <param name="parameter3">The third argument passed to the delegate.</param>
        /// <param name="parameter4">The fourth argument passed to the delegate.</param>
        /// <param name="parameter5">The fifth argument passed to the delegate.</param>
        /// <param name="funcTask">The delegate to invoke on the context, returning an operation to await.</param>
        /// <returns>An awaitable that completes when the delegate's operation finishes.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="funcTask"/> is <see langword="null"/>.</exception>
        public TaskCompletionSource PostAsync<T1, T2, T3, T4, T5>(T1 parameter1, T2 parameter2, T3 parameter3, T4 parameter4, T5 parameter5, Func<T1, T2, T3, T4, T5, TaskEx> funcTask)
        {
            _ = funcTask ?? throw new ArgumentNullException(nameof(funcTask), $"{nameof(funcTask)} is null");

            TaskCompletionSource taskCompletionSource = new();
            synchronizationContext.Post(
                static async state =>
                {
                    (Func<T1, T2, T3, T4, T5, TaskEx>? callback, T1? p1, T2? p2, T3? p3, T4? p4, T5? p5, TaskCompletionSource? completion) = ((Func<T1, T2, T3, T4, T5, TaskEx>, T1, T2, T3, T4, T5, TaskCompletionSource))state!;
                    try
                    {
                        await callback(p1, p2, p3, p4, p5).ConfigureAwait(false);
                        completion.TrySetResult();
                    }
                    catch (Exception ex)
                    {
                        completion.TrySetException(ex);
                    }
                },
                (funcTask, parameter1, parameter2, parameter3, parameter4, parameter5, taskCompletionSource)
            );
            return taskCompletionSource;
        }

        /// <summary>Posts an action with six arguments to the synchronization context without waiting for it to finish.</summary>
        /// <typeparam name="T1">The type of the first argument.</typeparam>
        /// <typeparam name="T2">The type of the second argument.</typeparam>
        /// <typeparam name="T3">The type of the third argument.</typeparam>
        /// <typeparam name="T4">The type of the fourth argument.</typeparam>
        /// <typeparam name="T5">The type of the fifth argument.</typeparam>
        /// <typeparam name="T6">The type of the sixth argument.</typeparam>
        /// <param name="parameter1">The first argument passed to the action.</param>
        /// <param name="parameter2">The second argument passed to the action.</param>
        /// <param name="parameter3">The third argument passed to the action.</param>
        /// <param name="parameter4">The fourth argument passed to the action.</param>
        /// <param name="parameter5">The fifth argument passed to the action.</param>
        /// <param name="parameter6">The sixth argument passed to the action.</param>
        /// <param name="action">The action to invoke on the context.</param>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
        public void Post<T1, T2, T3, T4, T5, T6>(T1 parameter1, T2 parameter2, T3 parameter3, T4 parameter4, T5 parameter5, T6 parameter6, Action<T1, T2, T3, T4, T5, T6> action)
        {
            _ = action ?? throw new ArgumentNullException(nameof(action), $"{nameof(action)} is null");

            synchronizationContext.Post(
                static state =>
                {
                    (Action<T1, T2, T3, T4, T5, T6>? callback, T1? p1, T2? p2, T3? p3, T4? p4, T5? p5, T6? p6) = ((Action<T1, T2, T3, T4, T5, T6>, T1, T2, T3, T4, T5, T6))state!;
                    callback(p1, p2, p3, p4, p5, p6);
                },
                (action, parameter1, parameter2, parameter3, parameter4, parameter5, parameter6)
            );
        }

        /// <summary>Posts an asynchronous operation with six arguments to the synchronization context.</summary>
        /// <typeparam name="T1">The type of the first argument.</typeparam>
        /// <typeparam name="T2">The type of the second argument.</typeparam>
        /// <typeparam name="T3">The type of the third argument.</typeparam>
        /// <typeparam name="T4">The type of the fourth argument.</typeparam>
        /// <typeparam name="T5">The type of the fifth argument.</typeparam>
        /// <typeparam name="T6">The type of the sixth argument.</typeparam>
        /// <param name="parameter1">The first argument passed to the delegate.</param>
        /// <param name="parameter2">The second argument passed to the delegate.</param>
        /// <param name="parameter3">The third argument passed to the delegate.</param>
        /// <param name="parameter4">The fourth argument passed to the delegate.</param>
        /// <param name="parameter5">The fifth argument passed to the delegate.</param>
        /// <param name="parameter6">The sixth argument passed to the delegate.</param>
        /// <param name="funcTask">The delegate to invoke on the context, returning an operation to await.</param>
        /// <returns>An awaitable that completes when the delegate's operation finishes.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="funcTask"/> is <see langword="null"/>.</exception>
        public TaskCompletionSource PostAsync<T1, T2, T3, T4, T5, T6>(T1 parameter1, T2 parameter2, T3 parameter3, T4 parameter4, T5 parameter5, T6 parameter6, Func<T1, T2, T3, T4, T5, T6, TaskEx> funcTask)
        {
            _ = funcTask ?? throw new ArgumentNullException(nameof(funcTask), $"{nameof(funcTask)} is null");

            TaskCompletionSource taskCompletionSource = new();
            synchronizationContext.Post(
                static async state =>
                {
                    (Func<T1, T2, T3, T4, T5, T6, TaskEx>? callback, T1? p1, T2? p2, T3? p3, T4? p4, T5? p5, T6? p6, TaskCompletionSource? completion) = ((Func<T1, T2, T3, T4, T5, T6, TaskEx>, T1, T2, T3, T4, T5, T6, TaskCompletionSource))state!;
                    try
                    {
                        await callback(p1, p2, p3, p4, p5, p6).ConfigureAwait(false);
                        completion.TrySetResult();
                    }
                    catch (Exception ex)
                    {
                        completion.TrySetException(ex);
                    }
                },
                (funcTask, parameter1, parameter2, parameter3, parameter4, parameter5, parameter6, taskCompletionSource)
            );
            return taskCompletionSource;
        }

        /// <summary>Posts an action with seven arguments to the synchronization context without waiting for it to finish.</summary>
        /// <typeparam name="T1">The type of the first argument.</typeparam>
        /// <typeparam name="T2">The type of the second argument.</typeparam>
        /// <typeparam name="T3">The type of the third argument.</typeparam>
        /// <typeparam name="T4">The type of the fourth argument.</typeparam>
        /// <typeparam name="T5">The type of the fifth argument.</typeparam>
        /// <typeparam name="T6">The type of the sixth argument.</typeparam>
        /// <typeparam name="T7">The type of the seventh argument.</typeparam>
        /// <param name="parameter1">The first argument passed to the action.</param>
        /// <param name="parameter2">The second argument passed to the action.</param>
        /// <param name="parameter3">The third argument passed to the action.</param>
        /// <param name="parameter4">The fourth argument passed to the action.</param>
        /// <param name="parameter5">The fifth argument passed to the action.</param>
        /// <param name="parameter6">The sixth argument passed to the action.</param>
        /// <param name="parameter7">The seventh argument passed to the action.</param>
        /// <param name="action">The action to invoke on the context.</param>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
        public void Post<T1, T2, T3, T4, T5, T6, T7>(T1 parameter1, T2 parameter2, T3 parameter3, T4 parameter4, T5 parameter5, T6 parameter6, T7 parameter7, Action<T1, T2, T3, T4, T5, T6, T7> action)
        {
            _ = action ?? throw new ArgumentNullException(nameof(action), $"{nameof(action)} is null");

            synchronizationContext.Post(
                static state =>
                {
                    (Action<T1, T2, T3, T4, T5, T6, T7>? callback, T1? p1, T2? p2, T3? p3, T4? p4, T5? p5, T6? p6, T7? p7) = ((Action<T1, T2, T3, T4, T5, T6, T7>, T1, T2, T3, T4, T5, T6, T7))state!;
                    callback(p1, p2, p3, p4, p5, p6, p7);
                },
                (action, parameter1, parameter2, parameter3, parameter4, parameter5, parameter6, parameter7)
            );
        }

        /// <summary>Posts an asynchronous operation with seven arguments to the synchronization context.</summary>
        /// <typeparam name="T1">The type of the first argument.</typeparam>
        /// <typeparam name="T2">The type of the second argument.</typeparam>
        /// <typeparam name="T3">The type of the third argument.</typeparam>
        /// <typeparam name="T4">The type of the fourth argument.</typeparam>
        /// <typeparam name="T5">The type of the fifth argument.</typeparam>
        /// <typeparam name="T6">The type of the sixth argument.</typeparam>
        /// <typeparam name="T7">The type of the seventh argument.</typeparam>
        /// <param name="parameter1">The first argument passed to the delegate.</param>
        /// <param name="parameter2">The second argument passed to the delegate.</param>
        /// <param name="parameter3">The third argument passed to the delegate.</param>
        /// <param name="parameter4">The fourth argument passed to the delegate.</param>
        /// <param name="parameter5">The fifth argument passed to the delegate.</param>
        /// <param name="parameter6">The sixth argument passed to the delegate.</param>
        /// <param name="parameter7">The seventh argument passed to the delegate.</param>
        /// <param name="funcTask">The delegate to invoke on the context, returning an operation to await.</param>
        /// <returns>An awaitable that completes when the delegate's operation finishes.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="funcTask"/> is <see langword="null"/>.</exception>
        public TaskCompletionSource PostAsync<T1, T2, T3, T4, T5, T6, T7>(T1 parameter1, T2 parameter2, T3 parameter3, T4 parameter4, T5 parameter5, T6 parameter6, T7 parameter7, Func<T1, T2, T3, T4, T5, T6, T7, TaskEx> funcTask)
        {
            _ = funcTask ?? throw new ArgumentNullException(nameof(funcTask), $"{nameof(funcTask)} is null");

            TaskCompletionSource taskCompletionSource = new();
            synchronizationContext.Post(
                static async state =>
                {
                    (Func<T1, T2, T3, T4, T5, T6, T7, TaskEx>? callback, T1? p1, T2? p2, T3? p3, T4? p4, T5? p5, T6? p6, T7? p7, TaskCompletionSource? completion) = ((Func<T1, T2, T3, T4, T5, T6, T7, TaskEx>, T1, T2, T3, T4, T5, T6, T7, TaskCompletionSource))state!;
                    try
                    {
                        await callback(p1, p2, p3, p4, p5, p6, p7).ConfigureAwait(false);
                        completion.TrySetResult();
                    }
                    catch (Exception ex)
                    {
                        completion.TrySetException(ex);
                    }
                },
                (funcTask, parameter1, parameter2, parameter3, parameter4, parameter5, parameter6, parameter7, taskCompletionSource)
            );
            return taskCompletionSource;
        }
    }
}
