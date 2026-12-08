using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.Windows.AppLifecycle;
using SyntaxKeyboard.App.Hardware;

namespace SyntaxKeyboard.App.WinUI;

// Replaces the XAML-generated entry point (DISABLE_XAML_GENERATED_MAIN) so only one instance owns the pad and the tray icon.
public static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        XamlCheckProcessRequirements();
        WinRT.ComWrappersSupport.InitializeComWrappers();
        var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
        var main = AppInstance.FindOrRegisterForKey("SyntaxKeyboard.Main");
        var background = args.Contains(WindowsLoginItemService.BackgroundArgument) || activation.Kind == ExtendedActivationKind.StartupTask;
        if (!main.IsCurrent)
        {
            // A login launch while already running has nothing to show.
            if (!background) Redirect(main, activation);
            return 0;
        }
        WindowsShell.StartInBackground = background;
        main.Activated += (_, _) => WindowsShell.ShowFromAnotherInstance();
        Microsoft.UI.Xaml.Application.Start(callback =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App();
        });
        return 0;
    }

    // Redirecting blocks on an STA thread, so wait with CoWaitForMultipleObjects to keep COM pumping.
    private static void Redirect(AppInstance main, AppActivationArguments activation)
    {
        AllowSetForegroundWindow(main.ProcessId);
        var done = CreateEventW(0, true, false, null);
        try
        {
            _ = Task.Run(() =>
            {
                try { main.RedirectActivationToAsync(activation).AsTask().Wait(); }
                finally { SetEvent(done); }
            });
            _ = CoWaitForMultipleObjects(0, uint.MaxValue, 1, [done], out _);
        }
        finally { CloseHandle(done); }
    }

    [DllImport("Microsoft.ui.xaml.dll")] private static extern void XamlCheckProcessRequirements();
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(uint processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint CreateEventW(nint attributes, bool manualReset, bool initialState, string? name);
    [DllImport("kernel32.dll")] private static extern bool SetEvent(nint handle);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("ole32.dll")] private static extern int CoWaitForMultipleObjects(uint flags, uint timeout, uint count, nint[] handles, out uint index);
}
