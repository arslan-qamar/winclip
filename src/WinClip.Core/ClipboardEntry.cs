namespace WinClip.Core;

/// <summary>
/// One text entry in clipboard history. Immutable; the history manager replaces
/// instances (via <c>with</c>) when an entry is pinned or refreshed.
/// </summary>
public sealed record ClipboardEntry(
    Guid Id,
    string Text,
    DateTimeOffset CreatedUtc,
    bool IsPinned = false,
    string? SourceApp = null)
{
    /// <summary>Single-line, length-capped rendering for list display.</summary>
    public string Preview
    {
        get
        {
            var singleLine = Text
                .Replace("\r\n", " ", StringComparison.Ordinal)
                .Replace('\n', ' ')
                .Replace('\r', ' ');
            var trimmed = singleLine.Trim();
            return trimmed.Length <= 120 ? trimmed : trimmed[..119].TrimEnd() + "…";
        }
    }
}
