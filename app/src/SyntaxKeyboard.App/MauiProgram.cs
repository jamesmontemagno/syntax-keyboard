using Microsoft.Extensions.Logging;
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
			});

		builder.Services.AddMauiBlazorWebView();
		builder.Services.AddSingleton<IBackupStore, LocalBackupStore>();
		builder.Services.AddSingleton(new ProfileLibrary(Path.Combine(FileSystem.AppDataDirectory, "Profiles")));
		builder.Services.AddSingleton(new LightingLibrary(Path.Combine(FileSystem.AppDataDirectory, "Lighting")));
		builder.Services.AddSingleton(new AppSwitchStore(Path.Combine(FileSystem.AppDataDirectory, "AppSwitching.json")));
#if WINDOWS
		builder.Services.AddSingleton<IHidProvider, WindowsHidProvider>();
		builder.Services.AddSingleton<IForegroundApplicationSource, WindowsForegroundApplicationSource>();
#elif MACCATALYST
		builder.Services.AddSingleton<IHidProvider, MacHidProvider>();
		builder.Services.AddSingleton<IForegroundApplicationSource, MacForegroundApplicationSource>();
#endif

#if DEBUG
		builder.Services.AddBlazorWebViewDeveloperTools();
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}
