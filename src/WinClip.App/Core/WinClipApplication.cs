using System.IO;
using System.Windows;
using Microsoft.Win32;
using WinClip.Core;
using WinClip.Infrastructure;
using WinClip.Presentation;

namespace WinClip.Core;

/// <summary>
/// Composition root and lifecycle owner: settings → history → clipboard
/// monitor → hotkey → tray → popup/settings windows. All of it hangs off one
/// hidden top-level window whose HWND receives clipboard and hotkey messages;
/// there is no background service and no visible main window.
/// </summary>
public sealed class WinClipApplication : IDisposable
{
    private readonly Window _hostWindow;
    private readonly SettingsStore _settingsStore;
    private readonly IHistoryStorage _storage;
    private readonly HistoryManager _history;
    private readonly ClipboardPipeline _pipeline;
    private readonly ClipboardMonitor _monitor;
    private readonly HotkeyManager _hotkey;
    private readonly PasteService _paste = new();
    private readonly TrayIconHost _tray;

    private AppSettings _settings;
    private HistoryPopup? _popup;
    private SettingsWindow? _settingsWindow;
    private IntPtr _pasteTargetWindow;
    private bool _disposed;

    public WinClipApplication()
    {
        _settingsStore = SettingsStore.CreateDefault();
        var firstRun = !File.Exists(_settingsStore.FilePath);
        _settings = _settingsStore.Load();

        ThemeManager.Apply(_settings.Theme);

        _history = new HistoryManager(_settings.MaxHistoryItems, _settings.Retention);
        _pipeline = new ClipboardPipeline(_history, () => _settings);
        _storage = EncryptedStorage.CreateDefault();
        if (_settings.PersistHistory)
        {
            RestoreHistory();
        }

        // Hidden host window purely as a message target for Win32 listeners.
        _hostWindow = new Window
        {
            Width = 1,
            Height = 1,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            Visibility = Visibility.Hidden,
            Opacity = 0,
        };
        var hwnd = new System.Windows.Interop.WindowInteropHelper(_hostWindow).EnsureHandle();

        _monitor = new ClipboardMonitor(hwnd, OnClipboardText);

        _hotkey = new HotkeyManager(hwnd, _settings.ParsedHotkey);
        _hotkey.Pressed += (_, _) => TogglePopup();
        var hotkeyRegistered = _hotkey.TryRegister(out var hotkeyError);

        _tray = new TrayIconHost(
            hotkey: _settings.ParsedHotkey,
            onShowHistory: TogglePopup,
            onTogglePause: TogglePaused,
            isPaused: () => _pipeline.IsPaused,
            onClearHistory: ClearHistory,
            onSettings: ShowSettings,
            isStartOnLogin: () => _settings.StartOnLogin,
            setStartOnLogin: SetStartOnLogin,
            onExit: () => System.Windows.Application.Current.Shutdown());
        _tray.RefreshState(_pipeline.IsPaused, _settings.StartOnLogin);

        if (!hotkeyRegistered)
        {
            _tray.ShowNotification(
                "WinClip hotkey unavailable",
                $"{_settings.ParsedHotkey} is already used by another app (error {hotkeyError}). " +
                "Right-click the tray icon → Settings to choose a different one.");
        }
        else if (firstRun)
        {
            _tray.ShowNotification(
                "WinClip is running",
                $"Press {_settings.ParsedHotkey} anywhere to open your history. " +
                "Right-click the tray icon for settings.");
        }

        // Keep the registry value in sync with settings (e.g. after moving the exe).
        try
        {
            StartupManager.SetEnabled(_settings.StartOnLogin);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException)
        {
            // Non-fatal: the Start on login toggle will report the next change.
        }

        SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    private void OnClipboardText(string text, string? sourceApp)
    {
        var result = _pipeline.Process(text, sourceApp);
        if (result.Accepted && _settings.PersistHistory)
        {
            SaveHistory();
        }
    }

    private void TogglePopup()
    {
        if (_popup is not null)
        {
            ClosePopup();
            return;
        }

        // Remember where the user's paste should land before our popup steals focus.
        _pasteTargetWindow = PasteService.CaptureForegroundWindow();
        _popup = new HistoryPopup(_history, OnPopupPaste, () => _popup = null);
        _popup.Show();
    }

    private void OnPopupPaste(ClipboardEntry entry)
    {
        var target = _pasteTargetWindow;
        ClosePopup();
        _history.Touch(entry.Id);
        _paste.Paste(entry.Text, target);
    }

    private void ClosePopup()
    {
        _popup?.Close();
        _popup = null;
    }

    private void TogglePaused()
    {
        _pipeline.SetPaused(!_pipeline.IsPaused);
        _tray.RefreshState(_pipeline.IsPaused, _settings.StartOnLogin);
    }

    private void ClearHistory()
    {
        _history.Clear(includePinned: false);
        if (_settings.PersistHistory)
        {
            SaveHistory();
        }
    }

    private void SetStartOnLogin(bool enabled)
    {
        _settings.StartOnLogin = enabled;
        _settingsStore.Save(_settings);
        try
        {
            StartupManager.SetEnabled(enabled);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException)
        {
            _tray.ShowNotification("WinClip", "Could not update the start-on-login setting.");
        }

        _tray.RefreshState(_pipeline.IsPaused, enabled);
    }

    private void ShowSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        var window = new SettingsWindow(_settings, ClearHistory);
        _settingsWindow = window;
        try
        {
            if (window.ShowDialog() == true && window.ResultSettings is not null)
            {
                ApplySettings(window.ResultSettings);
            }
        }
        finally
        {
            _settingsWindow = null;
        }
    }

    private void ApplySettings(AppSettings newSettings)
    {
        _settings = newSettings;
        _settingsStore.Save(_settings);

        _history.SetMaxItems(_settings.MaxHistoryItems);
        _history.SetRetention(_settings.Retention);
        ThemeManager.Apply(_settings.Theme);

        if (!_hotkey.Update(_settings.ParsedHotkey, out var error))
        {
            _tray.ShowNotification(
                "WinClip hotkey unavailable",
                $"{_settings.ParsedHotkey} is already used by another app (error {error}).");
        }

        try
        {
            StartupManager.SetEnabled(_settings.StartOnLogin);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException)
        {
            _tray.ShowNotification("WinClip", "Could not update the start-on-login setting.");
        }

        if (_settings.PersistHistory)
        {
            SaveHistory();
        }
        else
        {
            _storage.Delete();
        }

        _tray.RefreshState(_pipeline.IsPaused, _settings.StartOnLogin);
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        switch (e.Reason)
        {
            case SessionSwitchReason.SessionLock:
                if (_settings.ClearHistoryOnSessionLock)
                {
                    _history.Clear(includePinned: true);
                    if (_settings.PersistHistory)
                    {
                        SaveHistory();
                    }
                }
                break;
            case SessionSwitchReason.SessionUnlock:
                _history.PruneExpired();
                break;
        }
    }

    private void RestoreHistory()
    {
        foreach (var entry in _storage.Load())
        {
            _history.AddRestored(entry);
        }
    }

    private void SaveHistory()
    {
        try
        {
            _storage.Save(_history.Snapshot());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                     or System.Security.Cryptography.CryptographicException)
        {
            // Persistence is optional; failing to save must never break the tray app.
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        SystemEvents.SessionSwitch -= OnSessionSwitch;

        if (_settings.PersistHistory)
        {
            SaveHistory();
        }

        ClosePopup();
        _settingsWindow?.Close();
        _hotkey.Dispose();
        _monitor.Dispose();
        _tray.Dispose();
        _hostWindow.Close();
    }
}
