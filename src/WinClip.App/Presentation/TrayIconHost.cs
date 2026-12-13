using System.IO;
using System.Windows.Forms;
using WinClip.Core;

namespace WinClip.Presentation;

/// <summary>
/// Owns the <see cref="NotifyIcon"/> and its context menu. The menu mirrors
/// the important runtime state (paused monitoring, start-on-login) so the
/// tray is fully usable without opening Settings.
/// </summary>
public sealed class TrayIconHost : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _startupItem;

    public TrayIconHost(HotkeySetting hotkey, Action onShowHistory, Action onTogglePause,
        Func<bool> isPaused, Action onClearHistory, Action onSettings,
        Func<bool> isStartOnLogin, Action<bool> setStartOnLogin, Action onExit)
    {
        _menu = new ContextMenuStrip();

        var historyItem = new ToolStripMenuItem($"History ({hotkey})");
        historyItem.Click += (_, _) => onShowHistory();
        _menu.Items.Add(historyItem);

        _pauseItem = new ToolStripMenuItem("Pause monitoring");
        _pauseItem.Click += (_, _) => onTogglePause();
        _menu.Items.Add(_pauseItem);

        _startupItem = new ToolStripMenuItem("Start on login")
        {
            CheckOnClick = false,
            Checked = isStartOnLogin(),
        };
        _startupItem.Click += (_, _) =>
        {
            var next = !_startupItem.Checked;
            setStartOnLogin(next);
            _startupItem.Checked = next;
        };
        _menu.Items.Add(_startupItem);

        _menu.Items.Add(new ToolStripSeparator());

        var clearItem = new ToolStripMenuItem("Clear history");
        clearItem.Click += (_, _) => onClearHistory();
        _menu.Items.Add(clearItem);

        var settingsItem = new ToolStripMenuItem("Settings…");
        settingsItem.Click += (_, _) => onSettings();
        _menu.Items.Add(settingsItem);

        _menu.Items.Add(new ToolStripSeparator());

        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) => onExit();
        _menu.Items.Add(exitItem);

        _icon = new NotifyIcon
        {
            Text = "WinClip",
            Icon = LoadIcon(),
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => onShowHistory();

        RefreshState(isPaused(), isStartOnLogin());
    }

    public void RefreshState(bool paused, bool startOnLogin)
    {
        _pauseItem.Checked = paused;
        _pauseItem.Text = paused ? "Resume monitoring" : "Pause monitoring";
        _startupItem.Checked = startOnLogin;
        _icon.Text = paused ? "WinClip (monitoring paused)" : "WinClip";
    }

    /// <summary>Best-effort tray notification (balloon tips are deprecated but still shown by Windows).</summary>
    public void ShowNotification(string title, string message)
    {
        _icon.BalloonTipTitle = title;
        _icon.BalloonTipText = message;
        _icon.ShowBalloonTip(4000);
    }

    private static Icon LoadIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/Assets/WinClip.ico", UriKind.Absolute);
            var streamInfo = System.Windows.Application.GetResourceStream(uri);
            if (streamInfo is not null)
            {
                using var stream = streamInfo.Stream;
                // The Icon constructor copies the image data, so disposing the
                // stream afterwards is safe.
                return new Icon(stream);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UriFormatException)
        {
            // Fall through to the system icon.
        }

        return SystemIcons.Application;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
    }
}
