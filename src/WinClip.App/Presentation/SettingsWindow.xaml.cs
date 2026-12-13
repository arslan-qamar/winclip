using System.Windows;
using WinClip.Core;
using WpfComboBox = System.Windows.Controls.ComboBox;
using WpfComboBoxItem = System.Windows.Controls.ComboBoxItem;

namespace WinClip.Presentation;

/// <summary>
/// Plain code-behind settings form (no MVVM framework, per the design
/// constraints). On Save it produces a validated <see cref="AppSettings"/> in
/// <see cref="ResultSettings"/>; the composition root applies it.
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly Action _onClearHistory;

    public SettingsWindow(AppSettings current, Action onClearHistory)
    {
        InitializeComponent();
        _onClearHistory = onClearHistory;

        MaxItemsSlider.Value = current.MaxHistoryItems;
        UpdateMaxItemsLabel();
        MaxItemsSlider.ValueChanged += (_, _) => UpdateMaxItemsLabel();

        SelectComboTag(ExpirationCombo, current.HistoryExpirationMinutes.ToString());
        FilterSensitiveCheck.IsChecked = current.FilterSensitiveData;
        PersistCheck.IsChecked = current.PersistHistory;
        ClearOnLockCheck.IsChecked = current.ClearHistoryOnSessionLock;
        StartOnLoginCheck.IsChecked = current.StartOnLogin;
        SelectComboTag(ThemeCombo, current.Theme.ToString());
        HotkeyText.Text = current.Hotkey;
        ExcludedAppsText.Text = string.Join(Environment.NewLine, current.ExcludedApps);

        ClearHistoryButton.Click += (_, _) =>
        {
            _onClearHistory();
            StatusText.Text = "History cleared (pinned entries were kept).";
        };
        CancelButton.Click += (_, _) => DialogResult = false;
        SaveButton.Click += OnSaveClicked;
    }

    /// <summary>The validated settings chosen by the user; set only after a successful Save.</summary>
    public AppSettings? ResultSettings { get; private set; }

    private void OnSaveClicked(object sender, RoutedEventArgs e)
    {
        if (!HotkeySetting.TryParse(HotkeyText.Text, out var hotkey))
        {
            HotkeyError.Text = "That hotkey isn't valid. Use a modifier plus a key, e.g. Ctrl+Shift+V.";
            HotkeyError.Visibility = Visibility.Visible;
            return;
        }

        HotkeyError.Visibility = Visibility.Collapsed;

        ResultSettings = new AppSettings
        {
            MaxHistoryItems = (int)Math.Round(MaxItemsSlider.Value),
            HistoryExpirationMinutes = int.Parse(GetComboTag(ExpirationCombo, "10080")),
            FilterSensitiveData = FilterSensitiveCheck.IsChecked == true,
            PersistHistory = PersistCheck.IsChecked == true,
            ClearHistoryOnSessionLock = ClearOnLockCheck.IsChecked == true,
            StartOnLogin = StartOnLoginCheck.IsChecked == true,
            Theme = Enum.Parse<ThemePreference>(GetComboTag(ThemeCombo, "System")),
            Hotkey = hotkey.ToString(),
            ExcludedApps = ExcludedAppsText.Text
                .Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .ToList(),
        };
        ResultSettings.Normalize();
        DialogResult = true;
    }

    private void UpdateMaxItemsLabel() => MaxItemsLabel.Text = ((int)Math.Round(MaxItemsSlider.Value)).ToString();

    private static void SelectComboTag(WpfComboBox combo, string tag)
    {
        foreach (var item in combo.Items.OfType<WpfComboBoxItem>())
        {
            if (string.Equals(item.Tag?.ToString(), tag, StringComparison.Ordinal))
            {
                combo.SelectedItem = item;
                return;
            }
        }

        combo.SelectedIndex = 0;
    }

    private static string GetComboTag(WpfComboBox combo, string fallback)
        => (combo.SelectedItem as WpfComboBoxItem)?.Tag?.ToString() ?? fallback;
}
