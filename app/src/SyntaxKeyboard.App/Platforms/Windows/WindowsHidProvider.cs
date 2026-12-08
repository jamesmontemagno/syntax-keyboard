using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.App.Hardware;

public sealed class WindowsHidProvider : IHidProvider
{
    private sealed record Collection(string Path, ushort Vendor, ushort Product, ushort Page, ushort FeatureLength, ushort InputLength);

    public Task<IReadOnlyList<HidDeviceInfo>> DiscoverAsync() => Task.Run<IReadOnlyList<HidDeviceInfo>>(() =>
        Enumerate().Where(c => c.Page == 0xff01 && c.FeatureLength >= 41)
            .OrderBy(c => c.Product == 0x4100 ? 0 : 1)
            .Select(c => new HidDeviceInfo(c.Path, "Syntax W909", c.Vendor, c.Product)).ToArray());

    public Task<IHidTransport> OpenAsync(HidDeviceInfo device) => Task.Run<IHidTransport>(() =>
    {
        var collections = Enumerate();
        var config = collections.SingleOrDefault(c => c.Path == device.Id && c.Page == 0xff01)
            ?? throw new IOException("The keyboard was unplugged. Scan again.");
        var input = collections.FirstOrDefault(c => c.Page == 0xff00 && PhysicalId(c.Path) == PhysicalId(config.Path));
        return new WindowsTransport(device, config, input);
    });

    private static string PhysicalId(string path)
    {
        var parts = path.Split('#');
        if (parts.Length < 3) throw new IOException("Unexpected HID device path.");
        return Regex.Replace(parts[1], "&col[0-9a-f]+", "", RegexOptions.IgnoreCase) + "#" +
            parts[2][..parts[2].LastIndexOf('&')];
    }

    private static List<Collection> Enumerate()
    {
        Native.HidD_GetHidGuid(out var guid);
        var set = Native.SetupDiGetClassDevs(ref guid, null, 0, 0x12);
        if (set == -1) throw Error("Enumerating HID devices");
        var result = new List<Collection>();
        try
        {
            for (uint index = 0; ; index++)
            {
                var entry = new Native.InterfaceData { Size = Marshal.SizeOf<Native.InterfaceData>() };
                if (!Native.SetupDiEnumDeviceInterfaces(set, 0, ref guid, index, ref entry))
                {
                    if (Marshal.GetLastWin32Error() == 259) break;
                    throw Error("Enumerating HID interfaces");
                }
                Native.SetupDiGetDeviceInterfaceDetail(set, ref entry, 0, 0, out var length, 0);
                var detail = Marshal.AllocHGlobal((int)length);
                try
                {
                    Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                    if (!Native.SetupDiGetDeviceInterfaceDetail(set, ref entry, detail, length, out _, 0))
                        throw Error("Reading a HID interface");
                    var path = Marshal.PtrToStringUni(detail + 4)!;
                    if (!Regex.IsMatch(path, @"vid_(b6a4|36a4)&pid_410[01]", RegexOptions.IgnoreCase)) continue;
                    using var handle = Native.CreateFile(path, 0, 3, 0, 3, 0, 0);
                    if (handle.IsInvalid) throw Error("Inspecting the keyboard (close other configurators)");
                    var attributes = new Native.Attributes { Size = Marshal.SizeOf<Native.Attributes>() };
                    if (!Native.HidD_GetAttributes(handle, ref attributes)) throw Error("Reading device identity");
                    if (!Native.HidD_GetPreparsedData(handle, out var parsed)) throw Error("Reading HID descriptors");
                    try
                    {
                        var caps = new ushort[32];
                        if (Native.HidP_GetCaps(parsed, caps) != 0x110000) throw new IOException("Cannot decode keyboard HID capabilities.");
                        result.Add(new(path, attributes.Vendor, attributes.Product, caps[1], caps[4], caps[2]));
                    }
                    finally { Native.HidD_FreePreparsedData(parsed); }
                }
                finally { Marshal.FreeHGlobal(detail); }
            }
        }
        finally { Native.SetupDiDestroyDeviceInfoList(set); }
        return result;
    }

    private static IOException Error(string operation) => new($"{operation}: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");

