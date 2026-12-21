using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib.Helpers;
using Xunit;

namespace MiHomeUnitTests.Helpers;

public class TaskWaitingTests
{
    [Fact]
    public async Task Completion_Does_Not_Unwrap_The_Result()
    {
        var task = Task.FromException(new InvalidOperationException());
        Assert.True(await task.CompletesWithinAsync(TimeSpan.FromSeconds(1), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => task);
    }

    [Fact]
    public async Task Timeout_Leaves_The_Operation_Running()
    {
        var pending = new TaskCompletionSource<bool>();
        Assert.False(await pending.Task.CompletesWithinAsync(TimeSpan.FromMilliseconds(10), default));
        Assert.False(pending.Task.IsCompleted);
        pending.SetResult(true);
    }

    [Fact]
    public async Task Cancellation_Stops_An_Unbounded_Wait()
    {
        var pending = new TaskCompletionSource<bool>();
        using var cancellation = new CancellationTokenSource();
        var wait = pending.Task.CompletesWithinAsync(null, cancellation.Token);
        cancellation.Cancel();
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.False(pending.Task.IsCompleted);
    }

    [Fact]
    public async Task Abandoned_Failure_Is_Observed()
    {
        var failure = new InvalidOperationException();
        var unobserved = false;
        void Observe(object sender, UnobservedTaskExceptionEventArgs args)
        {
            if (args.Exception.InnerException == failure) unobserved = true;
        }

        TaskScheduler.UnobservedTaskException += Observe;
        try
        {
            var reference = await AbandonAsync(failure);
            for (var i = 0; i < 5 && reference.IsAlive; i++)
            {
                await Task.Delay(10);
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            Assert.False(reference.IsAlive);
            Assert.False(unobserved);
        }
        finally { TaskScheduler.UnobservedTaskException -= Observe; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> AbandonAsync(Exception failure)
    {
        var pending = new TaskCompletionSource<bool>();
        Assert.False(await pending.Task.CompletesWithinAsync(TimeSpan.Zero, default));
        pending.SetException(failure);
        return new WeakReference(pending.Task);
    }
}
