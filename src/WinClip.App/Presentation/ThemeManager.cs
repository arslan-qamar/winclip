using Microsoft.Win32;
using WinClip.Core;

namespace WinClip.Presentation;

/// <summary>
/// Swaps the merged resource dictionaries between Light/Dark.
/// <see cref="ThemePreference.System"/> follows the Windows app-theme setting
/// (<c>AppsUseLightTheme</c>), defaulting to light when the value is absent.
/// </summary>
public static class ThemeManager
{
    public static void Apply(ThemePreference preference)
    {
        var effective = preference switch
        {
            ThemePreference.Light => ThemePreference.Light,
            ThemePreference.Dark => ThemePreference.Dark,
            _ => IsSystemLightTheme() ? ThemePreference.Light : ThemePreference.Dark,
        };

        var app = System.Windows.Application.Current;
        app.Resources.MergedDictionaries.Clear();
        app.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/WinClip;component/Themes/{effective}.xaml"),
        });
        app.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/WinClip;component/Themes/Common.xaml"),
        });
    }

    private static bool IsSystemLightTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
    }
}
