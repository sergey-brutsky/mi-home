using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MiHomeLib.Helpers;

internal interface IEventTaskTracker
{
    EventTaskTracker EventTasks { get; }
}

internal static class AsyncEvents
{
    private static readonly AsyncLocal<HandlerScope?> _handlerScope = new();

    private sealed class HandlerScope(object? owner, HandlerScope? parent)
    {
        public readonly object? Owner = owner;
        public readonly HandlerScope? Parent = parent;
        public volatile bool Active = true;
    }

    public static bool IsInsideEventHandlerFor(object owner)
    {
        for (var scope = _handlerScope.Value; scope is not null; scope = scope.Parent)
            if (scope.Active && ReferenceEquals(scope.Owner, owner)) return true;
        return false;
    }

    public static async Task InvokeAsync<T>(T handlers, Func<T, Task> invoke, Action<Exception> onError,
        CancellationToken cancellationToken, object? eventOwner = null) where T : Delegate
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Gateway2 must run the subscription code before dequeuing the next report.
        // The message loop can continue once the subscriber yields.
        Task Notify() => InvokeAsync(handlers, invoke, onError, eventOwner);
        var notification = eventOwner is IEventTaskTracker tracker
            ? tracker.EventTasks.Run(Notify)
            : Notify();
        var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using (cancellationToken.Register(() => cancelled.TrySetResult(true)))
        {
            await Task.WhenAny(notification, cancelled.Task).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            await notification.ConfigureAwait(false);
        }
    }

    public static Task InvokeAsync<T>(T handlers, Func<T, Task> invoke, Action<Exception> onError,
        object? eventOwner = null) where T : Delegate
    {
        if (handlers is null) return Task.CompletedTask;
        return Task.WhenAll(handlers.GetInvocationList().Cast<T>().Select(handler => InvokeOne(handler)));

        async Task InvokeOne(T handler)
        {
            var previous = _handlerScope.Value;
            var scope = new HandlerScope(eventOwner, previous);
            _handlerScope.Value = scope;
            try
            {
                var task = invoke(handler);
                if (task is not null) await task.ConfigureAwait(false);
            }
            catch (Exception exception) { onError(exception); }
            finally
            {
                scope.Active = false;
                _handlerScope.Value = previous;
            }
        }
    }
}
