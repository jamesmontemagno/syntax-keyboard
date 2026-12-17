using Foundation;
using Microsoft.Extensions.Logging;
using SyntaxKeyboard.App.Hardware;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.App;

// The menu bar item shown while automatic switching runs without the window: the active slot next to a keyboard
// symbol, and a menu to pause, pick a slot, open or quit. AppKit through the Objective-C runtime; main thread only.
internal sealed class MacStatusItem : IDisposable
{
    private readonly PadController pad;
    private readonly ILogger log;
    private readonly StatusMenuTarget menuTarget;
    private nint item, menu;
    private string? shownTitle, shownTip;
    private bool? shownVisible;
    private int queued;

    public MacStatusItem(PadController pad, Action open, Action quit, ILogger log)
    {
        this.pad = pad;
        this.log = log;
        menuTarget = new StatusMenuTarget(this, open, quit);
        var bar = ObjC.Send(ObjC.Class("NSStatusBar"), ObjC.Sel("systemStatusBar"));
        if (bar == 0) throw new PlatformNotSupportedException("The menu bar is unavailable in this Mac Catalyst runtime.");
        // NSVariableStatusItemLength; the bar doesn't keep the item alive, so retain it.
        item = ObjC.Send(ObjC.Send(bar, ObjC.Sel("statusItemWithLength:"), -1.0), ObjC.Sel("retain"));
        var button = ObjC.Send(item, ObjC.Sel("button"));
        using (var symbol = new NSString("keyboard"))
        using (var description = new NSString(AppBranding.MacName))
        {
            var image = ObjC.Send(ObjC.Class("NSImage"), ObjC.Sel("imageWithSystemSymbolName:accessibilityDescription:"), symbol.Handle, description.Handle);
            if (image != 0)
            {
                ObjC.SendBool(image, ObjC.Sel("setTemplate:"), true);
                ObjC.Send(button, ObjC.Sel("setImage:"), image);
                ObjC.SendLong(button, ObjC.Sel("setImagePosition:"), 2); // NSImageLeft
            }
        }
        // The menu is rebuilt in menuNeedsUpdate: just before it opens, so it always shows the current state.
        using (var title = new NSString(AppBranding.MacName))
            menu = ObjC.Send(ObjC.Send(ObjC.Class("NSMenu"), ObjC.Sel("alloc")), ObjC.Sel("initWithTitle:"), title.Handle);
        ObjC.SendBool(menu, ObjC.Sel("setAutoenablesItems:"), false);
        ObjC.Send(menu, ObjC.Sel("setDelegate:"), menuTarget.Handle);
        ObjC.Send(item, ObjC.Sel("setMenu:"), menu);
        pad.Changed += QueueUpdate;
        Update();
    }

    public void Update()
    {
        if (item == 0) return;
        var visible = pad.HidesToTray || !pad.WindowVisible;
        if (visible != shownVisible) ObjC.SendBool(item, ObjC.Sel("setVisible:"), (shownVisible = visible).Value);
        var button = ObjC.Send(item, ObjC.Sel("button"));
        var title = pad.Session is null ? " -" : $" {(pad.ActiveSlot ?? 0) + 1}{(pad.Pause == SwitchingPause.None ? "" : " paused")}";
        if (title != shownTitle) SetText(button, "setTitle:", shownTitle = title);
        var tip = $"{AppBranding.MacName}\n{pad.SlotLabel}\n{pad.AutomationLabel}";
        if (tip != shownTip) SetText(button, "setToolTip:", shownTip = tip);
    }

