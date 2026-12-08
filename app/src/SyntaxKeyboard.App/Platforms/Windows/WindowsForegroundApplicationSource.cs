using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.App.Hardware;

public sealed class WindowsForegroundApplicationSource : IForegroundApplicationSource
{
    public ForegroundApplication? GetCurrent()
    {
        var window = GetForegroundWindow();
        if (window == 0) return null;
        if (GetWindowThreadProcessId(window, out var processId) == 0) return null;
        if (processId == Environment.ProcessId) return new("", true);
        try
        {
            using var process = Process.GetProcessById(checked((int)processId));
            return new(process.ProcessName + ".exe");
        }
        catch (ArgumentException) { return null; } // The foreground process exited between queries.
        catch (Win32Exception ex) when (ex.NativeErrorCode == 5) { return null; } // Protected system windows have no usable identity.
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
}
