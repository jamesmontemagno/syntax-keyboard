using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.App.WinUI;

// Notification-area icon shown while the app hides there (switching in the background or "always hide"). Create and use it on the UI thread.
internal sealed class WindowsTrayIcon : IDisposable
{
    private const uint CallbackMessage = 0x8001; // WM_APP + 1
    private const int CmdOpen = 1, CmdQuit = 2, CmdPause = 3, CmdResume = 4, CmdSlot = 10;
    private static readonly string[] IconNames = ["slot1", "slot2", "slot1-paused", "slot2-paused", "offline"];
    private readonly PadController pad;
    private readonly Action open, quit;
    private readonly ILogger log;
    private readonly DispatcherQueue dispatcher;
    private readonly WindowProcedure procedure;
    private readonly string className = $"SyntaxKeyboardTray{Environment.ProcessId}";
    private readonly nint instance, window;
    private readonly uint taskbarCreated;
    private readonly Dictionary<string, nint> icons = [];
    private bool added, disposed;
    private string? shownIcon, shownTip;
    private int updateQueued;

    public WindowsTrayIcon(PadController pad, Action open, Action quit, ILogger log)
    {
        this.pad = pad; this.open = open; this.quit = quit; this.log = log;
        dispatcher = DispatcherQueue.GetForCurrentThread() ?? throw new InvalidOperationException("Create the tray icon on the UI thread.");
        procedure = OnMessage;
        instance = GetModuleHandleW(null);
        var windowClass = new WindowClass
        {
            Size = Marshal.SizeOf<WindowClass>(),
            Procedure = Marshal.GetFunctionPointerForDelegate(procedure),
            Instance = instance,
            ClassName = className
        };
        if (RegisterClassExW(ref windowClass) == 0) throw new Win32Exception();
        // A hidden top-level window (not message-only) so Explorer's TaskbarCreated broadcast reaches it.
        window = CreateWindowExW(0, className, "Syntax Keyboard", 0, 0, 0, 0, 0, 0, 0, instance, 0);
        if (window == 0) throw new Win32Exception();
        taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
        var size = GetSystemMetricsForDpi(SmCxSmIcon, GetDpiForSystem());
        foreach (var name in IconNames) icons[name] = LoadIcon(name, size);
        try { SetPreferredAppMode(AppModeAllowDark); FlushMenuThemes(); }
        catch (EntryPointNotFoundException) { } // Older Windows: the menu stays light.
        pad.Changed += QueueUpdate;
        Update();
    }

    public void Update()
    {
        if (disposed) return;
        if (!pad.HidesToTray && pad.WindowVisible)
        {
            Remove();
            return;
        }
        var icon = pad.Session is null ? "offline" : $"slot{(pad.ActiveSlot ?? 0) + 1}{(pad.Pause == SwitchingPause.None ? "" : "-paused")}";
        var tip = Limit($"Syntax Keyboard\n{pad.SlotLabel}\n{pad.AutomationLabel}", 127);
        if (added && icon == shownIcon && tip == shownTip) return;
        var data = Data(NifMessage | NifIcon | NifTip | NifShowTip);
        data.Icon = icons[icon];
        data.Tip = tip;
        if (!added)
        {
            // Fails while Explorer is still starting at login; TaskbarCreated retries.
            if (!Shell_NotifyIconW(NimAdd, ref data)) return;
            data.TimeoutOrVersion = NotifyIconVersion4;
            Shell_NotifyIconW(NimSetVersion, ref data);
            added = true;
        }
        else if (!Shell_NotifyIconW(NimModify, ref data)) return;
        shownIcon = icon;
        shownTip = tip;
    }

    public void ShowBalloon(string title, string text, bool warning)
    {
        if (disposed || !added) return;
        var data = Data(NifInfo);
        data.InfoTitle = Limit(title, 63);
        data.Info = Limit(text, 255);
        data.InfoFlags = (warning ? NiifWarning : NiifInfo) | NiifRespectQuietTime;
        Shell_NotifyIconW(NimModify, ref data);
    }

