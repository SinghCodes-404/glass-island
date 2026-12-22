namespace GlassIsland.Core;

/// <summary>A small dictionary that forgets the least recently used entry once it is full. Not thread-safe.</summary>
public sealed class LruCache<TKey, TValue>(int capacity) where TKey : notnull
{
    readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> _map = [];
    readonly LinkedList<(TKey Key, TValue Value)> _order = new();   // most recently used first

    public int Count => _map.Count;
    public bool Contains(TKey key) => _map.ContainsKey(key);

    public bool TryGet(TKey key, out TValue? value)
    {
        if (!_map.TryGetValue(key, out var node)) { value = default; return false; }
        _order.Remove(node);
        _order.AddFirst(node);
        value = node.Value.Value;
        return true;
    }

    public void Set(TKey key, TValue value)
    {
        Remove(key);
        _map[key] = _order.AddFirst((key, value));
        if (_map.Count > capacity) Remove(_order.Last!.Value.Key);
    }

    public void Remove(TKey key)
    {
        if (_map.Remove(key, out var node)) _order.Remove(node);
    }
}
