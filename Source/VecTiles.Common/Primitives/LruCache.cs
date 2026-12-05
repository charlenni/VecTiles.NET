namespace VecTiles.Common.Primitives;

/// <summary>
/// Thread-safe least-recently-used cache. When more than <c>capacity</c> entries are held,
/// the least recently used entries are removed. Updating an existing key refreshes its
/// recency.
/// </summary>
/// <remarks>
/// Values are not disposed or released on eviction; the cache stores plain references.
/// </remarks>
public sealed class LruCache<TKey, TValue> where TKey : notnull
{
    private readonly object _syncRoot = new();
    private readonly int _capacity;
    private readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> _entries = new();
    private readonly LinkedList<(TKey Key, TValue Value)> _lru = new();   // most recent first

    /// <summary>
    /// Create a cache that holds up to <paramref name="capacity" /> entries.
    /// </summary>
    public LruCache(int capacity)
    {
        if (capacity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "The capacity must be at least 1.");
        }

        _capacity = capacity;
    }

    /// <summary>
    /// Gets the value for the key and refreshes its recency, or false on a miss.
    /// </summary>
    public bool TryGet(TKey key, out TValue value)
    {
        lock (_syncRoot)
        {
            if (_entries.TryGetValue(key, out var node))
            {
                if (_lru.First != node)
                {
                    _lru.Remove(node);
                    _lru.AddFirst(node);
                }

                value = node.Value.Value;
                return true;
            }

            value = default!;
            return false;
        }
    }

    /// <summary>
    /// Adds (or replaces) the value for the key and evicts the least recently used
    /// entries down to the capacity.
    /// </summary>
    public void Add(TKey key, TValue value)
    {
        lock (_syncRoot)
        {
            if (_entries.TryGetValue(key, out var node))
            {
                node.Value = (key, value);
                if (_lru.First != node)
                {
                    _lru.Remove(node);
                    _lru.AddFirst(node);
                }

                return;
            }

            _entries[key] = _lru.AddFirst((key, value));

            while (_entries.Count > _capacity)
            {
                var oldest = _lru.Last!;
                _lru.RemoveLast();
                _entries.Remove(oldest.Value.Key);
            }
        }
    }

    /// <summary>
    /// Removes all entries of the cache.
    /// </summary>
    public void Clear()
    {
        lock (_syncRoot)
        {
            _entries.Clear();
            _lru.Clear();
        }
    }
}
