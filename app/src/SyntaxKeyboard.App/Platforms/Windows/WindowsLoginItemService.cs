using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using SyntaxKeyboard.Core;
using Windows.ApplicationModel;

namespace SyntaxKeyboard.App.Hardware;

// Store (MSIX) builds use the manifest's startup task; unpackaged development builds use the per-user Run key.
public sealed class WindowsLoginItemService : ILoginItemService
{
    public const string TaskId = "SyntaxKeyboardStartup";
    public const string BackgroundArgument = "--background";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "SyntaxKeyboard";

    public static bool IsPackaged { get; } = IsRunningPackaged();

    public async Task<LoginItemState> GetStateAsync()
    {
        if (IsPackaged) return Map((await StartupTask.GetAsync(TaskId)).State);
        return RunKeyState();
    }

    public async Task<LoginItemState> SetEnabledAsync(bool enabled)
    {
        if (IsPackaged)
        {
            var task = await StartupTask.GetAsync(TaskId);
            if (!enabled) { task.Disable(); return Map(task.State); }
            return Map(await task.RequestEnableAsync());
        }
        using var run = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (enabled)
        {
            var path = Environment.ProcessPath ?? throw new InvalidOperationException("The app's location is unknown.");
            run.SetValue(ValueName, $"\"{path}\" {BackgroundArgument}");
        }
        else run.DeleteValue(ValueName, throwOnMissingValue: false);
        return RunKeyState();
    }

    public void OpenSystemSettings() =>
        Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true })?.Dispose();

    private static LoginItemState Map(StartupTaskState state) => state switch
    {
        StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy => LoginItemState.On,
        StartupTaskState.DisabledByUser or StartupTaskState.DisabledByPolicy => LoginItemState.OffByUser,
        _ => LoginItemState.Off
    };

    private static LoginItemState RunKeyState()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey);
        if (run?.GetValue(ValueName) is not string) return LoginItemState.Off;
        // Task Manager and Settings record a user's opt-out here; an odd first byte means disabled.
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
        return approved?.GetValue(ValueName) is byte[] { Length: > 0 } flags && (flags[0] & 1) == 1 ? LoginItemState.OffByUser : LoginItemState.On;
    }

    private static bool IsRunningPackaged()
    {
        var length = 0;
        return GetCurrentPackageFullName(ref length, null) != AppModelErrorNoPackage;
    }

    private const int AppModelErrorNoPackage = 15700;
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetCurrentPackageFullName(ref int length, char[]? name);
}
