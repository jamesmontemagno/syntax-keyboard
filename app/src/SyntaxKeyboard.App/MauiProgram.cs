using Microsoft.Extensions.Logging;
using Microsoft.Maui.LifecycleEvents;
using SyntaxKeyboard.App.Hardware;
using SyntaxKeyboard.App.Services;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.App;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
			})
			.ConfigureLifecycleEvents(events =>
			{
#if WINDOWS
				events.AddWindows(windows => windows
					.OnWindowCreated(window => WinUI.WindowsShell.Attach(window))
					.OnLaunched((_, _) => WinUI.WindowsShell.Launched()));
#elif MACCATALYST
				events.AddiOS(ios => ios
					.FinishedLaunching((_, _) => { MacShell.Launched(); return true; })
					.SceneWillConnect((_, _, _) => MacShell.SceneConnected())
					.SceneDidDisconnect(MacShell.SceneDisconnected)
					.WillTerminate(_ => MacShell.Terminating()));
#endif
			});

		builder.Services.AddMauiBlazorWebView();
		builder.Services.AddSingleton<IBackupStore, LocalBackupStore>();
		builder.Services.AddSingleton(new ProfileLibrary(Path.Combine(FileSystem.AppDataDirectory, "Profiles")));
		builder.Services.AddSingleton(new LightingLibrary(Path.Combine(FileSystem.AppDataDirectory, "Lighting")));
		builder.Services.AddSingleton(new AppSwitchStore(Path.Combine(FileSystem.AppDataDirectory, "AppSwitching.json")));
		builder.Services.AddSingleton(new AppPreferencesStore(Path.Combine(FileSystem.AppDataDirectory, "Preferences.json")));
		builder.Services.AddSingleton(new KeycapStore(Path.Combine(FileSystem.AppDataDirectory, "Keycaps.json")));
		builder.Services.AddSingleton<PadController>();
#if WINDOWS
		builder.Services.AddSingleton<IHidProvider, WindowsHidProvider>();
		builder.Services.AddSingleton<IForegroundApplicationSource, WindowsForegroundApplicationSource>();
		builder.Services.AddSingleton<IRunningApplicationSource, WindowsRunningApplicationSource>();
		builder.Services.AddSingleton<ILoginItemService, WindowsLoginItemService>();
#elif MACCATALYST
		builder.Services.AddSingleton<IHidProvider, MacHidProvider>();
		builder.Services.AddSingleton<IForegroundApplicationSource, MacForegroundApplicationSource>();
		builder.Services.AddSingleton<IRunningApplicationSource, MacRunningApplicationSource>();
		builder.Services.AddSingleton<ILoginItemService, MacLoginItemService>();
#endif

#if DEBUG
		builder.Services.AddBlazorWebViewDeveloperTools();
		builder.Logging.AddDebug();
#endif

		var app = builder.Build();
		// Connects over USB and runs automatic switching independently of the window.
		app.Services.GetRequiredService<PadController>().Start();
		return app;
	}
}
