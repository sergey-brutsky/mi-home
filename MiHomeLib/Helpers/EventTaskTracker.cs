using System;
using System.Threading.Tasks;

namespace MiHomeLib.Helpers;

internal sealed class EventTaskTracker
{
    private readonly object _sync = new();
    private int _running;
    private TaskCompletionSource<bool>? _drained;
    private bool _stopped;

    public Task Run(Func<Task> invoke)
    {
        lock (_sync)
        {
            if (_stopped) return Task.CompletedTask;
            _running++;
        }

        try
        {
            var task = invoke();
            if (!task.IsCompleted) return WaitAsync(task);
            Complete();
            return task;
        }
        catch (Exception exception)
        {
            Complete();
            return Task.FromException(exception);
        }
    }

    private async Task WaitAsync(Task task)
    {
        try { await task.ConfigureAwait(false); }
        finally { Complete(); }
    }

    private void Complete()
    {
        lock (_sync)
        {
            if (--_running != 0) return;
            _drained?.TrySetResult(true);
            _drained = null;
        }
    }

    public void Stop()
    {
        lock (_sync) _stopped = true;
    }

    public Task WhenCompleted()
    {
        lock (_sync)
            return _running == 0 ? Task.CompletedTask :
                (_drained ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
    }
}
