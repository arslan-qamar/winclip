namespace WinClip.Core;

/// <summary>
/// Thread-safe, bounded, in-memory clipboard history.
///
/// Semantics:
/// - Most-recent first; pinned entries sort above unpinned ones at all times.
/// - Copying text that is already present moves it to the front (and refreshes
///   its timestamp) instead of creating a duplicate.
/// - The capacity bound applies to unpinned entries only: pinned entries are
///   never evicted by the bound or by expiration.
/// - Expired unpinned entries are pruned lazily on every read/write and may
///   also be pruned explicitly (e.g. on session unlock).
/// </summary>
public sealed class HistoryManager
{
    private readonly object _gate = new();
    private readonly List<ClipboardEntry> _entries = [];
    private readonly Func<DateTimeOffset> _clock;
    private int _maxItems;
    private TimeSpan? _maxAge;

    public HistoryManager(int maxItems, TimeSpan? maxAge = null, Func<DateTimeOffset>? clock = null)
    {
        _maxItems = Math.Max(1, maxItems);
        _maxAge = maxAge;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Raised (outside the lock) after any mutation of the history.</summary>
    public event EventHandler? Changed;

    public int MaxItems
    {
        get { lock (_gate) { return _maxItems; } }
    }

    public int Count
    {
        get { lock (_gate) { return _entries.Count; } }
    }

    /// <summary>
    /// Adds <paramref name="text"/>, or moves the existing identical entry to the
    /// front. Returns <see langword="null"/> for null/whitespace-only text.
    /// </summary>
    public ClipboardEntry? Add(string? text, string? sourceApp = null)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        ClipboardEntry result;
        lock (_gate)
        {
            PruneExpiredLocked(_clock());
            var now = _clock();
            var existingIndex = _entries.FindIndex(e => string.Equals(e.Text, text, StringComparison.Ordinal));
            if (existingIndex >= 0)
            {
                result = _entries[existingIndex] with
                {
                    CreatedUtc = now,
                    SourceApp = sourceApp ?? _entries[existingIndex].SourceApp,
                };
                _entries[existingIndex] = result;
            }
            else
            {
                result = new ClipboardEntry(Guid.NewGuid(), text, now, IsPinned: false, SourceApp: sourceApp);
                _entries.Add(result);
            }

            EvictLocked();
        }

        RaiseChanged();
        return result;
    }

    /// <summary>
    /// Restores a previously persisted entry, preserving its identity and flags.
    /// Used only at startup when encrypted persistence is enabled. Returns
    /// <see langword="false"/> if the text is a duplicate or already expired.
    /// </summary>
    public bool AddRestored(ClipboardEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        bool added;
        lock (_gate)
        {
            PruneExpiredLocked(_clock());
            added = !RetentionPolicy.ShouldExpire(entry, _clock(), _maxAge)
                    && !_entries.Any(e => string.Equals(e.Text, entry.Text, StringComparison.Ordinal));
            if (added)
            {
                _entries.Add(entry);
                EvictLocked();
            }
        }

        if (added)
        {
            RaiseChanged();
        }

        return added;
    }

    /// <summary>Refreshes an entry's timestamp (used when it is pasted again).</summary>
    public bool Touch(Guid id)
    {
        var changed = false;
        lock (_gate)
        {
            var index = _entries.FindIndex(e => e.Id == id);
            if (index >= 0)
            {
                _entries[index] = _entries[index] with { CreatedUtc = _clock() };
                changed = true;
            }
        }

        if (changed)
        {
            RaiseChanged();
        }

        return changed;
    }

    public bool TogglePin(Guid id)
    {
        var changed = false;
        lock (_gate)
        {
            var index = _entries.FindIndex(e => e.Id == id);
            if (index >= 0)
            {
                _entries[index] = _entries[index] with { IsPinned = !_entries[index].IsPinned };
                changed = true;
            }
        }

        if (changed)
        {
            RaiseChanged();
        }

        return changed;
    }

    public bool Remove(Guid id)
    {
        var changed = false;
        lock (_gate)
        {
            var index = _entries.FindIndex(e => e.Id == id);
            if (index >= 0)
            {
                _entries.RemoveAt(index);
                changed = true;
            }
        }

        if (changed)
        {
            RaiseChanged();
        }

        return changed;
    }

    /// <summary>
    /// Clears history. Pinned entries survive unless
    /// <paramref name="includePinned"/> is <see langword="true"/>.
    /// </summary>
    public void Clear(bool includePinned = false)
    {
        var changed = false;
        lock (_gate)
        {
            var before = _entries.Count;
            _entries.RemoveAll(e => includePinned || !e.IsPinned);
            changed = _entries.Count != before;
        }

        if (changed)
        {
            RaiseChanged();
        }
    }

    public void SetMaxItems(int maxItems)
    {
        var changed = false;
        lock (_gate)
        {
            _maxItems = Math.Max(1, maxItems);
            changed = EvictLocked();
        }

        if (changed)
        {
            RaiseChanged();
        }
    }

    public void SetRetention(TimeSpan? maxAge)
    {
        var pruned = 0;
        lock (_gate)
        {
            _maxAge = maxAge;
            pruned = PruneExpiredLocked(_clock());
        }

        if (pruned > 0)
        {
            RaiseChanged();
        }
    }

    /// <summary>Prunes expired unpinned entries. Returns how many were removed.</summary>
    public int PruneExpired()
    {
        var pruned = 0;
        lock (_gate)
        {
            pruned = PruneExpiredLocked(_clock());
        }

        if (pruned > 0)
        {
            RaiseChanged();
        }

        return pruned;
    }

    /// <summary>All entries in display order (pinned first, then most recent).</summary>
    public IReadOnlyList<ClipboardEntry> Snapshot()
    {
        List<ClipboardEntry> snapshot;
        var pruned = 0;
        lock (_gate)
        {
            pruned = PruneExpiredLocked(_clock());
            snapshot = OrderedLocked();
        }

        if (pruned > 0)
        {
            RaiseChanged();
        }

        return snapshot;
    }

    /// <summary>Case-insensitive substring search over entry text, in display order.</summary>
    public IReadOnlyList<ClipboardEntry> Search(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Snapshot();
        }

        List<ClipboardEntry> results;
        var pruned = 0;
        lock (_gate)
        {
            pruned = PruneExpiredLocked(_clock());
            results = OrderedLocked()
                .Where(e => e.Text.Contains(query, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (pruned > 0)
        {
            RaiseChanged();
        }

        return results;
    }

    // Caller must hold _gate.
    private List<ClipboardEntry> OrderedLocked()
        => _entries
            .OrderByDescending(e => e.IsPinned)
            .ThenByDescending(e => e.CreatedUtc)
            .ToList();

    // Caller must hold _gate. Returns true if anything was evicted.
    private bool EvictLocked()
    {
        var evictedAny = false;
        while (_entries.Count(e => !e.IsPinned) > _maxItems)
        {
            var oldest = _entries
                .Where(e => !e.IsPinned)
                .OrderBy(e => e.CreatedUtc)
                .First();
            _entries.Remove(oldest);
            evictedAny = true;
        }

        return evictedAny;
    }

    // Caller must hold _gate.
    private int PruneExpiredLocked(DateTimeOffset now)
    {
        var before = _entries.Count;
        _entries.RemoveAll(e => RetentionPolicy.ShouldExpire(e, now, _maxAge));
        return before - _entries.Count;
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
