using System.Diagnostics.CodeAnalysis;

namespace Gefvert.Cfgc.Model;

/// <summary>
/// An insertion-ordered, case-insensitive map. The casing of the first inserted key is preserved.
/// </summary>
internal sealed class OrderedMap<T> : IEnumerable<KeyValuePair<string, T>>
{
    private readonly List<KeyValuePair<string, T>> _items = [];
    private readonly Dictionary<string, int> _index = new(StringComparer.OrdinalIgnoreCase);

    public int Count => _items.Count;

    public IEnumerable<string> Keys => _items.Select(x => x.Key);

    public IEnumerable<T> Values => _items.Select(x => x.Value);

    public bool ContainsKey(string key) => _index.ContainsKey(key);

    public bool TryGetValue(string key, [MaybeNullWhen(false)] out T value)
    {
        if (_index.TryGetValue(key, out var i))
        {
            value = _items[i].Value;
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>Gets the key as originally cased, or null if it does not exist.</summary>
    public string? GetOriginalKey(string key) => _index.TryGetValue(key, out var i) ? _items[i].Key : null;

    /// <summary>Adds a new key. Returns false if the key (case-insensitively) already exists.</summary>
    public bool TryAdd(string key, T value)
    {
        if (_index.ContainsKey(key))
            return false;

        _index[key] = _items.Count;
        _items.Add(new KeyValuePair<string, T>(key, value));
        return true;
    }

    /// <summary>Sets a value. An existing key keeps its position and original casing.</summary>
    public void Set(string key, T value)
    {
        if (_index.TryGetValue(key, out var i))
            _items[i] = new KeyValuePair<string, T>(_items[i].Key, value);
        else
            TryAdd(key, value);
    }

    public IEnumerator<KeyValuePair<string, T>> GetEnumerator() => _items.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
