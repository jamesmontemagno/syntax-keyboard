using SyntaxKeyboard.App;
using SyntaxKeyboard.Core;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseStaticWebAssets();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
var data = Environment.GetEnvironmentVariable("SYNTAX_PREVIEW_DATA")
    ?? throw new InvalidOperationException("Set SYNTAX_PREVIEW_DATA to a new, empty screenshot-fixture directory.");
if (Directory.Exists(data) && Directory.EnumerateFileSystemEntries(data).Any())
    throw new InvalidOperationException("Screenshot fixtures require a new, empty directory. Personal data will not be reused or replaced.");
Directory.CreateDirectory(data);
var profiles = new ProfileLibrary(Path.Combine(data, "Profiles"));
var lights = new LightingLibrary(Path.Combine(data, "Lighting"));
var switching = new AppSwitchStore(Path.Combine(data, "AppSwitching.json"));
var previewPlatform = AppBranding.IsMac ? "macOS" : "Windows";
await profiles.EnsureDefaultsAsync();
var calm = LightingGallery.All.Single(s => s.Mode == 4) with { Id = Guid.NewGuid(), Name = "Calm blue" };
await lights.SaveAsync(calm);
var created = new Dictionary<string, Guid>();
foreach (var platform in new[] { "Windows", "macOS" })
{
    foreach (var name in new[] { "VS Code", "Microsoft Teams", "GitHub Copilot app" })
    {
        var source = PresetGallery.All.Single(p => p.Name == name && p.Platform == platform);
        var layout = await profiles.CreateFromAsync(source, $"{name} / {platform}", platform);
        created[layout.Name] = layout.Id;
        if (name == "VS Code") await profiles.SetLightingAsync(layout.Id, calm);
    }
}
await switching.SaveAsync(new(false, 0,
    [new(AppBranding.IsMac ? "com.microsoft.VSCode" : "Code.exe", 0, ProfileId: created[$"VS Code / {previewPlatform}"]),
     new(AppBranding.IsMac ? "com.microsoft.teams2" : "ms-teams.exe", 1, ProfileId: created[$"Microsoft Teams / {previewPlatform}"]),
     new(AppBranding.IsMac ? "com.tinyspeck.slackmacgap" : "slack.exe", 1)]));
builder.Services.AddSingleton(profiles);
builder.Services.AddSingleton(lights);
builder.Services.AddSingleton(switching);
builder.Services.AddSingleton(new AppPreferencesStore(Path.Combine(data, "Preferences.json")));
builder.Services.AddSingleton(new KeycapStore(Path.Combine(data, "Keycaps.json")));
builder.Services.AddSingleton<IHidProvider, NoHardwareProvider>();
builder.Services.AddSingleton<IBackupStore, DemoBackups>();
builder.Services.AddSingleton<IForegroundApplicationSource, NoForeground>();
builder.Services.AddSingleton<IRunningApplicationSource, SampleRunningApps>();
builder.Services.AddSingleton<ILoginItemService, DemoLoginItem>();
builder.Services.AddSingleton<PadController>();
var app = builder.Build();
app.Services.GetRequiredService<PadController>().Start();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapGet("/app.css", () => Results.File(Path.Combine(AppContext.BaseDirectory, "wwwroot", "app.css"), "text/css"));
app.MapGet("/syntax-wordmark.svg", () => Results.File(Path.Combine(AppContext.BaseDirectory, "wwwroot", "syntax-wordmark.svg"), "image/svg+xml"));
app.MapGet("/lightsim.js", () => Results.File(Path.Combine(AppContext.BaseDirectory, "wwwroot", "lightsim.js"), "text/javascript"));
app.MapGet("/padlights.js", () => Results.File(Path.Combine(AppContext.BaseDirectory, "wwwroot", "padlights.js"), "text/javascript"));
app.MapGet("/favicon.ico", () => Results.NoContent());
app.MapRazorComponents<Shell>().AddInteractiveServerRenderMode();
app.Run();

sealed class NoHardwareProvider : IHidProvider
{
    public Task<IReadOnlyList<HidDeviceInfo>> DiscoverAsync() => Task.FromResult<IReadOnlyList<HidDeviceInfo>>([]);
    public Task<IHidTransport> OpenAsync(HidDeviceInfo device) =>
        throw new InvalidOperationException("Physical HID access is unavailable in the screenshot host.");
}

sealed class DemoBackups : IBackupStore
{
    public Task<string> SaveAsync(ProfileSnapshot snapshot, CancellationToken ct) => Task.FromResult("Isolated demo backup");
}

sealed class NoForeground : IForegroundApplicationSource
{
    public ForegroundApplication? GetCurrent() => new("", true);
}

// A fixed desktop for screenshots; the host never lists the real machine's apps.
sealed class SampleRunningApps : IRunningApplicationSource
{
    public Task<IReadOnlyList<RunningApplication>> GetRunningAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RunningApplication>>(AppBranding.IsMac
            ?
            [
                new("com.microsoft.VSCode", "Visual Studio Code"),
                new("com.microsoft.teams2", "Microsoft Teams"),
                new("com.microsoft.edgemac", "Microsoft Edge"),
                new("com.obsproject.obs-studio", "OBS Studio"),
                new("com.figma.Desktop", "Figma"),
                new("com.spotify.client", "Spotify"),
                new("com.apple.Terminal", "Terminal"),
            ]
            :
            [
                new("Code.exe", "Visual Studio Code"),
                new("ms-teams.exe", "Microsoft Teams"),
                new("msedge.exe", "Microsoft Edge"),
                new("obs64.exe", "OBS Studio"),
                new("Figma.exe", "Figma"),
                new("Spotify.exe", "Spotify"),
                new("WindowsTerminal.exe", "Windows Terminal"),
            ]);
}

sealed class DemoLoginItem : ILoginItemService
{
    private LoginItemState state = LoginItemState.Off;
    public Task<LoginItemState> GetStateAsync() => Task.FromResult(state);
    public Task<LoginItemState> SetEnabledAsync(bool enabled) => Task.FromResult(state = enabled ? LoginItemState.On : LoginItemState.Off);
    public void OpenSystemSettings() { }
}
