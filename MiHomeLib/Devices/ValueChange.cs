namespace MiHomeLib.Devices;

/// <summary>Value reported by a device event: what it was before the report, what it is now, and when the report arrived.</summary>
/// <typeparam name="T">Type of the reported value.</typeparam>
/// <param name="Previous">Value before the report.</param>
/// <param name="Current">Value after the report.</param>
/// <param name="TimestampUtc">When the reported message was received.</param>
public readonly record struct ValueChange<T>(T Previous, T Current, System.DateTime TimestampUtc);
