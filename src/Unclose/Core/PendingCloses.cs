namespace Unclose.Core;

/// <summary>
/// Holds closed windows and tabs back for a moment. When a File Explorer window closes, its tabs disappear first,
/// so only after a short wait is it clear whether one tab was closed or the whole window.
/// </summary>
public sealed class PendingCloses<T>
{
    private sealed record Entry(T Value, long Host, bool IsTab, DateTime At);

    private readonly List<Entry> _entries = [];

    public int Count => _entries.Count;

    public void AddTab(long host, T value, DateTime now) => _entries.Add(new Entry(value, host, true, now));

    /// <summary>The whole window is gone: tabs that disappeared a moment earlier belong to it and are not separate items.</summary>
    public void AddWindow(long host, T value, DateTime now)
    {
        DropTabs(host);
        _entries.Add(new Entry(value, host, false, now));
    }

    public void DropTabs(long host) => _entries.RemoveAll(e => e.IsTab && e.Host == host);

    /// <summary>Takes out what has waited long enough, oldest first.</summary>
    public List<T> TakeDue(DateTime now, TimeSpan wait)
    {
        var due = _entries.Where(e => now - e.At >= wait).ToList();
        _entries.RemoveAll(due.Contains);
        return due.OrderBy(e => e.At).Select(e => e.Value).ToList();
    }

    public List<T> TakeAll() => TakeDue(DateTime.MaxValue, TimeSpan.Zero);
}
