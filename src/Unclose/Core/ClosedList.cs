namespace Unclose.Core;

/// <summary>The recently closed windows, newest first. Knows nothing about Windows itself. Use it from one thread.</summary>
public sealed class ClosedList(int capacity = ClosedList.DefaultCapacity)
{
    public const int DefaultCapacity = 25;

    /// <summary>Things closed within this time belong together.</summary>
    public static readonly TimeSpan TogetherTime = TimeSpan.FromMinutes(1);

    private readonly List<ClosedItem> _items = [];
    private int _capacity = capacity;

    public event Action? Changed;

    public IReadOnlyList<ClosedItem> Items => _items;

    public int Capacity
    {
        get => _capacity;
        set
        {
            _capacity = Math.Max(1, value);
            if (Trim()) Changed?.Invoke();
        }
    }

    public void Add(ClosedItem item)
    {
        // Opened, closed, opened again, closed again: that is one thing to bring back, not two.
        // Two windows that were open side by side stay two.
        _items.RemoveAll(old => old.SameThingAs(item) && old.ClosedAt <= item.OpenedAt);

        int at = _items.FindIndex(old => old.ClosedAt <= item.ClosedAt);
        _items.Insert(at < 0 ? _items.Count : at, item);
        Trim();
        Changed?.Invoke();
    }

    /// <summary>Removes and returns the newest item, or null when there is nothing to reopen.</summary>
    public ClosedItem? TakeLast() => _items.Count == 0 ? null : Take(_items[0].Id);

    /// <summary>
    /// Everything that was closed together with this item, newest first: within a minute, counted back from the newest one.
    /// Just the item itself when it was closed alone.
    /// </summary>
    public static IReadOnlyList<ClosedItem> Together(IReadOnlyList<ClosedItem> items, ClosedItem item)
    {
        for (int first = 0; first < items.Count;)
        {
            int end = first + 1;
            while (end < items.Count && items[first].ClosedAt - items[end].ClosedAt <= TogetherTime) end++;
            var group = items.Skip(first).Take(end - first).ToList();
            if (group.Contains(item)) return group;
            first = end;
        }
        return [item];
    }

    public ClosedItem? Take(Guid id)
    {
        int i = _items.FindIndex(x => x.Id == id);
        if (i < 0) return null;
        var item = _items[i];
        _items.RemoveAt(i);
        Changed?.Invoke();
        return item;
    }

    public void RemoveAll(Predicate<ClosedItem> match)
    {
        if (_items.RemoveAll(match) > 0) Changed?.Invoke();
    }

    public void Clear()
    {
        if (_items.Count == 0) return;
        _items.Clear();
        Changed?.Invoke();
    }

    /// <summary>Replaces the contents, e.g. with what was saved before a restart.</summary>
    public void Load(IEnumerable<ClosedItem> items)
    {
        _items.Clear();
        _items.AddRange(items.OrderByDescending(x => x.ClosedAt));
        Trim();
        Changed?.Invoke();
    }

    private bool Trim()
    {
        if (_items.Count <= _capacity) return false;
        _items.RemoveRange(_capacity, _items.Count - _capacity);
        return true;
    }
}
