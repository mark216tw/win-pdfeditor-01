namespace Com.Mark.SimplePdfEditor.Helpers;

/// <summary>同時限制項目數與總位元組數的 LRU 快取；可由多個執行緒存取。</summary>
public sealed class ByteBudgetLruCache<TValue>
    where TValue : class
{
    private readonly LinkedList<(string Key, TValue Value, long Size)> _order = new();
    private readonly Dictionary<string, LinkedListNode<(string Key, TValue Value, long Size)>> _items = new(StringComparer.Ordinal);
    private readonly object _lock = new();
    private readonly int _maxCount;
    private readonly long _maxBytes;
    private readonly Func<TValue, long> _sizeOf;

    public ByteBudgetLruCache(int maxCount, long maxBytes, Func<TValue, long> sizeOf)
    {
        _maxCount = Math.Max(1, maxCount);
        _maxBytes = Math.Max(1, maxBytes);
        _sizeOf = sizeOf;
    }

    public long TotalBytes { get; private set; }

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _items.Count;
            }
        }
    }

    public TValue? Get(string key)
    {
        lock (_lock)
        {
            if (!_items.TryGetValue(key, out var node))
            {
                return null;
            }

            _order.Remove(node);
            _order.AddFirst(node);
            return node.Value.Value;
        }
    }

    public void Add(string key, TValue value)
    {
        var size = _sizeOf(value);
        lock (_lock)
        {
            RemoveLocked(key);

            // 單一項目就超過上限時不快取，避免把其他項目全部擠掉
            if (size > _maxBytes)
            {
                return;
            }

            _items[key] = _order.AddFirst((key, value, size));
            TotalBytes += size;
            while ((_items.Count > _maxCount || TotalBytes > _maxBytes) && _order.Last is { } oldest)
            {
                RemoveLocked(oldest.Value.Key);
            }
        }
    }

    public void RemoveWhere(Func<string, bool> predicate)
    {
        lock (_lock)
        {
            foreach (var key in _items.Keys.Where(predicate).ToList())
            {
                RemoveLocked(key);
            }
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _items.Clear();
            _order.Clear();
            TotalBytes = 0;
        }
    }

    private void RemoveLocked(string key)
    {
        if (_items.Remove(key, out var node))
        {
            _order.Remove(node);
            TotalBytes -= node.Value.Size;
        }
    }
}
