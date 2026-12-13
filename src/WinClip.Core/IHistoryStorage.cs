namespace WinClip.Core;

/// <summary>
/// Optional persistence for clipboard history. The Windows implementation
/// encrypts with DPAPI (current-user scope); the in-memory default needs no
/// implementation at all. Implementations must never throw on load failure —
/// unreadable or corrupt data simply yields an empty history.
/// </summary>
public interface IHistoryStorage
{
    void Save(IReadOnlyList<ClipboardEntry> entries);

    IReadOnlyList<ClipboardEntry> Load();

    void Delete();
}
