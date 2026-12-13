namespace WinClip.Core;

public enum ThemePreference
{
    System,
    Light,
    Dark,
}

/// <summary>
/// Global-hotkey modifier flags. Values intentionally match the Win32
/// <c>MOD_ALT</c> / <c>MOD_CONTROL</c> / <c>MOD_SHIFT</c> / <c>MOD_WIN</c>
/// constants so the Windows interop layer can cast directly.
/// </summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 0x0001,
    Control = 0x0002,
    Shift = 0x0004,
    Windows = 0x0008,
}

/// <summary>
/// A parsed global hotkey such as <c>Ctrl+Shift+V</c>. Parsing lives here (not
/// in the Windows project) so it is unit-testable on any platform.
/// </summary>
public readonly record struct HotkeySetting(HotkeyModifiers Modifiers, ushort VirtualKey)
{
    public static HotkeySetting Default => new(HotkeyModifiers.Control | HotkeyModifiers.Shift, (ushort)'V');

    public override string ToString()
    {
        var parts = new List<string>(5);
        if (Modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Windows)) parts.Add("Win");
        parts.Add(VirtualKey is >= 0x70 and <= 0x87
            ? $"F{VirtualKey - 0x70 + 1}"
            : ((char)VirtualKey).ToString());
        return string.Join("+", parts);
    }

    /// <summary>
    /// Parses strings such as <c>"Ctrl+Shift+V"</c>, <c>"control+alt+f9"</c> or
    /// <c>"Win+Shift+3"</c>. At least one modifier is required, so a hotkey can
    /// never fire from ordinary typing. The key is the last <c>+</c>-separated
    /// token: a letter, a digit, or F1–F24.
    /// </summary>
    public static bool TryParse(string? text, out HotkeySetting setting)
    {
        setting = Default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].ToLowerInvariant())
            {
                case "ctrl":
                case "control":
                    modifiers |= HotkeyModifiers.Control;
                    break;
                case "alt":
                    modifiers |= HotkeyModifiers.Alt;
                    break;
                case "shift":
                    modifiers |= HotkeyModifiers.Shift;
                    break;
                case "win":
                case "windows":
                case "meta":
                    modifiers |= HotkeyModifiers.Windows;
                    break;
                default:
                    return false;
            }
        }

        if (modifiers == HotkeyModifiers.None)
        {
            return false;
        }

        if (!TryParseVirtualKey(parts[^1], out var virtualKey))
        {
            return false;
        }

        setting = new HotkeySetting(modifiers, virtualKey);
        return true;
    }

    private static bool TryParseVirtualKey(string token, out ushort virtualKey)
    {
        virtualKey = 0;
        if (token.Length == 1)
        {
            var c = char.ToUpperInvariant(token[0]);
            if (c is (>= 'A' and <= 'Z') or (>= '0' and <= '9'))
            {
                virtualKey = c;
                return true;
            }

            return false;
        }

        if (token[0] is 'F' or 'f'
            && int.TryParse(token.AsSpan(1), out var functionKey)
            && functionKey is >= 1 and <= 24)
        {
            virtualKey = (ushort)(0x70 + functionKey - 1);
            return true;
        }

        return false;
    }
}

/// <summary>Helpers for Windows executable names such as <c>notepad.exe</c>.</summary>
public static class ExeName
{
    /// <summary>
    /// Extracts the final path segment (accepting both <c>\</c> and <c>/</c> on
    /// any platform) and trims surrounding quotes/whitespace.
    /// </summary>
    public static string FileNameOnly(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var trimmed = value.Trim().Trim('"');
        var separators = trimmed.LastIndexOfAny(['\\', '/']);
        return separators >= 0 ? trimmed[(separators + 1)..] : trimmed;
    }

    /// <summary>
    /// Normalises an excluded-app entry to a bare <c>name.exe</c> file name,
    /// appending <c>.exe</c> when the extension was omitted.
    /// </summary>
    public static string Normalize(string? value)
    {
        var name = FileNameOnly(value);
        if (name.Length == 0)
        {
            return string.Empty;
        }

        return name.Contains('.') ? name : name + ".exe";
    }
}

/// <summary>
/// Local JSON configuration. Defaults are privacy-first: in-memory only,
/// sensitive-data filtering on, nothing persisted, no network anything.
/// <see cref="Normalize"/> clamps values to safe ranges after loading.
/// </summary>
public sealed class AppSettings
{
    public const int MinHistoryItems = 10;
    public const int MaxHistoryItemsLimit = 1000;
    public const int MinTextLengthChars = 1024;
    public const int MaxTextLengthLimit = 1_000_000;

    /// <summary>Maximum number of unpinned entries kept. Pinned entries are exempt.</summary>
    public int MaxHistoryItems { get; set; } = 100;

    /// <summary>Minutes before an unpinned entry expires. 0 means never.</summary>
    public int HistoryExpirationMinutes { get; set; } = 7 * 24 * 60;

    /// <summary>Reject copies that look like common secrets (best-effort).</summary>
    public bool FilterSensitiveData { get; set; } = true;

    /// <summary>Persist history encrypted with DPAPI. Off by default.</summary>
    public bool PersistHistory { get; set; }

    public bool ClearHistoryOnSessionLock { get; set; }

    public bool StartOnLogin { get; set; }

    public ThemePreference Theme { get; set; } = ThemePreference.System;

    /// <summary>Canonical hotkey string, e.g. <c>"Ctrl+Shift+V"</c>.</summary>
    public string Hotkey { get; set; } = HotkeySetting.Default.ToString();

    /// <summary>Executable file names whose copies are never recorded.</summary>
    public List<string> ExcludedApps { get; set; } = [];

    /// <summary>Copies longer than this are ignored, bounding memory use.</summary>
    public int MaxTextLengthChars { get; set; } = 262_144;

    public HotkeySetting ParsedHotkey
        => HotkeySetting.TryParse(Hotkey, out var parsed) ? parsed : HotkeySetting.Default;

    public TimeSpan? Retention => RetentionPolicy.FromMinutes(HistoryExpirationMinutes);

    public bool IsAppExcluded(string? sourceAppExe)
    {
        var name = ExeName.Normalize(sourceAppExe);
        return name.Length > 0
               && ExcludedApps.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Clamps every value to a safe range and normalises the exclusion list.</summary>
    public void Normalize()
    {
        MaxHistoryItems = Math.Clamp(MaxHistoryItems, MinHistoryItems, MaxHistoryItemsLimit);
        HistoryExpirationMinutes = Math.Max(0, HistoryExpirationMinutes);
        MaxTextLengthChars = Math.Clamp(MaxTextLengthChars, MinTextLengthChars, MaxTextLengthLimit);
        Hotkey = ParsedHotkey.ToString();
        ExcludedApps = NormalizeExcludedApps(ExcludedApps);
    }

    public static List<string> NormalizeExcludedApps(IEnumerable<string>? apps)
    {
        var result = new List<string>();
        if (apps is null)
        {
            return result;
        }

        foreach (var app in apps)
        {
            var normalised = ExeName.Normalize(app);
            if (normalised.Length > 0
                && !result.Any(r => string.Equals(r, normalised, StringComparison.OrdinalIgnoreCase)))
            {
                result.Add(normalised);
            }
        }

        return result;
    }
}
