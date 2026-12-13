using System.Runtime.InteropServices;
using System.Windows.Interop;
using WinClip.Core;

namespace WinClip.Infrastructure;

/// <summary>
/// Registers a single global hotkey on a hidden window via
/// <c>RegisterHotKey</c> and raises <see cref="Pressed"/> on <c>WM_HOTKEY</c>.
/// No global keyboard hook is installed — registration fails cleanly (and the
/// caller is told) when another app already owns the combination.
/// </summary>
public sealed class HotkeyManager : IDisposable
{
    private const int HotkeyId = 0x5743; // "WC"

    private readonly IntPtr _hwnd;
    private readonly HwndSource? _source;
    private bool _registered;
    private bool _disposed;

    public HotkeyManager(IntPtr hwnd, HotkeySetting setting)
    {
        _hwnd = hwnd;
        Current = setting;
        _source = HwndSource.FromHwnd(hwnd);
        _source?.AddHook(WndProc);
    }

    public HotkeySetting Current { get; private set; }

    public bool IsRegistered => _registered;

    public event EventHandler? Pressed;

    /// <returns><see langword="true"/> on success; <paramref name="win32Error"/> is the OS error otherwise.</returns>
    public bool TryRegister(out int win32Error)
    {
        Unregister();
        _registered = Win32Interop.RegisterHotKey(
            _hwnd, HotkeyId, (uint)Current.Modifiers, Current.VirtualKey);
        win32Error = _registered ? 0 : Marshal.GetLastWin32Error();
        return _registered;
    }

    public bool Update(HotkeySetting setting, out int win32Error)
    {
        Current = setting;
        return TryRegister(out win32Error);
    }

    public void Unregister()
    {
        if (_registered)
        {
            Win32Interop.UnregisterHotKey(_hwnd, HotkeyId);
            _registered = false;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Interop.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke(this, EventArgs.Empty);
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Unregister();
        _source?.RemoveHook(WndProc);
    }
}
