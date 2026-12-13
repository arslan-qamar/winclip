namespace WinClip.Core;

public enum RejectReason
{
    None,
    Empty,
    Paused,
    ExcludedApp,
    Sensitive,
    TooLarge,
}

public readonly record struct PipelineResult(bool Accepted, ClipboardEntry? Entry, RejectReason Reason)
{
    public static PipelineResult Reject(RejectReason reason) => new(false, null, reason);
}

/// <summary>
/// The path a clipboard update takes between the OS notification and the
/// history store:
///
/// <c>paused? → empty? → excluded app? → oversized? → sensitive? → history</c>
///
/// Settings are fetched through a delegate on every call so the running app
/// can swap settings objects without rewiring the pipeline.
/// </summary>
public sealed class ClipboardPipeline
{
    private readonly HistoryManager _history;
    private readonly Func<AppSettings> _settings;

    public ClipboardPipeline(HistoryManager history, Func<AppSettings> settings)
    {
        _history = history;
        _settings = settings;
    }

    /// <summary>Paused state is runtime-only and is never persisted to settings.</summary>
    public bool IsPaused { get; private set; }

    public void SetPaused(bool paused) => IsPaused = paused;

    public PipelineResult Process(string? text, string? sourceAppExe)
    {
        if (IsPaused)
        {
            return PipelineResult.Reject(RejectReason.Paused);
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return PipelineResult.Reject(RejectReason.Empty);
        }

        var settings = _settings();

        if (settings.IsAppExcluded(sourceAppExe))
        {
            return PipelineResult.Reject(RejectReason.ExcludedApp);
        }

        if (text.Length > settings.MaxTextLengthChars)
        {
            return PipelineResult.Reject(RejectReason.TooLarge);
        }

        if (settings.FilterSensitiveData && SensitiveDataFilter.Evaluate(text).IsSensitive)
        {
            return PipelineResult.Reject(RejectReason.Sensitive);
        }

        var source = string.IsNullOrWhiteSpace(sourceAppExe) ? null : ExeName.FileNameOnly(sourceAppExe);
        var entry = _history.Add(text, source);
        return entry is null
            ? PipelineResult.Reject(RejectReason.Empty)
            : new PipelineResult(true, entry, RejectReason.None);
    }
}
