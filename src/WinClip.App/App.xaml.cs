using System.Windows;
using WinClip.Core;

namespace WinClip;

/// <summary>
/// WPF entry point. The app is tray-resident with no main window, so shutdown
/// is explicit (tray Exit). A named mutex enforces a single running instance.
/// </summary>
public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private WinClipApplication? _application;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(initiallyOwned: true, @"Local\WinClip.SingleInstance", out var createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        _application = new WinClipApplication();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _application?.Dispose();
        _application = null;

        try
        {
            _singleInstanceMutex?.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // Mutex was not owned (e.g. startup raced another instance) — nothing to release.
        }

        _singleInstanceMutex?.Dispose();
        _singleInstanceMutex = null;

        base.OnExit(e);
    }
}
