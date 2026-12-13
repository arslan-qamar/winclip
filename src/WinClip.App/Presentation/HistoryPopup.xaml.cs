using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using WinClip.Core;

namespace WinClip.Presentation;

/// <summary>
/// Keyboard-first history popup: search box stays focused, arrow keys move the
/// selection, Enter pastes into the previously focused application, Ctrl+P
/// pins/unpins, Del removes, Esc closes. Also closes when it loses activation
/// (mirroring the behaviour of Win+V).
/// </summary>
public partial class HistoryPopup : Window
{
    private readonly HistoryManager _history;
    private readonly Action<ClipboardEntry> _onPaste;
    private readonly Action _onClosed;
    private bool _closed;

    public HistoryPopup(HistoryManager history, Action<ClipboardEntry> onPaste, Action onClosed)
    {
        InitializeComponent();
        _history = history;
        _onPaste = onPaste;
        _onClosed = onClosed;

        SearchBox.TextChanged += (_, _) => Refresh(selectFirst: true);
        ResultsList.MouseDoubleClick += (_, _) => PasteSelected();
        PreviewKeyDown += OnPreviewKeyDown;
        Deactivated += (_, _) => Close();
        _history.Changed += OnHistoryChanged;

        Refresh(selectFirst: true);
        PositionNearCursor();
        Loaded += (_, _) => SearchBox.Focus();
    }

    private void OnHistoryChanged(object? sender, EventArgs e)
    {
        if (!_closed)
        {
            Dispatcher.InvokeAsync(() => Refresh(selectFirst: false));
        }
    }

    private void Refresh(bool selectFirst)
    {
        var previouslySelectedId = (ResultsList.SelectedItem as ClipboardEntry)?.Id;
        var items = _history.Search(SearchBox.Text);
        ResultsList.ItemsSource = items;

        var index = -1;
        if (!selectFirst && previouslySelectedId is { } id)
        {
            index = items.ToList().FindIndex(e => e.Id == id);
        }

        ResultsList.SelectedIndex = index >= 0 ? index : (items.Count > 0 ? 0 : -1);
    }

    private void PositionNearCursor()
    {
        var cursor = System.Windows.Forms.Control.MousePosition; // screen coordinates
        var workArea = SystemParameters.WorkArea;
        Left = Math.Clamp(cursor.X + 10, workArea.Left, Math.Max(workArea.Left, workArea.Right - Width));
        Top = Math.Clamp(cursor.Y + 10, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - Height));
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        switch (e.Key)
        {
            case System.Windows.Input.Key.Down:
                SelectOffset(1);
                e.Handled = true;
                break;
            case System.Windows.Input.Key.Up:
                SelectOffset(-1);
                e.Handled = true;
                break;
            case System.Windows.Input.Key.Enter: // (Return is an alias of the same value)
                PasteSelected();
                e.Handled = true;
                break;
            case System.Windows.Input.Key.Escape:
                Close();
                e.Handled = true;
                break;
            case System.Windows.Input.Key.Delete:
                // Let the search box keep its normal forward-delete editing
                // while it has text; Del deletes an entry only once the
                // search box is empty (where Delete would do nothing anyway).
                if (e.OriginalSource is System.Windows.Controls.TextBox && SearchBox.Text.Length > 0)
                {
                    break;
                }

                DeleteSelected();
                e.Handled = true;
                break;
            case System.Windows.Input.Key.P
                when System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control):
                TogglePinSelected();
                e.Handled = true;
                break;
        }
    }

    private void SelectOffset(int delta)
    {
        if (ResultsList.Items.Count == 0)
        {
            return;
        }

        var next = Math.Clamp(ResultsList.SelectedIndex + delta, 0, ResultsList.Items.Count - 1);
        ResultsList.SelectedIndex = next;
        ResultsList.ScrollIntoView(ResultsList.SelectedItem);
    }

    private void PasteSelected()
    {
        if (ResultsList.SelectedItem is ClipboardEntry entry)
        {
            _onPaste(entry);
        }
    }

    private void DeleteSelected()
    {
        if (ResultsList.SelectedItem is ClipboardEntry entry)
        {
            _history.Remove(entry.Id);
            Refresh(selectFirst: true);
        }
    }

    private void TogglePinSelected()
    {
        if (ResultsList.SelectedItem is ClipboardEntry entry)
        {
            _history.TogglePin(entry.Id);
            Refresh(selectFirst: false);
        }
    }

    private void OnPinClicked(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: Guid id })
        {
            _history.TogglePin(id);
            Refresh(selectFirst: false);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (!_closed)
        {
            _closed = true;
            _history.Changed -= OnHistoryChanged;
            _onClosed();
        }

        base.OnClosed(e);
    }
}

/// <summary>Formats a timestamp as "Just now" / "5m ago" / "2h ago" / "3d ago" / date.</summary>
public sealed class RelativeTimeConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not DateTimeOffset created)
        {
            return string.Empty;
        }

        var elapsed = DateTimeOffset.UtcNow - created;
        return elapsed.TotalMinutes switch
        {
            < 1 => "Just now",
            < 60 => $"{(int)elapsed.TotalMinutes}m ago",
            < 60 * 24 => $"{(int)elapsed.TotalHours}h ago",
            < 60 * 24 * 30 => $"{(int)elapsed.TotalDays}d ago",
            _ => created.ToString("yyyy-MM-dd", culture),
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class PinTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true ? "Pinned" : "Pin";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
