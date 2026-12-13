using WinClip.Core;

namespace WinClip.Tests;

public class ClipboardPipelineTests
{
    private static (ClipboardPipeline Pipeline, HistoryManager History, AppSettings Settings) Create()
    {
        var settings = new AppSettings();
        var history = new HistoryManager(settings.MaxHistoryItems, settings.Retention);
        var pipeline = new ClipboardPipeline(history, () => settings);
        return (pipeline, history, settings);
    }

    [Fact]
    public void OrdinaryCopy_IsAccepted()
    {
        var (pipeline, history, _) = Create();

        var result = pipeline.Process("hello", "notepad.exe");

        Assert.True(result.Accepted);
        Assert.Equal("hello", Assert.Single(history.Snapshot()).Text);
    }

    [Fact]
    public void PausedMonitoring_RejectsEverything_UntilResumed()
    {
        var (pipeline, history, _) = Create();
        pipeline.SetPaused(true);

        var rejected = pipeline.Process("while paused", "notepad.exe");
        pipeline.SetPaused(false);
        var accepted = pipeline.Process("after resume", "notepad.exe");

        Assert.Equal(RejectReason.Paused, rejected.Reason);
        Assert.True(accepted.Accepted);
        Assert.Equal("after resume", Assert.Single(history.Snapshot()).Text);
    }

    [Fact]
    public void ExcludedApp_IsRejected()
    {
        var (pipeline, history, settings) = Create();
        settings.ExcludedApps = ["keepass.exe"];

        var result = pipeline.Process("a password", "KeePass.exe");

        Assert.Equal(RejectReason.ExcludedApp, result.Reason);
        Assert.Empty(history.Snapshot());
    }

    [Fact]
    public void SensitiveContent_IsRejected_WhenFilteringEnabled()
    {
        var (pipeline, history, settings) = Create();

        var rejected = pipeline.Process("4111 1111 1111 1111", "notepad.exe");
        Assert.Equal(RejectReason.Sensitive, rejected.Reason);
        Assert.Empty(history.Snapshot());

        settings.FilterSensitiveData = false;
        var accepted = pipeline.Process("4111 1111 1111 1111", "notepad.exe");
        Assert.True(accepted.Accepted);
    }

    [Fact]
    public void OversizedOrEmptyContent_IsRejected()
    {
        var (pipeline, history, settings) = Create();
        settings.MaxTextLengthChars = 8;

        Assert.Equal(RejectReason.TooLarge, pipeline.Process("123456789", "a.exe").Reason);
        Assert.Equal(RejectReason.Empty, pipeline.Process("   ", "a.exe").Reason);
        Assert.Empty(history.Snapshot());
    }
}
