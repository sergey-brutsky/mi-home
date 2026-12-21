using System;
using System.Threading;
using System.Threading.Tasks;

namespace MiHomeLib.Helpers;

internal static class TaskWaiting
{
    /// <returns>True when the task completed, false when the timeout elapsed first.</returns>
    /// <exception cref="OperationCanceledException">The token was canceled first.</exception>
    public static async Task<bool> CompletesWithinAsync(this Task task, TimeSpan? timeout, CancellationToken cancellationToken) =>
        await task.CompletesWithinAsync(timeout, cancellationToken, Task.Delay).ConfigureAwait(false);

    // Keep the command tracker's injectable clock for deterministic acknowledgement deadlines.
    internal static async Task<bool> CompletesWithinAsync(this Task task, TimeSpan? timeout,
        CancellationToken cancellationToken, Func<TimeSpan, CancellationToken, Task> delay)
    {
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var deadline = delay(timeout ?? Timeout.InfiniteTimeSpan, timer.Token);
        if (await Task.WhenAny(task, deadline).ConfigureAwait(false) == task)
        {
            timer.Cancel();
            return true;
        }

        // The underlying operation may still fail after its last waiter has left.
        _ = task.ContinueWith(failed => failed.Exception, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        cancellationToken.ThrowIfCancellationRequested();
        return false;
    }
}
