using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.App.Hardware;

// Lists apps with a normal top-level window, using the same process-name identity the focused-app source reports.
public sealed class WindowsRunningApplicationSource : IRunningApplicationSource
{
    private const int IconSize = 48;
    private readonly Dictionary<string, (string Name, string? Icon)> details = new(StringComparer.OrdinalIgnoreCase);
    private readonly object detailsLock = new();

    public Task<IReadOnlyList<RunningApplication>> GetRunningAsync(CancellationToken cancellationToken = default) =>
        Task.Run<IReadOnlyList<RunningApplication>>(() =>
        {
            var processIds = new HashSet<uint>();
            EnumWindows((window, _) =>
            {
                if (IsAppWindow(window) && GetWindowThreadProcessId(window, out var processId) != 0 && processId != Environment.ProcessId)
                    processIds.Add(processId);
                return true;
            }, 0);
            var apps = new List<RunningApplication>();
            foreach (var processId in processIds)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Describe(processId) is { } app) apps.Add(app);
            }
            return apps;
        }, cancellationToken);

    private static bool IsAppWindow(nint window)
    {
        if (!IsWindowVisible(window) || GetWindow(window, GwOwner) != 0 || GetWindowTextLengthW(window) == 0) return false;
        if ((GetWindowLongPtrW(window, GwlExStyle) & WsExToolWindow) != 0) return false;
        return DwmGetWindowAttribute(window, DwmwaCloaked, out var cloaked, sizeof(int)) != 0 || cloaked == 0;
    }

    private RunningApplication? Describe(uint processId)
    {
        string processName;
        try
        {
            using var process = Process.GetProcessById(checked((int)processId));
            processName = process.ProcessName;
        }
        catch (ArgumentException) { return null; } // Exited while listing.
        catch (InvalidOperationException) { return null; }
        // UWP windows report their shared frame host as the focused app, so a rule for it can't target one app.
        if (processName.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)) return null;
        var identity = processName + ".exe";
        var path = ImagePath(processId);
        var key = path ?? identity;
        lock (detailsLock)
        {
            if (!details.TryGetValue(key, out var known))
            {
                known = (KnownApplications.NameOf(identity, mac: false) ?? Describe(path) ?? processName, path is null ? null : Icon(path));
                details[key] = known;
            }
            return new(identity, known.Name, known.Icon);
        }
    }

    private static string? Describe(string? path)
    {
        if (path is null) return null;
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            return new[] { info.FileDescription, info.ProductName }.FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))?.Trim();
        }
        catch (FileNotFoundException) { return null; }
    }

    private static string? ImagePath(uint processId)
    {
        var process = OpenProcess(ProcessQueryLimitedInformation, false, processId);
        if (process == 0) return null;
        try
        {
            var buffer = new StringBuilder(1024);
            var length = buffer.Capacity;
            return QueryFullProcessImageNameW(process, 0, buffer, ref length) ? buffer.ToString(0, length) : null;
        }
        finally { CloseHandle(process); }
    }

    // The exe's own icon as a PNG data URL; null when the exe has none or GDI refuses it.
    private static string? Icon(string path)
    {
        if (SHDefExtractIconW(path, 0, 0, out var icon, 0, IconSize) != 0 || icon == 0) return null;
        try
        {
            if (!GetIconInfo(icon, out var info)) return null;
            try
            {
                var color = Pixels(info.Color);
                if (color is null) return null;
                if (!color.Where((_, i) => i % 4 == 3).Any(a => a != 0))
                {
                    // Icons without an alpha channel use the AND mask: white means transparent.
                    var mask = Pixels(info.Mask);
                    if (mask is null) return null;
                    for (var i = 0; i < color.Length; i += 4) color[i + 3] = mask[i] == 0 ? (byte)255 : (byte)0;
                }
                return "data:image/png;base64," + Convert.ToBase64String(Png(color, IconSize));
            }
            finally
            {
                if (info.Color != 0) DeleteObject(info.Color);
                if (info.Mask != 0) DeleteObject(info.Mask);
            }
        }
        finally { DestroyIcon(icon); }
    }

    private static byte[]? Pixels(nint bitmap)
    {
        if (bitmap == 0) return null;
        var header = new BitmapInfoHeader { Size = Marshal.SizeOf<BitmapInfoHeader>(), Width = IconSize, Height = -IconSize, Planes = 1, BitCount = 32 };
        var pixels = new byte[IconSize * IconSize * 4];
        var dc = GetDC(0);
        try { return GetDIBits(dc, bitmap, 0, IconSize, pixels, ref header, 0) == IconSize ? pixels : null; }
        finally { ReleaseDC(0, dc); }
    }

    // Minimal PNG writer for BGRA pixels: one IDAT, no filtering.
    internal static byte[] Png(byte[] bgra, int size)
    {
        var raw = new byte[size * (size * 4 + 1)];
        for (var y = 0; y < size; y++)
        {
            var row = y * (size * 4 + 1);
            for (var x = 0; x < size; x++)
            {
                var source = (y * size + x) * 4;
                var target = row + 1 + x * 4;
                raw[target] = bgra[source + 2];
                raw[target + 1] = bgra[source + 1];
                raw[target + 2] = bgra[source];
                raw[target + 3] = bgra[source + 3];
            }
        }
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true)) zlib.Write(raw);
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, size);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), size);
        header[8] = 8; header[9] = 6; // 8-bit RGBA
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", compressed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream stream, string type, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        stream.Write(number);
        var typed = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type, typed);
        data.CopyTo(typed, 4);
        stream.Write(typed);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc32(typed));
        stream.Write(number);
    }

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data) crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFFu;
    }

    private const int GwOwner = 4, GwlExStyle = -20, DwmwaCloaked = 14;
    private const long WsExToolWindow = 0x80;
    private const uint ProcessQueryLimitedInformation = 0x1000;

    private delegate bool EnumWindowsProc(nint window, nint parameter);

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        public int IsIcon;
        public int HotspotX;
        public int HotspotY;
        public nint Mask;
        public nint Color;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ClrUsed;
        public int ClrImportant;
    }

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, nint parameter);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, int command);
    [DllImport("user32.dll")] private static extern int GetWindowTextLengthW(nint window);
    [DllImport("user32.dll")] private static extern long GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint OpenProcess(uint access, bool inherit, uint processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool QueryFullProcessImageNameW(nint process, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHDefExtractIconW(string path, int index, uint flags, out nint large, nint small, uint sizes);
    [DllImport("user32.dll")] private static extern bool GetIconInfo(nint icon, out IconInfo info);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, [Out] byte[] bits, ref BitmapInfoHeader info, uint usage);
}