    internal void Fill(nint target)
    {
        ObjC.Send(target, ObjC.Sel("removeAllItems"));
        Add(target, pad.SlotLabel, null, enabled: false);
        Add(target, pad.AutomationLabel, null, enabled: false);
        AddSeparator(target);
        if (pad.SwitchingReady && pad.Switching.Enabled)
        {
            var paused = pad.Pause != SwitchingPause.None;
            Add(target, paused ? "Resume automatic switching" : "Pause automatic switching", paused ? "resumeSwitching:" : "pauseSwitching:");
        }
        var canSwitch = pad.CanWrite && !pad.HasDraft;
        for (byte slot = 0; slot < 2; slot++)
        {
            var entry = Add(target, $"Use onboard slot {slot + 1}", "useSlot:", canSwitch, slot);
            if (pad.ActiveSlot == slot) ObjC.SendLong(entry, ObjC.Sel("setState:"), 1); // NSControlStateValueOn
        }
        AddSeparator(target);
        Add(target, $"Open {AppBranding.MacName}", "openApp:");
        Add(target, $"Quit {AppBranding.MacName}", "quitApp:", key: "q");
    }

    internal async void UseSlot(byte slot)
    {
        try { await pad.SwitchSlotAsync(slot); }
        catch (Exception ex) { log.LogError(ex, "Switching slots from the menu bar failed"); }
    }

    internal void Pause(bool pause)
    {
        if (pause) pad.PauseSwitching();
        else pad.ResumeSwitching();
    }

    private nint Add(nint target, string title, string? action, bool enabled = true, long tag = 0, string key = "")
    {
        using var text = new NSString(title);
        using var keyEquivalent = new NSString(key);
        var entry = ObjC.Send(ObjC.Send(ObjC.Class("NSMenuItem"), ObjC.Sel("alloc")), ObjC.Sel("initWithTitle:action:keyEquivalent:"),
            text.Handle, action is null ? 0 : ObjC.Sel(action), keyEquivalent.Handle);
        if (action is not null) ObjC.Send(entry, ObjC.Sel("setTarget:"), menuTarget.Handle);
        ObjC.SendBool(entry, ObjC.Sel("setEnabled:"), enabled);
        ObjC.SendLong(entry, ObjC.Sel("setTag:"), tag);
        ObjC.Send(target, ObjC.Sel("addItem:"), entry);
        ObjC.Send(entry, ObjC.Sel("release")); // the menu holds it now
        return entry;
    }

    private static void AddSeparator(nint target) =>
        ObjC.Send(target, ObjC.Sel("addItem:"), ObjC.Send(ObjC.Class("NSMenuItem"), ObjC.Sel("separatorItem")));

    private static void SetText(nint receiver, string selector, string value)
    {
        using var text = new NSString(value);
        ObjC.Send(receiver, ObjC.Sel(selector), text.Handle);
    }

    private void QueueUpdate()
    {
        if (Interlocked.Exchange(ref queued, 1) == 1) return;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            Volatile.Write(ref queued, 0);
            Update();
        });
    }

    public void Dispose()
    {
        pad.Changed -= QueueUpdate;
        if (item != 0)
        {
            ObjC.Send(ObjC.Send(ObjC.Class("NSStatusBar"), ObjC.Sel("systemStatusBar")), ObjC.Sel("removeStatusItem:"), item);
            ObjC.Send(item, ObjC.Sel("release"));
            item = 0;
        }
        if (menu != 0)
        {
            ObjC.Send(menu, ObjC.Sel("setDelegate:"), 0);
            ObjC.Send(menu, ObjC.Sel("release"));
            menu = 0;
        }
        menuTarget.Dispose();
    }
}

// Target and delegate for the status menu; AppKit calls these selectors on the main thread.
[Register("SyntaxKeyboardStatusMenuTarget")]
internal sealed class StatusMenuTarget(MacStatusItem owner, Action open, Action quit) : NSObject
{
    [Export("menuNeedsUpdate:")] public void MenuNeedsUpdate(NSObject menu) => owner.Fill(menu.Handle);
    [Export("openApp:")] public void OpenApp(NSObject sender) => open();
    [Export("quitApp:")] public void QuitApp(NSObject sender) => quit();
    [Export("pauseSwitching:")] public void PauseSwitching(NSObject sender) => owner.Pause(true);
    [Export("resumeSwitching:")] public void ResumeSwitching(NSObject sender) => owner.Pause(false);
    [Export("useSlot:")] public void UseSlot(NSObject sender) => owner.UseSlot((byte)ObjC.GetLong(sender.Handle, ObjC.Sel("tag")));
}
