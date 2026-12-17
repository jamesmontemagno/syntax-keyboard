using System.Runtime.InteropServices;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.App.Hardware;

public sealed class MacHidProvider : IHidProvider
{
    public Task<IReadOnlyList<HidDeviceInfo>> DiscoverAsync() => Task.Run<IReadOnlyList<HidDeviceInfo>>(() =>
    {
        var result = new List<HidDeviceInfo>();
        Visit((device, vendor, product) =>
        {
            if (Number(device, "MaxFeatureReportSize") < 41) return;
            result.Add(new(Identity(device), AppBranding.PadName, vendor, product));
        });
        return result.DistinctBy(d => d.Id).OrderBy(d => d.IsReadOnly).ToArray();
    });

    public async Task<IHidTransport> OpenAsync(HidDeviceInfo device)
    {
        var selected = await Task.Run(() =>
        {
            nint selected = 0;
            Visit((candidate, vendor, product) =>
            {
                if (selected == 0 && Identity(candidate) == device.Id && Number(candidate, "MaxFeatureReportSize") >= 41)
                    selected = Native.CFRetain(candidate);
            });
            return selected != 0 ? selected : throw new IOException("The keyboard was unplugged. Scan again.");
        });
        MacTransport? transport = null;
        try
        {
            Check(Native.IOHIDDeviceOpen(selected, 0), "Opening the keyboard");
            transport = new MacTransport(device, selected);
            await transport.StartAsync();
            return transport;
        }
        catch
        {
            if (transport is not null) await transport.DisposeAsync();
            else Native.CFRelease(selected);
            throw;
        }
    }

    private static void Visit(Action<nint, ushort, ushort> visitor)
    {
        foreach (var vendor in new ushort[] { 0xb6a4, 0x36a4 })
        {
            var manager = Native.IOHIDManagerCreate(0, 0);
            if (manager == 0) throw new IOException("Cannot create the macOS HID manager.");
            var key = Native.CFStringCreateWithCString(0, "VendorID", 0x08000100);
            var value = (int)vendor;
            var number = Native.CFNumberCreate(0, 9, ref value);
            var keys = new[] { key };
            var values = new[] { number };
            var match = Native.CFDictionaryCreate(0, keys, values, 1, Native.DictionaryKeys, Native.DictionaryValues);
            try
            {
                Native.IOHIDManagerSetDeviceMatching(manager, match);
                var devices = Native.IOHIDManagerCopyDevices(manager);
                if (devices == 0) continue;
                try
                {
                    var entries = new nint[(int)Native.CFSetGetCount(devices)];
                    Native.CFSetGetValues(devices, entries);
                    foreach (var candidate in entries)
                    {
                        var product = Number(candidate, "ProductID");
                        if (product is 0x4100 or 0x4101) visitor(candidate, vendor, (ushort)product);
                    }
                }
                finally { Native.CFRelease(devices); }
            }
            finally
            {
                Native.CFRelease(match);
                Native.CFRelease(number);
                Native.CFRelease(key);
                Native.CFRelease(manager);
            }
        }
    }

    private static int Number(nint device, string name)
    {
        var key = Native.CFStringCreateWithCString(0, name, 0x08000100);
        try
        {
            var property = Native.IOHIDDeviceGetProperty(device, key);
            if (property == 0) return 0; // Optional descriptor property, not a protocol value.
            if (!Native.CFNumberGetValue(property, 9, out var value)) throw new IOException($"Invalid HID descriptor property: {name}.");
            return value;
        }
        finally { Native.CFRelease(key); }
    }

    private static string Identity(nint device)
    {
        Check(Native.IORegistryEntryGetRegistryEntryID(Native.IOHIDDeviceGetService(device), out var id), "Reading HID identity");
        return id.ToString();
    }

    private static void Check(int result, string operation)
    {
        if (result != 0) throw new IOException($"{operation} failed (IOKit 0x{result:x8}). Check USB/Input Monitoring permissions, reconnect the cable, and close other configurators.");
    }

