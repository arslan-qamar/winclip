using System.Windows.Interop;
using WinClip.Infrastructure;
using WpfClipboard = System.Windows.Clipboard;

namespace WinClip.Core;

/// <summary>
/// Event-driven clipboard monitoring: registers the host window with
/// <c>AddClipboardFormatListener</c> so Windows posts <c>WM_CLIPBOARDUPDATE</c>
/// on every clipboard change. No polling, no hooks.
///
/// On each update the opt-out format
/// (<c>ExcludeClipboardContentFromMonitorProcessing</c>) is honoured before
/// anything is read. Text is read on the UI thread (WPF's clipboard API is
/// STA-bound) together with the foreground process name, then handed to the
/// pipeline. Image/file copies simply yield empty text and are ignored —
/// WinClip is text-only.
/// </summary>
public sealed class ClipboardMonitor : IDisposable
{
    private readonly IntPtr _hwnd;
    private readonly HwndSource? _source;
    private readonly Action<string, string?> _onText;
    private bool _disposed;

    public ClipboardMonitor(IntPtr hwnd, Action<string, string?> onText)
    {
        _hwnd = hwnd;
        _onText = onText;
        _source = HwndSource.FromHwnd(hwnd);
        _source?.AddHook(WndProc);
        Win32Interop.AddClipboardFormatListener(hwnd);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Interop.WM_CLIPBOARDUPDATE)
        {
            try
            {
                HandleClipboardUpdate();
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                // Clipboard is temporarily held open by another app; the next
                // WM_CLIPBOARDUPDATE will arrive when it changes again.
            }
        }

        return IntPtr.Zero;
    }

    private void HandleClipboardUpdate()
    {
        if (Win32Interop.HasExcludeFromMonitorFormat(_hwnd))
        {
            return;
        }

        var text = WpfClipboard.GetText();
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var sourceApp = ForegroundApp.GetProcessExeName(Win32Interop.GetForegroundWindow());
        _onText(text, sourceApp);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Win32Interop.RemoveClipboardFormatListener(_hwnd);
        _source?.RemoveHook(WndProc);
    }
}
