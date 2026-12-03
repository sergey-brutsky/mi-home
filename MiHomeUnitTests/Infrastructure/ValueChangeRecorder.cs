using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MiHomeLib.Devices;

namespace MiHomeUnitTests.Infrastructure;

/// <summary>Records the event argument and the property value observed inside the handler.</summary>
internal sealed class ValueChangeRecorder<T>(Func<T> readProperty)
{
    /// <summary>Previous and current values as observed inside the handler.</summary>
    public List<(T Previous, T Current)> Changes { get; } = [];

    /// <summary>Full event arguments, including the reception timestamp.</summary>
    public List<ValueChange<T>> Received { get; } = [];

    public Task Handle(ValueChange<T> change)
    {
        Received.Add(change);
        Changes.Add((change.Previous, readProperty()));
        return Task.CompletedTask;
    }
}