    private sealed class MacTransport(HidDeviceInfo info, nint device) : IHidTransport
    {
        private readonly CancellationTokenSource stop = new();
        private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private static readonly Native.ReportCallback Callback = OnReport;
        private static readonly Native.RemovalCallback Removed = OnRemoval;
        private Task? reader;
        private int disposed, lost;
        public HidDeviceInfo Device => info;
        public event Action<int[]>? KeysChanged;

        public async Task StartAsync()
        {
            reader = Task.Factory.StartNew(ReadLoop, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            await await Task.WhenAny(ready.Task, reader);
        }

        private void ReadLoop()
        {
            var buffer = Marshal.AllocHGlobal(256);
            var context = GCHandle.Alloc(this);
            var loop = Native.CFRunLoopGetCurrent();
            var mode = Native.DefaultMode;
            try
            {
                Native.IOHIDDeviceRegisterInputReportCallback(device, buffer, 256, Callback, GCHandle.ToIntPtr(context));
                Native.IOHIDDeviceRegisterRemovalCallback(device, Removed, GCHandle.ToIntPtr(context));
                Native.IOHIDDeviceScheduleWithRunLoop(device, loop, mode);
                ready.TrySetResult();
                while (!stop.IsCancellationRequested) Native.CFRunLoopRunInMode(mode, 0.1, false);
            }
            catch (Exception ex) { ready.TrySetException(ex); throw; }
            finally
            {
                Native.IOHIDDeviceUnscheduleFromRunLoop(device, loop, mode);
                Native.IOHIDDeviceRegisterInputReportCallback(device, buffer, 256, null, 0);
                Native.IOHIDDeviceRegisterRemovalCallback(device, null, 0);
                context.Free();
                Marshal.FreeHGlobal(buffer);
            }
        }

#if MACCATALYST
        [ObjCRuntime.MonoPInvokeCallback(typeof(Native.RemovalCallback))]
#endif
        private static void OnRemoval(nint context, int result, nint sender) =>
            ((MacTransport)GCHandle.FromIntPtr(context).Target!).SignalDeviceLost();

        private void SignalDeviceLost()
        {
            if (Interlocked.Exchange(ref lost, 1) == 0) KeysChanged?.Invoke([-1]);
        }

#if MACCATALYST
        [ObjCRuntime.MonoPInvokeCallback(typeof(Native.ReportCallback))]
#endif
        private static void OnReport(nint context, int result, nint sender, int type, uint reportId, nint report, nint length)
        {
            var owner = (MacTransport)GCHandle.FromIntPtr(context).Target!;
            if (result != 0) { owner.SignalDeviceLost(); return; }
            if (reportId != 5 || length <= 0 || length > 256) return;
            var bytes = new byte[(int)length];
            Marshal.Copy(report, bytes, 0, bytes.Length);
            var offset = bytes.Length == 25 && bytes[0] == 5 ? 1 : 0;
            owner.KeysChanged?.Invoke(W909Protocol.DecodeKeys(bytes.AsSpan(offset)));
        }

        public Task SendFeatureAsync(byte[] payload, CancellationToken ct) => Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            if (payload.Length != 40) throw new ArgumentException("Expected 40 payload bytes.");
            // Matches the repository's verified macOS IOHID probe.
            Check(Native.IOHIDDeviceSetReport(device, 2, 6, [6, .. payload], 41), "Sending a feature report");
        });

