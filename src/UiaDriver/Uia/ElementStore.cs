using UiaDriver.Interop;

namespace UiaDriver.Uia;

/// <summary>
/// Maps opaque element ids ("e42") to live UIA element references, tagged with the
/// snapshot generation they came from. Actions on ids from an older generation fail
/// with a stale-element error, forcing agents to re-snapshot after the UI mutates.
/// Old generations are evicted so memory stays bounded.
/// </summary>
public sealed class ElementStore
{
    private const int MaxGenerationsKept = 5;

    private readonly object _lock = new();
    private readonly Dictionary<string, Entry> _entries = new();
    private long _nextId;
    private long _currentGeneration;
    private readonly LinkedList<long> _liveGenerations = new();

    private sealed class Entry
    {
        public required IUIAutomationElement Element { get; init; }
        public required long Generation { get; init; }
    }

    public long CurrentGeneration
    {
        get { lock (_lock) return _currentGeneration; }
    }

    /// <summary>Bump the generation (called when structure-change events arrive). Invalidates older ids.</summary>
    public long Invalidate()
    {
        lock (_lock)
        {
            _currentGeneration++;
            return _currentGeneration;
        }
    }

    /// <summary>Start a new snapshot generation and register it. Returns the generation number.</summary>
    public long BeginGeneration()
    {
        lock (_lock)
        {
            _currentGeneration++;
            _liveGenerations.AddLast(_currentGeneration);
            while (_liveGenerations.Count > MaxGenerationsKept)
            {
                var evict = _liveGenerations.First!.Value;
                _liveGenerations.RemoveFirst();
                var doomed = _entries.Where(kv => kv.Value.Generation == evict).Select(kv => kv.Key).ToList();
                foreach (var key in doomed)
                    _entries.Remove(key);
            }
            return _currentGeneration;
        }
    }

    public string Add(IUIAutomationElement element, long generation)
    {
        lock (_lock)
        {
            var id = "e" + (++_nextId).ToString();
            _entries[id] = new Entry { Element = element, Generation = generation };
            return id;
        }
    }

    /// <summary>Resolve an id. Throws StaleElementException if from a dead generation or the tree mutated.</summary>
    public IUIAutomationElement Resolve(string id)
    {
        lock (_lock)
        {
            if (!_entries.TryGetValue(id, out var entry))
                throw new ElementNotFoundException(id);
            if (entry.Generation != _currentGeneration)
                throw new StaleElementException(id, entry.Generation, _currentGeneration);
            return entry.Element;
        }
    }

    /// <summary>Resolve without generation enforcement (used by find/wait internals that re-walk live trees).</summary>
    public bool TryGet(string id, out IUIAutomationElement? element, out long generation)
    {
        lock (_lock)
        {
            if (_entries.TryGetValue(id, out var entry))
            {
                element = entry.Element;
                generation = entry.Generation;
                return true;
            }
            element = null;
            generation = 0;
            return false;
        }
    }
}

public sealed class StaleElementException(string id, long elementGeneration, long currentGeneration)
    : Exception($"element '{id}' is stale (snapshot generation {elementGeneration}, current {currentGeneration}); the UI has mutated — take a fresh snapshot")
{
    public string Id { get; } = id;
}

public sealed class ElementNotFoundException(string id)
    : Exception($"unknown element id '{id}'; it may belong to an expired snapshot — take a fresh snapshot")
{
    public string Id { get; } = id;
}
