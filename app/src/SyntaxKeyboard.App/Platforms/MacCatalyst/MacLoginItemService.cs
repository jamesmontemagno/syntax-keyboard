using System.Runtime.InteropServices;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.App.Hardware;

// Launch at login with SMAppService.mainAppService (macOS 13+), which sandboxed Mac App Store apps may use.
// Mac Catalyst has no ServiceManagement binding, so the framework is loaded and messaged directly.
public sealed class MacLoginItemService : ILoginItemService
{
    private const string Framework = "/System/Library/Frameworks/ServiceManagement.framework/ServiceManagement";
    private static readonly Lazy<nint> MainApp = new(Load);

    public Task<LoginItemState> GetStateAsync() => Task.FromResult(Read());

    public Task<LoginItemState> SetEnabledAsync(bool enabled) => Task.Run(() => ObjC.WithPool(() =>
    {
        var service = MainApp.Value;
        if (service == 0) return LoginItemState.Unavailable;
        if (ObjC.TrySend(service, ObjC.Sel(enabled ? "registerAndReturnError:" : "unregisterAndReturnError:"), out var error))
            return Read();
        // Registering succeeds but reports an error when the user must still allow it in System Settings.
        var state = Read();
        if (enabled ? state == LoginItemState.NeedsApproval : state == LoginItemState.Off) return state;
        var reason = error == 0 ? null : ObjC.String(ObjC.Send(error, ObjC.Sel("localizedDescription")));
        throw new InvalidOperationException(reason ?? "macOS didn't change the login item.");
    }));

    public void OpenSystemSettings()
    {
        if (MainApp.Value == 0) return;
        ObjC.Send(ObjC.Class("SMAppService"), ObjC.Sel("openSystemSettingsLoginItems"));
    }

    private static LoginItemState Read()
    {
        var service = MainApp.Value;
        if (service == 0) return LoginItemState.Unavailable;
        // SMAppServiceStatus: 0 not registered, 1 enabled, 2 requires approval, 3 not found.
        return ObjC.GetLong(service, ObjC.Sel("status")) switch
        {
            1 => LoginItemState.On,
            2 => LoginItemState.NeedsApproval,
            _ => LoginItemState.Off,
        };
    }

    private static nint Load()
    {
        if (dlopen(Framework, RtldLazy) == 0) return 0;
        var type = ObjC.Class("SMAppService");
        if (type == 0) return 0;
        var service = ObjC.Send(type, ObjC.Sel("mainAppService"));
        return service == 0 ? 0 : ObjC.Send(service, ObjC.Sel("retain"));
    }

    private const int RtldLazy = 1;
    [DllImport("/usr/lib/libSystem.dylib")] private static extern nint dlopen(string path, int mode);
}
