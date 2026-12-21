using System;
using System.Collections.Generic;

namespace MiHomeLib.Helpers;

internal sealed class BoundedMessageQueue<T>
{
    private readonly Queue<(T Item, int Size)> _items = new();
    private int _maxCount;
    private int _maxBytes;
    private int _bytes;

    public int MaxCount
    {
        get { lock (_items) return _maxCount; }
        set { lock (_items) _maxCount = value; }
    }

    public int MaxBytes
    {
        get { lock (_items) return _maxBytes; }
        set { lock (_items) _maxBytes = value; }
    }

    public int Count { get { lock (_items) return _items.Count; } }
    public int Bytes { get { lock (_items) return _bytes; } }

    public bool TryEnqueue(T item, int bytes)
    {
        if (bytes < 0) throw new ArgumentOutOfRangeException(nameof(bytes));
        lock (_items)
        {
            if (_items.Count >= _maxCount || (long)_bytes + bytes > _maxBytes) return false;
            _items.Enqueue((item, bytes));
            _bytes += bytes;
            return true;
        }
    }

    public bool TryDequeue(out T item)
    {
        lock (_items)
        {
            if (_items.Count == 0)
            {
                item = default!;
                return false;
            }

            var entry = _items.Dequeue();
            item = entry.Item;
            _bytes -= entry.Size;
            return true;
        }
    }

    public void Clear()
    {
        lock (_items)
        {
            _items.Clear();
            _bytes = 0;
        }
    }
}
