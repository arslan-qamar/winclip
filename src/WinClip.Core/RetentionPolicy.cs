namespace WinClip.Core;

/// <summary>
/// Decides when unpinned entries expire. Pinned entries never expire.
/// A <see langword="null"/> or non-positive max age means "never expires".
/// </summary>
public static class RetentionPolicy
{
    public static bool ShouldExpire(ClipboardEntry entry, DateTimeOffset now, TimeSpan? maxAge)
    {
        if (entry.IsPinned || maxAge is not { } age || age <= TimeSpan.Zero)
        {
            return false;
        }

        return now - entry.CreatedUtc > age;
    }

    public static TimeSpan? FromMinutes(int minutes)
        => minutes <= 0 ? null : TimeSpan.FromMinutes(minutes);
}
