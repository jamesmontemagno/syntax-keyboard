using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.App.Hardware;

// Polled from the controller's background loop. Apple documents NSWorkspace and NSRunningApplication as safe to read
// from background threads, so this doesn't hop to the main thread (which would deadlock shutdown).
public sealed class MacForegroundApplicationSource : IForegroundApplicationSource
{
    public ForegroundApplication? GetCurrent() => ObjC.WithPool(() =>
    {
        var workspaceClass = ObjC.Class("NSWorkspace");
        if (workspaceClass == 0)
            throw new PlatformNotSupportedException("Foreground app detection is unavailable in this Mac Catalyst runtime. App switching is paused.");
        var workspace = ObjC.Send(workspaceClass, ObjC.Sel("sharedWorkspace"));
        var app = ObjC.Send(workspace, ObjC.Sel("frontmostApplication"));
        if (app == 0) return null;
        if (ObjC.GetInt(app, ObjC.Sel("processIdentifier")) == Environment.ProcessId) return new ForegroundApplication("", true);
        var identity = ObjC.String(ObjC.Send(app, ObjC.Sel("bundleIdentifier")));
        return string.IsNullOrWhiteSpace(identity) ? null : new ForegroundApplication(identity);
    });
}
