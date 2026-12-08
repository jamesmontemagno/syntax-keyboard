param(
    [Parameter(Mandatory)][int]$ProcessId,
    [Parameter(Mandatory)][ValidateSet('Resize', 'Capture')][string]$Action,
    [int]$Width = 1920,
    [int]$Height = 1080,
    [string]$Path
)
$ErrorActionPreference = 'Stop'

Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class NativeWindowCapture
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT rect, int size);

    public static void DpiAware() { SetProcessDpiAwarenessContext(new IntPtr(-4)); }

    static RECT Frame(IntPtr hwnd)
    {
        RECT frame;
        if (DwmGetWindowAttribute(hwnd, 9, out frame, Marshal.SizeOf(typeof(RECT))) != 0) GetWindowRect(hwnd, out frame);
        return frame;
    }

    // Sizes the visible frame (excluding invisible resize borders) in physical pixels.
    public static void Resize(IntPtr hwnd, int width, int height)
    {
        ShowWindow(hwnd, 9);
        RECT outer, frame;
        GetWindowRect(hwnd, out outer);
        frame = Frame(hwnd);
        int extraW = (outer.Right - outer.Left) - (frame.Right - frame.Left);
        int extraH = (outer.Bottom - outer.Top) - (frame.Bottom - frame.Top);
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, width + extraW, height + extraH, 0x0004 | 0x0040);
    }

    public static string Capture(IntPtr hwnd, string path)
    {
        RECT outer, frame;
        GetWindowRect(hwnd, out outer);
        frame = Frame(hwnd);
        using (var full = new Bitmap(outer.Right - outer.Left, outer.Bottom - outer.Top, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(full))
            {
                IntPtr hdc = g.GetHdc();
                bool ok = PrintWindow(hwnd, hdc, 2);
                g.ReleaseHdc(hdc);
                if (!ok) throw new InvalidOperationException("PrintWindow failed.");
            }
            var crop = new Rectangle(frame.Left - outer.Left, frame.Top - outer.Top, frame.Right - frame.Left, frame.Bottom - frame.Top);
            using (var visible = full.Clone(crop, PixelFormat.Format24bppRgb)) visible.Save(path, ImageFormat.Png);
            return crop.Width + "x" + crop.Height;
        }
    }
}
'@

[NativeWindowCapture]::DpiAware()
$process = Get-Process -Id $ProcessId
$handle = $process.MainWindowHandle
if ($handle -eq [IntPtr]::Zero) { throw "Process $ProcessId has no main window." }
if ($Action -eq 'Resize') {
    [NativeWindowCapture]::Resize($handle, $Width, $Height)
} else {
    if (-not $Path) { throw 'Capture requires -Path.' }
    [NativeWindowCapture]::Capture($handle, $Path)
}