    private sealed class WindowsTransport : IHidTransport
    {
        private readonly SafeFileHandle feature;
        private readonly ushort featureLength;
        private readonly FileStream? input;
        private readonly CancellationTokenSource stop = new();
        private readonly Task? reader;
        private int disposed;
        public HidDeviceInfo Device { get; }
        public event Action<int[]>? KeysChanged;

        public WindowsTransport(HidDeviceInfo device, Collection config, Collection? inputCollection)
        {
            Device = device;
            featureLength = config.FeatureLength;
            feature = Native.CreateFile(config.Path, 0xc0000000, 3, 0, 3, 0, 0);
            if (feature.IsInvalid) { feature.Dispose(); throw Error("Opening the keyboard (close other configurators)"); }
            try
            {
                if (inputCollection is not null)
                {
                    var handle = Native.CreateFile(inputCollection.Path, 0x80000000, 3, 0, 3, 0x40000000, 0);
                    if (handle.IsInvalid) { handle.Dispose(); throw Error("Opening vendor key-state reports"); }
                    input = new FileStream(handle, FileAccess.Read, inputCollection.InputLength, true);
                    reader = ReadKeysAsync(inputCollection.InputLength);
                }
            }
            catch { feature.Dispose(); throw; }
        }

        public Task SendFeatureAsync(byte[] payload, CancellationToken ct) => Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            if (payload.Length != 40) throw new ArgumentException("Expected 40 payload bytes.");
            var report = new byte[featureLength];
            report[0] = 6;
            payload.CopyTo(report, 1);
            if (!Native.HidD_SetFeature(feature, report, report.Length)) throw Error("Sending a keyboard feature report");
        });

        public Task<byte[]> GetFeatureAsync(CancellationToken ct) => Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            var report = new byte[featureLength];
            report[0] = 6;
            if (!Native.HidD_GetFeature(feature, report, report.Length)) throw Error("Reading a keyboard feature report");
            return report[..41];
        });

        private async Task ReadKeysAsync(int length)
        {
            var report = new byte[length];
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    var count = await input!.ReadAsync(report, stop.Token);
                    if (count == 0) throw new IOException("Keyboard disconnected.");
                    if (report[0] == 5) KeysChanged?.Invoke(W909Protocol.DecodeKeys(report.AsSpan(1, count - 1)));
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (IOException) { KeysChanged?.Invoke([-1]); }
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            await stop.CancelAsync();
            try { if (reader is not null) await reader; }
            finally { input?.Dispose(); feature.Dispose(); stop.Dispose(); }
        }
    }

    private static class Native
    {
        [StructLayout(LayoutKind.Sequential)] internal struct InterfaceData { public int Size; public Guid Guid; public uint Flags; public nuint Reserved; }
        [StructLayout(LayoutKind.Sequential)] internal struct Attributes { public int Size; public ushort Vendor; public ushort Product; public ushort Version; }
        [DllImport("hid.dll")] internal static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetupDiGetClassDevsW")] internal static extern nint SetupDiGetClassDevs(ref Guid guid, string? enumerator, nint parent, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool SetupDiEnumDeviceInterfaces(nint set, nint device, ref Guid guid, uint index, ref InterfaceData data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetupDiGetDeviceInterfaceDetailW")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool SetupDiGetDeviceInterfaceDetail(nint set, ref InterfaceData data, nint detail, uint size, out uint required, nint device);
        [DllImport("setupapi.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool SetupDiDestroyDeviceInfoList(nint set);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")] internal static extern SafeFileHandle CreateFile(string path, uint access, uint share, nint security, uint creation, uint flags, nint template);
        [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] internal static extern bool HidD_GetAttributes(SafeFileHandle handle, ref Attributes attributes);
        [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] internal static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out nint parsed);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] internal static extern bool HidD_FreePreparsedData(nint parsed);
        [DllImport("hid.dll")] internal static extern int HidP_GetCaps(nint parsed, [Out] ushort[] caps);
        [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] internal static extern bool HidD_SetFeature(SafeFileHandle handle, byte[] report, int length);
        [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] internal static extern bool HidD_GetFeature(SafeFileHandle handle, [In, Out] byte[] report, int length);
    }
}
