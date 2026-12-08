using System.Runtime.InteropServices;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.App.Hardware;

public sealed class MacForegroundApplicationSource : IForegroundApplicationSource
{
    public ForegroundApplication? GetCurrent()
    {
        var workspaceClass = objc_getClass("NSWorkspace");
        if (workspaceClass == 0)
            throw new PlatformNotSupportedException("Foreground app detection is unavailable in this Mac Catalyst runtime. App switching is paused.");
        var workspace = Send(workspaceClass, sel_registerName("sharedWorkspace"));
        var app = Send(workspace, sel_registerName("frontmostApplication"));
        if (app == 0) return null;
        var pid = SendInt(app, sel_registerName("processIdentifier"));
        if (pid == Environment.ProcessId) return new("", true);
        var identifier = Send(app, sel_registerName("bundleIdentifier"));
        if (identifier == 0) return null;
        var utf8 = Send(identifier, sel_registerName("UTF8String"));
        var identity = Marshal.PtrToStringUTF8(utf8);
        return string.IsNullOrWhiteSpace(identity) ? null : new(identity);
    }

    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    [DllImport(ObjC)] private static extern nint objc_getClass(string name);
    [DllImport(ObjC)] private static extern nint sel_registerName(string name);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint Send(nint receiver, nint selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern int SendInt(nint receiver, nint selector);
}
