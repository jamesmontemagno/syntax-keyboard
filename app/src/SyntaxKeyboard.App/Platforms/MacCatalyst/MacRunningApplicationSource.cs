using System.Collections.Concurrent;
using CoreGraphics;
using Foundation;
using SyntaxKeyboard.Core;
using UIKit;

namespace SyntaxKeyboard.App.Hardware;

// Regular (Dock) apps from NSWorkspace.runningApplications, with their icons drawn small for the app picker.
public sealed class MacRunningApplicationSource : IRunningApplicationSource
{
    private const int IconSize = 64;
    private readonly ConcurrentDictionary<string, string?> icons = new(StringComparer.OrdinalIgnoreCase);

    // Icons are drawn through UIKit, so read on the main thread; the picker only asks when it opens or refreshes.
    public Task<IReadOnlyList<RunningApplication>> GetRunningAsync(CancellationToken cancellationToken = default) =>
        MainThread.InvokeOnMainThreadAsync(() => ObjC.WithPool(() => Read(cancellationToken)));

    private IReadOnlyList<RunningApplication> Read(CancellationToken cancellationToken)
    {
        var workspaceClass = ObjC.Class("NSWorkspace");
        if (workspaceClass == 0)
            throw new PlatformNotSupportedException("Listing running apps is unavailable in this Mac Catalyst runtime.");
        var apps = ObjC.Send(ObjC.Send(workspaceClass, ObjC.Sel("sharedWorkspace")), ObjC.Sel("runningApplications"));
        var count = ObjC.GetLong(apps, ObjC.Sel("count"));
        var result = new List<RunningApplication>();
        for (long i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var app = ObjC.Send(apps, ObjC.Sel("objectAtIndex:"), (nint)i);
            // NSApplicationActivationPolicyRegular: apps with a Dock icon and windows, not agents or background helpers.
            if (ObjC.GetLong(app, ObjC.Sel("activationPolicy")) != 0) continue;
            if (ObjC.GetInt(app, ObjC.Sel("processIdentifier")) == Environment.ProcessId) continue;
            var identity = ObjC.String(ObjC.Send(app, ObjC.Sel("bundleIdentifier")));
            if (string.IsNullOrWhiteSpace(identity)) continue;
            var name = KnownApplications.NameOf(identity, mac: true) ?? ObjC.String(ObjC.Send(app, ObjC.Sel("localizedName"))) ?? identity;
            result.Add(new RunningApplication(identity, name, icons.GetOrAdd(identity, _ => IconOf(app))));
        }
        return result;
    }

    private static string? IconOf(nint app)
    {
        var image = ObjC.Send(app, ObjC.Sel("icon"));
        if (image == 0) return null;
        var proposed = new ObjC.Rect(0, 0, IconSize, IconSize);
        var cgHandle = ObjC.Send(image, ObjC.Sel("CGImageForProposedRect:context:hints:"), ref proposed, 0, 0);
        if (cgHandle == 0) return null;
        using var cgImage = ObjCRuntime.Runtime.GetINativeObject<CGImage>(cgHandle, owns: false);
        if (cgImage is null) return null;
        using var source = new UIImage(cgImage);
        using var format = new UIGraphicsImageRendererFormat { Scale = 1 };
        using var renderer = new UIGraphicsImageRenderer(new CGSize(IconSize, IconSize), format);
        using var png = renderer.CreatePng(_ => source.Draw(new CGRect(0, 0, IconSize, IconSize)));
        return "data:image/png;base64," + png.GetBase64EncodedString(NSDataBase64EncodingOptions.None);
    }
}