    private void QueueUpdate()
    {
        if (Interlocked.Exchange(ref updateQueued, 1) != 0) return;
        if (!dispatcher.TryEnqueue(() => { Volatile.Write(ref updateQueued, 0); Update(); })) Volatile.Write(ref updateQueued, 0);
    }

    private nint OnMessage(nint hwnd, uint message, nint wParam, nint lParam)
    {
        try
        {
            if (message == taskbarCreated)
            {
                added = false;
                shownIcon = shownTip = null;
                Update();
                return 0;
            }
            if (message == CallbackMessage)
            {
                switch ((uint)(lParam & 0xFFFF))
                {
                    case NinSelect or NinKeySelect: open(); break;
                    case WmContextMenu: ShowMenu((short)(wParam & 0xFFFF), (short)((wParam >> 16) & 0xFFFF)); break;
                }
                return 0;
            }
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Handling a tray icon message failed");
            return 0;
        }
        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    private void ShowMenu(int x, int y)
    {
        var menu = CreatePopupMenu();
        try
        {
            AppendMenuW(menu, MfString | MfGrayed, 0, pad.SlotLabel);
            AppendMenuW(menu, MfString | MfGrayed, 0, pad.AutomationLabel);
            AppendMenuW(menu, MfSeparator, 0, null);
            if (pad.SwitchingReady && pad.Switching.Enabled)
            {
                var paused = pad.Pause != SwitchingPause.None;
                AppendMenuW(menu, MfString, paused ? CmdResume : CmdPause, paused ? "Resume automatic switching" : "Pause automatic switching");
            }
            var canSwitch = pad.CanWrite && !pad.HasDraft;
            for (var slot = 0; slot < 2; slot++)
            {
                var flags = MfString | (pad.ActiveSlot == slot ? MfChecked : 0) | (canSwitch ? 0 : MfGrayed);
                AppendMenuW(menu, flags, CmdSlot + slot, $"Use onboard slot {slot + 1}");
            }
            AppendMenuW(menu, MfSeparator, 0, null);
            AppendMenuW(menu, MfString, CmdOpen, "Open Syntax Keyboard");
            AppendMenuW(menu, MfString, CmdQuit, "Quit");
            SetMenuDefaultItem(menu, CmdOpen, 0);
            // The menu only dismisses on outside clicks when our window is foreground.
            SetForegroundWindow(window);
            var align = GetSystemMetrics(SmMenuDropAlignment) != 0 ? TpmRightAlign : TpmLeftAlign;
            var command = TrackPopupMenuEx(menu, TpmReturnCmd | TpmNoNotify | TpmRightButton | TpmBottomAlign | align, x, y, window, 0);
            PostMessageW(window, WmNull, 0, 0);
            Run(command);
        }
        finally { DestroyMenu(menu); }
    }

    private void Run(int command)
    {
        switch (command)
        {
            case CmdOpen: open(); break;
            case CmdQuit: quit(); break;
            case CmdPause: pad.PauseSwitching(); break;
            case CmdResume: pad.ResumeSwitching(); break;
            case CmdSlot or CmdSlot + 1: _ = SwitchAsync((byte)(command - CmdSlot)); break;
        }
    }

    private async Task SwitchAsync(byte slot)
    {
        try { await pad.SwitchSlotAsync(slot); }
        catch (Exception ex) { log.LogError(ex, "Switching slots from the tray failed"); }
    }

    private void Remove()
    {
        if (!added) return;
        var data = Data(0);
        Shell_NotifyIconW(NimDelete, ref data);
        added = false;
        shownIcon = shownTip = null;
    }

    private NotifyIconData Data(uint flags) => new()
    {
        Size = Marshal.SizeOf<NotifyIconData>(),
        Window = window,
        Id = 1,
        Flags = flags,
        CallbackMessage = CallbackMessage,
        Tip = "",
        Info = "",
        InfoTitle = ""
    };

    private static string Limit(string text, int length) => text.Length <= length ? text : text[..(length - 1)] + "…";

    // Picks the smallest frame at least as large as the tray needs from the embedded multi-size .ico.
    private static nint LoadIcon(string name, int size)
    {
        using var stream = typeof(WindowsTrayIcon).Assembly.GetManifestResourceStream($"tray.{name}.ico")
            ?? throw new InvalidOperationException($"Tray icon {name} is missing from the app.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        var bytes = memory.ToArray();
        var count = BitConverter.ToUInt16(bytes, 4);
        var frames = Enumerable.Range(0, count).Select(i => 6 + i * 16)
            .Select(entry => (Width: bytes[entry] == 0 ? 256 : bytes[entry], Length: BitConverter.ToInt32(bytes, entry + 8), Offset: BitConverter.ToInt32(bytes, entry + 12)))
            .OrderBy(f => f.Width).ToList();
        var frame = frames.FirstOrDefault(f => f.Width >= size, frames[^1]);
        var image = bytes.AsSpan(frame.Offset, frame.Length).ToArray();
        var icon = CreateIconFromResourceEx(image, (uint)image.Length, true, 0x00030000, size, size, 0);
        return icon != 0 ? icon : throw new Win32Exception();
    }

    public void Dispose()
    {
        if (disposed) return;
        pad.Changed -= QueueUpdate;
        Remove();
        disposed = true;
        DestroyWindow(window);
        UnregisterClassW(className, instance);
        foreach (var icon in icons.Values) DestroyIcon(icon);
        icons.Clear();
    }

    private const uint NimAdd = 0, NimModify = 1, NimDelete = 2, NimSetVersion = 4, NotifyIconVersion4 = 4;
    private const uint NifMessage = 0x1, NifIcon = 0x2, NifTip = 0x4, NifInfo = 0x10, NifShowTip = 0x80;
    private const uint NiifInfo = 0x1, NiifWarning = 0x2, NiifRespectQuietTime = 0x80;
    private const uint NinSelect = 0x400, NinKeySelect = 0x401, WmContextMenu = 0x7B, WmNull = 0;
    private const uint MfString = 0, MfGrayed = 0x1, MfChecked = 0x8, MfSeparator = 0x800;
    private const uint TpmLeftAlign = 0, TpmRightAlign = 0x8, TpmBottomAlign = 0x20, TpmRightButton = 0x2, TpmNoNotify = 0x80, TpmReturnCmd = 0x100;
    private const int SmCxSmIcon = 49, SmMenuDropAlignment = 40, AppModeAllowDark = 1;

    private delegate nint WindowProcedure(nint window, uint message, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass
    {
        public int Size;
        public uint Style;
        public nint Procedure;
        public int ClassExtra;
        public int WindowExtra;
        public nint Instance;
        public nint Icon;
        public nint Cursor;
        public nint Background;
        public string? MenuName;
        public string ClassName;
        public nint SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int Size;
        public nint Window;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State;
        public uint StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint TimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Item;
        public nint BalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIconW(uint message, ref NotifyIconData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassExW(ref WindowClass windowClass);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool UnregisterClassW(string className, nint instance);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(uint exStyle, string className, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")] private static extern nint DefWindowProcW(nint window, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint window, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] private static extern nint CreatePopupMenu();
    [DllImport("user32.dll")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenuW(nint menu, uint flags, nint id, string? text);
    [DllImport("user32.dll")] private static extern bool SetMenuDefaultItem(nint menu, uint item, uint byPosition);
    [DllImport("user32.dll")] private static extern int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint window, nint parameters);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint CreateIconFromResourceEx(byte[] data, uint size, bool icon, uint version, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
    [DllImport("uxtheme.dll", EntryPoint = "#135")] private static extern int SetPreferredAppMode(int mode);
    [DllImport("uxtheme.dll", EntryPoint = "#136")] private static extern void FlushMenuThemes();
}
