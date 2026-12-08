using System.Text.Json;

namespace SyntaxKeyboard.Core;

public sealed record AppSlotRule(string Application, byte Slot);

public sealed record AppSwitchSettings(bool Enabled, byte FallbackSlot, AppSlotRule[] Rules, int Version = 1)
{
    public static AppSwitchSettings Default => new(false, 0, []);

    public void Validate()
    {
        if (Version != 1 || FallbackSlot > 1 || Rules is null ||
            Rules.Any(r => r is null || string.IsNullOrWhiteSpace(r.Application) || string.IsNullOrWhiteSpace(Normalize(r.Application)) ||
                r.Application.Any(char.IsControl) || r.Application.Length > 200 ||
                r.Application.IndexOfAny(['\\', '/', '*', '?']) >= 0 || r.Slot > 1) ||
            Rules.Select(r => Normalize(r.Application)).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Rules.Length)
            throw new InvalidDataException("Use unique app process names or bundle IDs and onboard slot 1 or 2.");
    }

    public static string Normalize(string application)
    {
        var value = application.Trim();
        return value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? value[..^4] : value;
    }

    public byte Resolve(string application) =>
        Rules.FirstOrDefault(r => string.Equals(Normalize(r.Application), Normalize(application),
            StringComparison.OrdinalIgnoreCase))?.Slot ?? FallbackSlot;
}

public sealed class AppSwitchStore(string path)
{
    public async Task<AppSwitchSettings> ReadAsync()
    {
        if (!File.Exists(path)) return AppSwitchSettings.Default;
        try
        {
            var settings = JsonSerializer.Deserialize<AppSwitchSettings>(await File.ReadAllTextAsync(path))
                ?? throw new InvalidDataException("App switching settings are empty.");
            settings.Validate();
            return settings;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            throw new IOException("App switching settings are invalid. Fix or move AppSwitching.json before saving rules.", ex);
        }
    }

    public async Task SaveAsync(AppSwitchSettings settings)
    {
        settings.Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var partial = path + $".{Guid.NewGuid():N}.partial";
        try
        {
            await File.WriteAllTextAsync(partial, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(partial, path, overwrite: true);
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }
}

public sealed record ForegroundApplication(string Identity, bool IsConfigurator = false);

public interface IForegroundApplicationSource
{
    ForegroundApplication? GetCurrent();
}

public sealed class AppSwitchPolicy
{
    private string? pending;
    private DateTimeOffset since;

    public void Reset() => pending = null;

    public byte? Observe(AppSwitchSettings settings, ForegroundApplication? app, byte activeSlot,
        bool canSwitch, DateTimeOffset now)
    {
        if (!settings.Enabled || !canSwitch || app is null || app.IsConfigurator || string.IsNullOrWhiteSpace(app.Identity))
        {
            Reset();
            return null;
        }
        if (!string.Equals(pending, app.Identity, StringComparison.OrdinalIgnoreCase))
        {
            pending = app.Identity;
            since = now;
            return null;
        }
        var slot = settings.Resolve(app.Identity);
        return now - since >= TimeSpan.FromSeconds(1) && slot != activeSlot ? slot : null;
    }
}
