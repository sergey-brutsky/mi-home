using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace MiHomeLib.MqttGateway;

internal sealed class MqttCommandTracker
{
    internal Func<TimeSpan, CancellationToken, Task> WaitForTimeoutAsync { get; init; } = Task.Delay;
    private readonly object _sync = new();
    private readonly Dictionary<int, Pending> _pending = new();
    private static int _id = BitConverter.ToInt32(Guid.NewGuid().ToByteArray(), 0) & 0x3FFFFFFF;

    private sealed record Pending(string Did, string Resource, int Value, TaskCompletionSource<bool> Completion);

    public async Task SendAsync(string message, Func<string, CancellationToken, Task> send, TimeSpan timeout,
        CancellationToken lifetime)
    {
        var request = JsonNode.Parse(message)!.AsObject();
        var item = request["params"]!.AsArray()[0]!.AsObject();
        var pending = new Pending(request["did"]!.GetValue<string>(), item["res_name"]!.GetValue<string>(),
            item["value"]!.GetValue<int>(), new(TaskCreationOptions.RunContinuationsAsynchronously));
        var id = Interlocked.Increment(ref _id) & int.MaxValue;
        request["id"] = id;
        lock (_sync)
        {
            lifetime.ThrowIfCancellationRequested();
            _pending.Add(id, pending);
        }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        try
        {
            await send(request.ToJsonString(), lifetime).ConfigureAwait(false);
            var delay = WaitForTimeoutAsync(timeout, deadline.Token);
            if (await Task.WhenAny(pending.Completion.Task, delay).ConfigureAwait(false) != pending.Completion.Task)
            {
                lifetime.ThrowIfCancellationRequested();
                throw new TimeoutException($"No device write_ack for '{pending.Did}' resource '{pending.Resource}'. The command was sent once and its outcome is unknown.");
            }
            deadline.Cancel();
            await pending.Completion.Task.ConfigureAwait(false);
        }
        finally
        {
            deadline.Cancel();
            lock (_sync) _pending.Remove(id);
            if (pending.Completion.Task.IsFaulted) _ = pending.Completion.Task.Exception;
        }
    }

    public void Receive(string message)
    {
        lock (_sync)
            if (_pending.Count == 0) return;

        try
        {
            using var document = JsonDocument.Parse(message);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("cmd", out var command) || command.ValueKind != JsonValueKind.String) return;
            var action = command.GetString();
            if (action is not ("write_ack" or "write_rsp") ||
                !TryReadInt(root, "id", out var value)) return;
            lock (_sync)
            {
                if (!_pending.TryGetValue(value, out var pending) ||
                    !HasString(root, "did", pending.Did)) return;
                var field = action == "write_ack" ? "params" : "results";
                if (!root.TryGetProperty(field, out var items) || items.ValueKind != JsonValueKind.Array) return;
                foreach (var item in items.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object || !HasString(item, "res_name", pending.Resource)) continue;
                    var errorCode = 0;
                    if (item.TryGetProperty("error_code", out var error) &&
                        (error.ValueKind != JsonValueKind.Number || !error.TryGetInt32(out errorCode))) continue;
                    if (errorCode != 0)
                        pending.Completion.TrySetException(new InvalidOperationException($"Device '{pending.Did}' rejected resource '{pending.Resource}', error {errorCode}."));
                    else if (action == "write_ack" && TryReadInt(item, "value", out var actual) && actual == pending.Value)
                        pending.Completion.TrySetResult(true);
                }
            }
        }
        catch (JsonException) { }
    }

    private static bool HasString(JsonElement item, string name, string expected) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() == expected;

    private static bool TryReadInt(JsonElement item, string name, out int result)
    {
        result = default;
        return item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out result);
    }

    public void Disconnect()
    {
        lock (_sync)
        {
            foreach (var pending in _pending.Values)
                pending.Completion.TrySetException(new IOException("MQTT connection was lost after sending the command. Its outcome is unknown."));
            _pending.Clear();
        }
    }
}