        public Task<byte[]> GetFeatureAsync(CancellationToken ct) => Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            var report = new byte[41];
            report[0] = 6;
            nint length = report.Length;
            Check(Native.IOHIDDeviceGetReport(device, 2, 6, report, ref length), "Reading a feature report");
            if (length is < 40 or > 41) throw new IOException("Truncated macOS feature report.");
            return report[..(int)length];
        });

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            await stop.CancelAsync();
            try { if (reader is not null) await reader; }
            finally
            {
                Native.IOHIDDeviceClose(device, 0);
                Native.CFRelease(device);
                stop.Dispose();
            }
        }
    }

    private static class Native
    {
        private const string IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit";
        private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        private static readonly nint Cf = NativeLibrary.Load(CoreFoundation);
        internal static nint DictionaryKeys => NativeLibrary.GetExport(Cf, "kCFTypeDictionaryKeyCallBacks");
        internal static nint DictionaryValues => NativeLibrary.GetExport(Cf, "kCFTypeDictionaryValueCallBacks");
        internal static nint DefaultMode => Marshal.ReadIntPtr(NativeLibrary.GetExport(Cf, "kCFRunLoopDefaultMode"));
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void RemovalCallback(nint context, int result, nint sender);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void ReportCallback(nint context, int result, nint sender, int type, uint reportId, nint report, nint length);
        [DllImport(IOKit)] internal static extern nint IOHIDManagerCreate(nint allocator, uint options);
        [DllImport(IOKit)] internal static extern void IOHIDManagerSetDeviceMatching(nint manager, nint matching);
        [DllImport(IOKit)] internal static extern nint IOHIDManagerCopyDevices(nint manager);
        [DllImport(IOKit)] internal static extern nint IOHIDDeviceGetProperty(nint device, nint key);
        [DllImport(IOKit)] internal static extern uint IOHIDDeviceGetService(nint device);
        [DllImport(IOKit)] internal static extern int IORegistryEntryGetRegistryEntryID(uint service, out ulong id);
        [DllImport(IOKit)] internal static extern int IOHIDDeviceOpen(nint device, uint options);
        [DllImport(IOKit)] internal static extern int IOHIDDeviceClose(nint device, uint options);
        [DllImport(IOKit)] internal static extern int IOHIDDeviceSetReport(nint device, int type, nint id, byte[] report, nint length);
        [DllImport(IOKit)] internal static extern int IOHIDDeviceGetReport(nint device, int type, nint id, [In, Out] byte[] report, ref nint length);
        [DllImport(IOKit)] internal static extern void IOHIDDeviceRegisterInputReportCallback(nint device, nint report, nint length, ReportCallback? callback, nint context);
        [DllImport(IOKit)] internal static extern void IOHIDDeviceRegisterRemovalCallback(nint device, RemovalCallback? callback, nint context);
        [DllImport(IOKit)] internal static extern void IOHIDDeviceScheduleWithRunLoop(nint device, nint loop, nint mode);
        [DllImport(IOKit)] internal static extern void IOHIDDeviceUnscheduleFromRunLoop(nint device, nint loop, nint mode);
        [DllImport(CoreFoundation)] internal static extern nint CFRetain(nint value);
        [DllImport(CoreFoundation)] internal static extern void CFRelease(nint value);
        [DllImport(CoreFoundation)] internal static extern nint CFStringCreateWithCString(nint allocator, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, uint encoding);
        // CFNumberType is backed by CFIndex, which is pointer-sized.
        [DllImport(CoreFoundation)] internal static extern nint CFNumberCreate(nint allocator, nint type, ref int value);
        [DllImport(CoreFoundation)] [return: MarshalAs(UnmanagedType.U1)] internal static extern bool CFNumberGetValue(nint number, nint type, out int value);
        [DllImport(CoreFoundation)] internal static extern nint CFDictionaryCreate(nint allocator, nint[] keys, nint[] values, nint count, nint keyCallbacks, nint valueCallbacks);
        [DllImport(CoreFoundation)] internal static extern nint CFSetGetCount(nint set);
        [DllImport(CoreFoundation)] internal static extern void CFSetGetValues(nint set, [Out] nint[] values);
        [DllImport(CoreFoundation)] internal static extern nint CFRunLoopGetCurrent();
        [DllImport(CoreFoundation)] internal static extern int CFRunLoopRunInMode(nint mode, double seconds, [MarshalAs(UnmanagedType.U1)] bool returnAfterSource);
    }
}
