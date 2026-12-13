using WinClip.Core;

namespace WinClip.Tests;

public class HistoryManagerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Add_ReturnsEntry_AndSnapshotIsMostRecentFirst()
    {
        var now = T0;
        var history = new HistoryManager(maxItems: 100, clock: () => now);

        history.Add("first");
        now = T0.AddMinutes(1);
        history.Add("second");

        var snapshot = history.Snapshot();
        Assert.Equal(2, snapshot.Count);
        Assert.Equal("second", snapshot[0].Text);
        Assert.Equal("first", snapshot[1].Text);
    }

    [Fact]
    public void Add_WhitespaceOnly_ReturnsNull()
    {
        var history = new HistoryManager(maxItems: 100, clock: () => T0);

        Assert.Null(history.Add("   "));
        Assert.Null(history.Add(null));
        Assert.Equal(0, history.Count);
    }

    [Fact]
    public void Add_Duplicate_MovesToFront_WithoutDuplicating()
    {
        var now = T0;
        var history = new HistoryManager(maxItems: 100, clock: () => now);

        var first = history.Add("alpha")!;
        now = T0.AddMinutes(1);
        history.Add("beta");
        now = T0.AddMinutes(2);
        var again = history.Add("alpha");

        Assert.Equal(first.Id, again!.Id);
        Assert.Equal(2, history.Count);
        Assert.Equal("alpha", history.Snapshot()[0].Text);
    }

    [Fact]
    public void Add_BeyondCapacity_EvictsOldestUnpinned()
    {
        var now = T0;
        var history = new HistoryManager(maxItems: 2, clock: () => now);

        history.Add("one");
        now = T0.AddMinutes(1);
        history.Add("two");
        now = T0.AddMinutes(2);
        history.Add("three");

        var texts = history.Snapshot().Select(e => e.Text).ToArray();
        Assert.Equal(["three", "two"], texts);
    }

    [Fact]
    public void PinnedEntries_AreNeverEvictedByCapacityOrExpiration()
    {
        var now = T0;
        var history = new HistoryManager(maxItems: 1, maxAge: TimeSpan.FromMinutes(10), clock: () => now);

        var pinned = history.Add("keep me")!;
        history.TogglePin(pinned.Id);
        history.Add("newer");
        now = T0.AddMinutes(2);
        history.Add("newest");
        now = T0.AddDays(30);

        var snapshot = history.Snapshot();
        Assert.Contains(snapshot, e => e.Text == "keep me" && e.IsPinned);
        // Unpinned entries expired; the pinned one sorts first anyway.
        Assert.Equal("keep me", snapshot[0].Text);
    }

    [Fact]
    public void PinnedEntries_SortAboveUnpinned()
    {
        var now = T0;
        var history = new HistoryManager(maxItems: 100, clock: () => now);

        var older = history.Add("older")!;
        now = T0.AddMinutes(5);
        history.Add("newer");
        history.TogglePin(older.Id);

        Assert.Equal("older", history.Snapshot()[0].Text);
    }

    [Fact]
    public void Search_IsCaseInsensitiveSubstring_AndEmptyQueryReturnsAll()
    {
        var history = new HistoryManager(maxItems: 100, clock: () => T0);
        history.Add("Hello World");
        history.Add("goodbye");

        Assert.Single(history.Search("hello"));
        Assert.Single(history.Search("WORLD"));
        Assert.Equal(2, history.Search("").Count);
        Assert.Equal(2, history.Search(null).Count);
        Assert.Empty(history.Search("missing"));
    }

    [Fact]
    public void Clear_RemovesUnpinnedOnly_UnlessIncludePinned()
    {
        var history = new HistoryManager(maxItems: 100, clock: () => T0);
        var pinned = history.Add("pinned")!;
        history.TogglePin(pinned.Id);
        history.Add("plain");

        history.Clear();
        var remaining = Assert.Single(history.Snapshot());
        Assert.Equal("pinned", remaining.Text);

        history.Clear(includePinned: true);
        Assert.Empty(history.Snapshot());
    }

    [Fact]
    public void Expiration_PrunesAfterMaxAge()
    {
        var now = T0;
        var history = new HistoryManager(maxItems: 100, maxAge: TimeSpan.FromHours(1), clock: () => now);
        history.Add("stale");

        now = T0.AddMinutes(30);
        Assert.Single(history.Snapshot());

        now = T0.AddHours(2);
        Assert.Empty(history.Snapshot());
    }

    [Fact]
    public void SetMaxItems_ShrinksHistory()
    {
        var now = T0;
        var history = new HistoryManager(maxItems: 100, clock: () => now);
        history.Add("one");
        now = T0.AddMinutes(1);
        history.Add("two");
        now = T0.AddMinutes(2);
        history.Add("three");

        history.SetMaxItems(2);

        Assert.Equal(["three", "two"], history.Snapshot().Select(e => e.Text).ToArray());
    }

    [Fact]
    public void Remove_And_TogglePin_ReportSuccess()
    {
        var history = new HistoryManager(maxItems: 100, clock: () => T0);
        var entry = history.Add("x")!;

        Assert.True(history.TogglePin(entry.Id));
        Assert.True(history.Snapshot()[0].IsPinned);
        Assert.False(history.TogglePin(Guid.NewGuid()));

        Assert.True(history.Remove(entry.Id));
        Assert.False(history.Remove(entry.Id));
        Assert.Empty(history.Snapshot());
    }

    [Fact]
    public void Changed_IsRaisedOnMutation_NotOnNoOp()
    {
        var history = new HistoryManager(maxItems: 100, clock: () => T0);
        var raised = 0;
        history.Changed += (_, _) => raised++;

        history.Add("one");
        history.Remove(Guid.NewGuid());

        Assert.Equal(1, raised);
    }

    [Fact]
    public void AddRestored_PreservesIdentityAndPinned_AndSkipsDuplicates()
    {
        var history = new HistoryManager(maxItems: 100, clock: () => T0);
        var entry = new ClipboardEntry(Guid.NewGuid(), "restored", T0.AddHours(-3), IsPinned: true);

        Assert.True(history.AddRestored(entry));
        Assert.False(history.AddRestored(entry));

        var restored = Assert.Single(history.Snapshot());
        Assert.Equal(entry.Id, restored.Id);
        Assert.True(restored.IsPinned);
    }

    [Fact]
    public void Preview_CollapsesNewlines_AndTruncates()
    {
        var entry = new ClipboardEntry(Guid.NewGuid(), "line one\r\nline two\nline three", T0);
        Assert.Equal("line one line two line three", entry.Preview);

        var longEntry = new ClipboardEntry(Guid.NewGuid(), new string('x', 200), T0);
        Assert.Equal(120, longEntry.Preview.Length);
        Assert.EndsWith("…", longEntry.Preview);
    }
}
