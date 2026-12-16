using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib.Helpers;

namespace MiHomeLib.MqttGateway.Discovery;

// The gateway serializes mutations with device registration under _initializationLock.
internal sealed class DiscoveryMessageBuffer
{
    private const int UnconfirmedDeviceLimit = 16;

    private sealed class DeviceQueue
    {
        public bool Confirmed;
        public int Bytes;
        public readonly LinkedList<Report> Reports = new();
    }

    private readonly record struct Report(Action<JsonElement> Dispatch, JsonElement Message, DateTime ReceivedAt, int Bytes);

    private readonly Dictionary<string, DeviceQueue> _devices = new();
    private TaskCompletionSource<Exception> _failure = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Exception? _exception;
    private bool _acceptUnknown;
    private int _messages;
    private int _bytes;
    private int _unconfirmedMessages;
    private int _unconfirmedBytes;

    internal int MaxMessages { get; set; } = 256;
    internal int MaxBytes { get; set; } = 8 * 1024 * 1024;
    internal int Count => _devices.Count;
    internal bool Active { get; private set; }
    internal Task Failure => _failure.Task;

    internal void Begin()
    {
        _failure = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _exception = null;
        Active = _acceptUnknown = true;
    }

    internal void Confirm(string did)
    {
        if (!_devices.TryGetValue(did, out var queue)) _devices.Add(did, queue = new());
        if (queue.Confirmed) return;
        _unconfirmedMessages -= queue.Reports.Count;
        _unconfirmedBytes -= queue.Bytes;
        queue.Confirmed = true;
    }

    internal void FinishConfirmation()
    {
        _acceptUnknown = false;
        foreach (var did in _devices.Keys.ToArray())
            if (!_devices[did].Confirmed) Remove(did);
    }

    internal void End(Func<string, bool> keep)
    {
        Active = _acceptUnknown = false;
        foreach (var did in _devices.Keys.ToArray())
            if (!keep(did)) Remove(did);
    }

    internal void ThrowIfFailed()
    {
        if (Volatile.Read(ref _exception) is { } failure) throw failure;
    }

    internal void DispatchOrBuffer(string? did, JsonElement message, Action<JsonElement> dispatch, bool allowUnknown,
        string? originalText = null)
    {
        if (did is null || (!_devices.TryGetValue(did, out var queue) && !allowUnknown))
        {
            dispatch(message);
            return;
        }

        if (Failure.IsCompleted) return;
        var bytes = Encoding.UTF8.GetByteCount(originalText ?? message.GetRawText());
        if (queue?.Confirmed != true && !MakeRoomForUnconfirmed(queue, message, bytes))
        {
            MiHomeMetrics.RecordMessageDropped("Mqtt", "unconfirmed_device_buffer");
            return;
        }
        if (_messages >= MaxMessages || bytes > MaxBytes - _bytes)
        {
            MiHomeMetrics.RecordMessageDropped("Mqtt", "buffer_full");
            var failure = new IOException("MQTT discovery buffer is full. Reports were lost; retry discovery.");
            _exception = failure;
            _failure.TrySetResult(failure);
            foreach (var pending in _devices.Values)
            {
                pending.Reports.Clear();
                pending.Bytes = 0;
            }
            _messages = _bytes = _unconfirmedMessages = _unconfirmedBytes = 0;
            return;
        }

        if (queue is null) _devices.Add(did, queue = new());
        queue.Reports.AddLast(new Report(dispatch, message.Clone(), MessageReception.UtcNow, bytes));
        AdjustCounts(queue, 1, bytes);
    }

    private bool MakeRoomForUnconfirmed(DeviceQueue? queue, JsonElement message, int bytes)
    {
        if (!_acceptUnknown || bytes > MaxBytes / 2) return false;
        var available = Math.Min(MaxBytes / 2 - _unconfirmedBytes, MaxBytes - _bytes);
        if ((queue?.Reports.Count ?? 0) < UnconfirmedDeviceLimit &&
            _unconfirmedMessages < MaxMessages / 2 && _messages < MaxMessages && bytes <= available)
            return true;

        // Only reclaim space from this device. Never displace a click, contact change or mixed report.
        if (queue is null || _unconfirmedMessages > MaxMessages / 2 || _messages > MaxMessages) return false;
        var (incoming, invalid) = DiscoveryReading.Classify(message);
        if (invalid) return false;
        var seen = new HashSet<string>();
        if (incoming != null) seen.Add(incoming);
        LinkedListNode<Report>? invalidReading = null;
        LinkedListNode<Report>? superseded = null;
        LinkedListNode<Report>? oldest = null;
        for (var node = queue.Reports.Last; node != null; node = node.Previous)
        {
            var (key, invalidSample) = DiscoveryReading.Classify(node.Value.Message);
            if (key is null) continue;
            if (invalidSample)
            {
                if (bytes <= available + node.Value.Bytes) invalidReading = node;
                continue;
            }
            var repeated = !seen.Add(key);
            if (bytes > available + node.Value.Bytes) continue;
            if (repeated) superseded = node;
            oldest = node;
        }

        // An event can also replace a reading that has no newer sample.
        var victim = invalidReading ?? superseded ?? (incoming is null ? oldest : null);
        if (victim is null) return false;
        queue.Reports.Remove(victim);
        AdjustCounts(queue, -1, -victim.Value.Bytes);
        MiHomeMetrics.RecordMessageDropped("Mqtt", "unconfirmed_device_buffer");
        return true;
    }

    internal void ReplayAndRemove(string did, CancellationToken lifetime)
    {
        if (!_devices.TryGetValue(did, out var queue)) return;
        try
        {
            while (!lifetime.IsCancellationRequested && queue.Reports.First is { } first)
            {
                var report = first.Value;
                queue.Reports.RemoveFirst();
                AdjustCounts(queue, -1, -report.Bytes);
                MessageReception.Run(report.ReceivedAt, () => report.Dispatch(report.Message));
            }
        }
        finally { Remove(did); }
    }

    private void Remove(string did)
    {
        if (!_devices.TryGetValue(did, out var queue)) return;
        _devices.Remove(did);
        AdjustCounts(queue, -queue.Reports.Count, -queue.Bytes);
    }

    private void AdjustCounts(DeviceQueue queue, int messages, int bytes)
    {
        queue.Bytes += bytes;
        _messages += messages;
        _bytes += bytes;
        if (queue.Confirmed) return;
        _unconfirmedMessages += messages;
        _unconfirmedBytes += bytes;
    }
}
