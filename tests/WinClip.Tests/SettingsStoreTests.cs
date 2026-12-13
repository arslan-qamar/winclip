using WinClip.Core;

namespace WinClip.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "winclip-tests-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_directory, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        var store = new SettingsStore(FilePath);

        var settings = store.Load();

        Assert.Equal(100, settings.MaxHistoryItems);
        Assert.False(settings.PersistHistory);
    }

    [Fact]
    public void SaveThenLoad_RoundTrips_AndLeavesNoTempFile()
    {
        var store = new SettingsStore(FilePath);
        var expected = new AppSettings
        {
            MaxHistoryItems = 250,
            HistoryExpirationMinutes = 1440,
            PersistHistory = true,
            Theme = ThemePreference.Dark,
            Hotkey = "Ctrl+Alt+V",
            ExcludedApps = ["keepass.exe"],
        };

        store.Save(expected);
        var loaded = store.Load();

        Assert.Equal(250, loaded.MaxHistoryItems);
        Assert.Equal(1440, loaded.HistoryExpirationMinutes);
        Assert.True(loaded.PersistHistory);
        Assert.Equal(ThemePreference.Dark, loaded.Theme);
        Assert.Equal("Ctrl+Alt+V", loaded.Hotkey);
        Assert.Equal(["keepass.exe"], loaded.ExcludedApps);
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public void Load_CorruptFile_ReturnsDefaultsInsteadOfThrowing()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, "{ this is not json !!!");

        var store = new SettingsStore(FilePath);
        var settings = store.Load();

        Assert.Equal(100, settings.MaxHistoryItems);
    }
}
