using System.Runtime.InteropServices;
using WinClip.Infrastructure;
using Win32Input = WinClip.Infrastructure.Win32Interop;
using WpfClipboard = System.Windows.Clipboard;

namespace WinClip.Core;

/// <summary>
/// Quick-paste: puts the chosen entry back on the clipboard, restores focus
/// to the window that was active before the history popup opened, and sends
/// a synthetic Ctrl+V with <c>SendInput</c>.
///
/// Best effort by design: Windows' UIPI means a non-elevated process cannot
/// inject input into an elevated target, and foreground-switching rules can
/// refuse <c>SetForegroundWindow</c>. In every failure mode the text is still
/// on the clipboard, so a manual Ctrl+V finishes the job.
/// </summary>
public sealed class PasteService
{
    private const ushort VkControl = 0x11;
    private const ushort VkV = (ushort)'V';

    public static IntPtr CaptureForegroundWindow() => Win32Interop.GetForegroundWindow();

    /// <returns><see langword="true"/> only when the synthetic Ctrl+V was delivered.</returns>
    public bool Paste(string text, IntPtr targetWindow)
    {
        if (!TrySetClipboard(text))
        {
            return false;
        }

        if (targetWindow == IntPtr.Zero || !Win32Interop.IsWindow(targetWindow))
        {
            return false;
        }

        Win32Interop.SetForegroundWindow(targetWindow);
        // Give the focus switch a moment to settle before injecting keys.
        Thread.Sleep(50);
        return SendControlV();
    }

    private static bool TrySetClipboard(string text)
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                WpfClipboard.SetText(text);
                return true;
            }
            catch (ExternalException)
            {
                Thread.Sleep(25); // clipboard busy; brief retry
            }
        }

        return false;
    }

    private static bool SendControlV()
    {
        var inputs = new[]
        {
            Key(VkControl, keyUp: false),
            Key(VkV, keyUp: false),
            Key(VkV, keyUp: true),
            Key(VkControl, keyUp: true),
        };

        var sent = Win32Input.SendInput(
            (uint)inputs.Length, inputs, Marshal.SizeOf<Win32Input.INPUT>());
        return sent == inputs.Length;
    }

    private static Win32Input.INPUT Key(ushort virtualKey, bool keyUp) => new()
    {
        Type = Win32Input.InputKeyboard,
        U = new Win32Input.InputUnion
        {
            Ki = new Win32Input.KEYBDINPUT
            {
                WVk = virtualKey,
                WScan = 0,
                DwFlags = keyUp ? Win32Input.KeyEventFKeyUp : 0,
                Time = 0,
                DwExtraInfo = IntPtr.Zero,
            },
        },
    };
}
