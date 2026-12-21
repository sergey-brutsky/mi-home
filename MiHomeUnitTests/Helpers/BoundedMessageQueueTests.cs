using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib.Helpers;
using Xunit;

namespace MiHomeUnitTests.Helpers;

public class BoundedMessageQueueTests
{
    [Fact]
    public void Count_Limit_Rejects_New_Messages_Without_Reordering()
    {
        var queue = new BoundedMessageQueue<int> { MaxCount = 2, MaxBytes = 20 };
        Assert.True(queue.TryEnqueue(1, 2));
        Assert.True(queue.TryEnqueue(2, 1));
        Assert.False(queue.TryEnqueue(3, 0));
        Assert.Equal(2, queue.Count);
        Assert.Equal(3, queue.Bytes);
        Assert.True(queue.TryDequeue(out var first));
        Assert.Equal(1, first);
        Assert.Equal(1, queue.Bytes);
        Assert.True(queue.TryDequeue(out var second));
        Assert.Equal(2, second);
        Assert.False(queue.TryDequeue(out _));
    }

    [Fact]
    public void Byte_Limit_Includes_Boundary_And_Rejects_Overflow()
    {
        var queue = new BoundedMessageQueue<int> { MaxCount = 3, MaxBytes = 10 };
        Assert.True(queue.TryEnqueue(1, 10));
        Assert.False(queue.TryEnqueue(2, 1));
        Assert.False(queue.TryEnqueue(3, int.MaxValue));
        Assert.Equal(10, queue.Bytes);
        Assert.True(queue.TryDequeue(out _));
        Assert.True(queue.TryEnqueue(4, 10));
    }

    [Fact]
    public void Changed_Limits_Apply_On_The_Next_Enqueue()
    {
        var queue = new BoundedMessageQueue<int> { MaxCount = 3, MaxBytes = 20 };
        Assert.True(queue.TryEnqueue(1, 5));
        queue.MaxCount = 1;
        Assert.False(queue.TryEnqueue(2, 1));
        queue.MaxCount = 2;
        queue.MaxBytes = 4;
        Assert.False(queue.TryEnqueue(3, 0));
        Assert.Equal(5, queue.Bytes);
        queue.MaxBytes = 6;
        Assert.True(queue.TryEnqueue(4, 1));
        Assert.True(queue.TryDequeue(out var first));
        Assert.Equal(1, first);
    }

    [Fact]
    public void Clear_Resets_Both_Limits()
    {
        var queue = new BoundedMessageQueue<int> { MaxCount = 1, MaxBytes = 10 };
        Assert.True(queue.TryEnqueue(1, 10));
        queue.Clear();
        Assert.Equal(0, queue.Count);
        Assert.Equal(0, queue.Bytes);
        Assert.False(queue.TryDequeue(out _));
        Assert.True(queue.TryEnqueue(2, 10));
    }

    [Fact]
    public async Task Concurrent_Producers_And_Consumers_Deliver_Each_Item_Once()
    {
        const int count = 1000;
        var queue = new BoundedMessageQueue<int> { MaxCount = 16, MaxBytes = 24 };
        var received = new ConcurrentBag<int>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var workers = Enumerable.Range(0, 4).SelectMany(index => new[]
        {
            Task.Run(async () =>
            {
                for (var i = 0; i < count; i++)
                    while (!queue.TryEnqueue(index * count + i, 2))
                    {
                        timeout.Token.ThrowIfCancellationRequested();
                        await Task.Yield();
                    }
            }),
            Task.Run(async () =>
            {
                for (var i = 0; i < count; i++)
                {
                    int item;
                    while (!queue.TryDequeue(out item))
                    {
                        timeout.Token.ThrowIfCancellationRequested();
                        await Task.Yield();
                    }
                    received.Add(item);
                }
            })
        });
        await Task.WhenAll(workers);
        Assert.Equal(Enumerable.Range(0, 4 * count), received.OrderBy(item => item));
        Assert.Equal(0, queue.Count);
        Assert.Equal(0, queue.Bytes);
    }
}
