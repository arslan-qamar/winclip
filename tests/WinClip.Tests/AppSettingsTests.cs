using WinClip.Core;

namespace WinClip.Tests;

public class AppSettingsTests
{
    [Fact]
    public void Defaults_ArePrivacyFirst()
    {
        var settings = new AppSettings();

        Assert.Equal(100, settings.MaxHistoryItems);
        Assert.False(settings.PersistHistory);
        Assert.True(settings.FilterSensitiveData);
        Assert.False(settings.ClearHistoryOnSessionLock);
        Assert.Equal("Ctrl+Shift+V", settings.Hotkey);
        Assert.NotNull(settings.Retention);
    }

    [Fact]
    public void Normalize_ClampsOutOfRangeValues()
    {
        var settings = new AppSettings
        {
            MaxHistoryItems = 999_999,
            HistoryExpirationMinutes = -5,
            MaxTextLengthChars = 1,
            Hotkey = "nonsense",
        };

        settings.Normalize();

        Assert.Equal(AppSettings.MaxHistoryItemsLimit, settings.MaxHistoryItems);
        Assert.Equal(0, settings.HistoryExpirationMinutes);
        Assert.Null(settings.Retention);
        Assert.Equal(AppSettings.MinTextLengthChars, settings.MaxTextLengthChars);
        Assert.Equal("Ctrl+Shift+V", settings.Hotkey);
    }

    [Theory]
    [InlineData("Ctrl+Shift+V", HotkeyModifiers.Control | HotkeyModifiers.Shift, 'V')]
    [InlineData("ctrl+alt+f9", HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x70 + 8)]
    [InlineData("Win+Shift+3", HotkeyModifiers.Windows | HotkeyModifiers.Shift, '3')]
    [InlineData("Control+Super+P", null, 0)] // "super" is not a recognised modifier
    public void TryParse_HandlesValidAndInvalid(string text, HotkeyModifiers? expectedModifiers, int expectedKey)
    {
        var parsed = HotkeySetting.TryParse(text, out var setting);

        if (expectedModifiers is null)
        {
            Assert.False(parsed);
        }
        else
        {
            Assert.True(parsed);
            Assert.Equal(expectedModifiers.Value, setting.Modifiers);
            Assert.Equal((ushort)expectedKey, setting.VirtualKey);
        }
    }

    [Theory]
    [InlineData("V")] // no modifier: would fire while typing
    [InlineData("Ctrl+")] // missing key
    [InlineData("Ctrl+Shift")] // last token is a modifier, not a key
    [InlineData("Ctrl+Shift+F99")]
    [InlineData("")]
    [InlineData(null)]
    public void TryParse_RejectsUnsafeValues(string? text)
    {
        Assert.False(HotkeySetting.TryParse(text, out _));
    }

    [Fact]
    public void HotkeySetting_ToString_IsCanonicalAndRoundTrips()
    {
        Assert.True(HotkeySetting.TryParse("shift+control+v", out var setting));
        Assert.Equal("Ctrl+Shift+V", setting.ToString());

        Assert.True(HotkeySetting.TryParse(setting.ToString(), out var roundTripped));
        Assert.Equal(setting, roundTripped);
    }

    [Fact]
    public void ExcludedApps_AreNormalisedAndMatchedCaseInsensitively()
    {
        var settings = new AppSettings
        {
            ExcludedApps =
            [
                "keepass",
                @"C:\Tools\Bitwarden.exe",
                "KEEPASS.EXE", // duplicate after normalisation
                "  ",
                "\"C:\\Program Files\\1Password\\1password.exe\"",
            ],
        };

        settings.Normalize();

        Assert.Equal(["keepass.exe", "Bitwarden.exe", "1password.exe"], settings.ExcludedApps);
        Assert.True(settings.IsAppExcluded("KeePass.EXE"));
        Assert.True(settings.IsAppExcluded(@"C:\Tools\bitwarden.exe"));
        Assert.False(settings.IsAppExcluded("notepad.exe"));
        Assert.False(settings.IsAppExcluded(null));
    }

    [Fact]
    public void Retention_ZeroMinutesMeansNeverExpires()
    {
        var settings = new AppSettings { HistoryExpirationMinutes = 0 };
        Assert.Null(settings.Retention);

        settings.HistoryExpirationMinutes = 60;
        Assert.Equal(TimeSpan.FromHours(1), settings.Retention);
    }
}
