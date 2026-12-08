using System.Runtime.InteropServices;

namespace SyntaxKeyboard.App.Hardware;

// Objective-C messaging for the AppKit and ServiceManagement classes Mac Catalyst doesn't bind
// (NSWorkspace, NSStatusBar, NSMenu, SMAppService). The classes are loaded in every Catalyst process.
internal static class ObjC
{
    private const string Lib = "/usr/lib/libobjc.A.dylib";

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect(double x, double y, double width, double height)
    {
        public double X = x, Y = y, Width = width, Height = height;
    }

    public static nint Class(string name) => objc_getClass(name);
    public static nint Sel(string name) => sel_registerName(name);

    public static string? String(nint nsString) =>
        nsString == 0 ? null : Marshal.PtrToStringUTF8(Send(nsString, Sel("UTF8String")));

    // Background threads have no autorelease pool of their own, so wrap native work that returns autoreleased objects.
    public static T WithPool<T>(Func<T> work)
    {
        var pool = objc_autoreleasePoolPush();
        try { return work(); }
        finally { objc_autoreleasePoolPop(pool); }
    }

    [DllImport(Lib)] private static extern nint objc_getClass(string name);
    [DllImport(Lib)] private static extern nint sel_registerName(string name);
    [DllImport(Lib)] private static extern nint objc_autoreleasePoolPush();
    [DllImport(Lib)] private static extern void objc_autoreleasePoolPop(nint pool);

    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern nint Send(nint receiver, nint selector);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern nint Send(nint receiver, nint selector, nint arg);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern nint Send(nint receiver, nint selector, nint arg1, nint arg2);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern nint Send(nint receiver, nint selector, nint arg1, nint arg2, nint arg3);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern nint Send(nint receiver, nint selector, double arg);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern nint Send(nint receiver, nint selector, ref Rect rect, nint context, nint hints);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern void SendBool(nint receiver, nint selector, [MarshalAs(UnmanagedType.I1)] bool arg);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern void SendLong(nint receiver, nint selector, long arg);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern long GetLong(nint receiver, nint selector);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern int GetInt(nint receiver, nint selector);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)] public static extern bool TrySend(nint receiver, nint selector, out nint error);
}
