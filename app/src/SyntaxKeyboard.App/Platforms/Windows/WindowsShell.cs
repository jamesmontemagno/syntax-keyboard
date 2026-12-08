using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.App.WinUI;

// Keeps the app alive in the notification area while automatic switching runs without the window, or always when the
// user turns on "always hide to the tray".
internal static class WindowsShell
{
    public static bool StartInBackground { get; set; }
    private static PadController? pad;
    private static Microsoft.UI.Xaml.Window? window;
    private static DispatcherQueue? dispatcher;
    private static WindowsTrayIcon? tray;
    private static ILogger log = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
    private static bool quitting, toldAboutTray, showRequested;

    public static void Attach(Microsoft.UI.Xaml.Window created)
    {
        if (window is not null) return;
        window = created;
        dispatcher = created.DispatcherQueue;
        var services = IPlatformApplication.Current?.Services ?? throw new InvalidOperationException("The app has no services yet.");
        pad = services.GetRequiredService<PadController>();
        log = services.GetRequiredService<ILoggerFactory>().CreateLogger("SyntaxKeyboard.Shell");
        created.AppWindow.Closing += OnClosing;
        created.AppWindow.Changed += OnWindowChanged;
        pad.Notice += OnNotice;
        try { tray = new WindowsTrayIcon(pad, Open, Quit, log); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            log.LogError(ex, "The tray icon is unavailable; closing the window will quit");
        }
        if (showRequested) Open();
        // MAUI activates the window right after this; keep a login start invisible until Launched hides it.
        else if (StartInBackground && tray is not null) Cloak(true);
    }

    // Launched at login: stay in the tray if the app hides there (switching in the background or "always hide"),
    // otherwise open normally.
    public static async void Launched()
    {
        if (!StartInBackground || window is null || pad is null || tray is null) return;
        Hide(announce: false);
        Cloak(false);
        try { await pad.InitializeAsync(); }
        catch (Exception ex) { log.LogError(ex, "Loading settings at login failed"); }
        if (!pad.HidesToTray) Open();
    }

    // Another launch was redirected here (Start menu, taskbar, second double-click): show the existing window.
    public static void ShowFromAnotherInstance()
    {
        var queue = dispatcher;
        if (queue is null) { showRequested = true; return; }
        queue.TryEnqueue(Open);
    }

    private static void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!quitting && tray is not null && pad is { HidesToTray: true })
        {
            args.Cancel = true;
            Hide(announce: true);
            return;
        }
        quitting = true;
        Shutdown();
    }

    // "Always hide to the tray": minimizing hides the window too, so it leaves the taskbar.
    private static void OnWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (quitting || tray is null || pad is not { Preferences.AlwaysHideToTray: true, WindowVisible: true }) return;
        if (sender.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized }) return;
        dispatcher?.TryEnqueue(() =>
        {
            if (!quitting && pad is { WindowVisible: true } && sender.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized })
                Hide(announce: true);
        });
    }

    private static void Hide(bool announce)
    {
        window!.AppWindow.Hide();
        pad!.SetWindowVisible(false);
        tray?.Update();
        if (announce && !toldAboutTray)
        {
            toldAboutTray = true;
            tray?.ShowBalloon("Syntax Keyboard is still running", pad.KeepsRunningInBackground
                ? "Automatic switching keeps working. Use the tray icon to open the app or quit."
                : "Use the tray icon to open the app or quit.", warning: false);
        }
    }

    private static void Open()
    {
        if (quitting || window is null || pad is null) return;
        var appWindow = window.AppWindow;
        if (appWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter) presenter.Restore();
        Cloak(false);
        appWindow.Show();
        window.Activate();
        SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(window));
        pad.SetWindowVisible(true);
        tray?.Update();
    }

    private static void Quit()
    {
        if (quitting) return;
        quitting = true;
        Shutdown();
        Microsoft.Maui.Controls.Application.Current?.Quit();
    }

    // Restores any lighting preview and releases the pad before the process exits.
    private static void Shutdown()
    {
        tray?.Dispose();
        tray = null;
        var current = Interlocked.Exchange(ref pad, null);
        if (current is null) return;
        current.Notice -= OnNotice;
        try
        {
            if (!Task.Run(async () => await current.DisposeAsync()).Wait(TimeSpan.FromSeconds(6)))
                log.LogWarning("Releasing the pad took too long at shutdown");
        }
        catch (AggregateException ex) { log.LogError(ex, "Releasing the pad at shutdown failed"); }
    }

    private static void OnNotice(string text, bool error)
    {
        if (!error || pad is null || pad.WindowVisible) return;
        dispatcher?.TryEnqueue(() => tray?.ShowBalloon("Syntax Keyboard", text, warning: true));
    }

    private static void Cloak(bool cloaked)
    {
        if (window is null) return;
        var value = cloaked ? 1 : 0;
        _ = DwmSetWindowAttribute(WinRT.Interop.WindowNative.GetWindowHandle(window), DwmwaCloak, ref value, sizeof(int));
    }

    private const int DwmwaCloak = 13;
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
}
