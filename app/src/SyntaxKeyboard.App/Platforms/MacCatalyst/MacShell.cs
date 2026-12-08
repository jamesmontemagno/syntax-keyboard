using Foundation;
using Microsoft.Extensions.Logging;
using SyntaxKeyboard.App.Hardware;
using SyntaxKeyboard.Core;
using UIKit;

namespace SyntaxKeyboard.App;

// Keeps the app alive in the menu bar while automatic switching runs without the window, or always when the user asks.
// Closing the window disconnects its scene (Info.plist allows multiple scenes so that doesn't quit); Open asks UIKit for
// a scene again. Minimizing stays a normal Dock minimize.
internal static class MacShell
{
    private static PadController? pad;
    private static MacStatusItem? statusItem;
    private static ILogger log = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
    private static bool quitting;

    public static void Launched()
    {
        var services = IPlatformApplication.Current?.Services ?? throw new InvalidOperationException("The app has no services yet.");
        pad = services.GetRequiredService<PadController>();
        log = services.GetRequiredService<ILoggerFactory>().CreateLogger("SyntaxKeyboard.Shell");
        try { statusItem = new MacStatusItem(pad, Open, Quit, log); }
        catch (Exception ex) when (ex is PlatformNotSupportedException or EntryPointNotFoundException or DllNotFoundException)
        {
            log.LogError(ex, "The menu bar item is unavailable; closing the window will quit");
        }
    }

    public static void SceneConnected()
    {
        pad?.SetWindowVisible(true);
        statusItem?.Update();
    }

    public static void SceneDisconnected(UIScene scene)
    {
        if (pad is null || quitting) return;
        if (UIApplication.SharedApplication.ConnectedScenes.ToArray<UIScene>().Any(s => s is UIWindowScene && s != scene)) return;
        pad.SetWindowVisible(false);
        statusItem?.Update();
        if (statusItem is null || !pad.HidesToTray) Quit();
    }

    public static void Terminating()
    {
        quitting = true;
        Shutdown();
    }

    private static void Open()
    {
        if (quitting) return;
        var application = ObjC.Send(ObjC.Class("NSApplication"), ObjC.Sel("sharedApplication"));
        ObjC.SendBool(application, ObjC.Sel("activateIgnoringOtherApps:"), true);
        var existing = UIApplication.SharedApplication.ConnectedScenes.ToArray<UIScene>().OfType<UIWindowScene>().FirstOrDefault();
        var request = existing is null ? UISceneSessionActivationRequest.Create() : UISceneSessionActivationRequest.Create(existing.Session);
        UIApplication.SharedApplication.ActivateSceneSession(request, error => log.LogError("Opening the window failed: {Error}", error.LocalizedDescription));
    }

    private static void Quit()
    {
        if (quitting) return;
        quitting = true;
        Shutdown();
        ObjC.Send(ObjC.Send(ObjC.Class("NSApplication"), ObjC.Sel("sharedApplication")), ObjC.Sel("terminate:"), 0);
    }

    // Restores any lighting preview and releases the pad. HID runs on its own thread, so waiting here can't deadlock.
    private static void Shutdown()
    {
        statusItem?.Dispose();
        statusItem = null;
        var current = Interlocked.Exchange(ref pad, null);
        if (current is null) return;
        try
        {
            if (!Task.Run(async () => await current.DisposeAsync()).Wait(TimeSpan.FromSeconds(6)))
                log.LogWarning("Releasing the pad took too long at shutdown");
        }
        catch (AggregateException ex) { log.LogError(ex, "Releasing the pad at shutdown failed"); }
    }
}
