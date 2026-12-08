using System.Text.Json;

namespace SyntaxKeyboard.Core;

public sealed record RunningApplication(string Identity, string Name, string? Icon = null);

public interface IRunningApplicationSource
{
    Task<IReadOnlyList<RunningApplication>> GetRunningAsync(CancellationToken cancellationToken = default);
}

public sealed record KnownApplication(string Name, string? Windows, string? Mac)
{
    public string? Identity(bool mac) => mac ? Mac : Windows;
}

// Suggested apps for the rule picker. Only identities that the focused-app sources report verbatim belong here.
public static class KnownApplications
{
    public static IReadOnlyList<KnownApplication> All { get; } =
    [
        new("Visual Studio Code", "Code.exe", "com.microsoft.VSCode"),
        new("Visual Studio Code - Insiders", "Code - Insiders.exe", "com.microsoft.VSCodeInsiders"),
        new("Visual Studio", "devenv.exe", null),
        new("Microsoft Teams", "ms-teams.exe", "com.microsoft.teams2"),
        new("Slack", "slack.exe", "com.tinyspeck.slackmacgap"),
        new("Zoom Workplace", "Zoom.exe", "us.zoom.xos"),
        new("Microsoft Edge", "msedge.exe", "com.microsoft.edgemac"),
        new("Google Chrome", "chrome.exe", "com.google.Chrome"),
        new("Figma", "Figma.exe", "com.figma.Desktop"),
        new("Discord", "Discord.exe", "com.hnc.Discord"),
        new("OBS Studio", "obs64.exe", "com.obsproject.obs-studio"),
        new("Spotify", "Spotify.exe", "com.spotify.client"),
        new("Windows Terminal", "WindowsTerminal.exe", null),
        new("Terminal", null, "com.apple.Terminal")
    ];

    public static IEnumerable<RunningApplication> Suggestions(bool mac) =>
        All.Where(a => a.Identity(mac) is not null).Select(a => new RunningApplication(a.Identity(mac)!, a.Name));

    public static string? NameOf(string identity, bool mac) =>
        All.FirstOrDefault(a => a.Identity(mac) is { } known && AppSwitchSettings.SameApplication(known, identity))?.Name;
}

public enum LoginItemState { Unavailable, Off, On, OffByUser, NeedsApproval }

public interface ILoginItemService
{
    Task<LoginItemState> GetStateAsync();
    Task<LoginItemState> SetEnabledAsync(bool enabled);
    void OpenSystemSettings();
}

// AlwaysHideToTray: closing (and minimizing on Windows) hides to the tray or menu bar even while switching is off.
public sealed record AppPreferences(bool KeepRunningInBackground = true, bool ConnectAutomatically = true, int Version = 1, bool AlwaysHideToTray = false)
{
    public void Validate()
    {
        if (Version != 1) throw new InvalidDataException("Unsupported app preferences version.");
    }
}

public sealed class AppPreferencesStore(string path)
{
    public async Task<AppPreferences> ReadAsync()
    {
        if (!File.Exists(path)) return new();
        try
        {
            var preferences = JsonSerializer.Deserialize<AppPreferences>(await File.ReadAllTextAsync(path))
                ?? throw new InvalidDataException("App preferences are empty.");
            preferences.Validate();
            return preferences;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            throw new IOException("App preferences are invalid. Defaults are in use until you change a setting.", ex);
        }
    }

    public Task SaveAsync(AppPreferences preferences)
    {
        preferences.Validate();
        return JsonFile.WriteAsync(path, preferences);
    }
}

internal static class JsonFile
{
    public static async Task WriteAsync<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var partial = path + $".{Guid.NewGuid():N}.partial";
        try
        {
            await File.WriteAllTextAsync(partial, JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(partial, path, overwrite: true);
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }
}
