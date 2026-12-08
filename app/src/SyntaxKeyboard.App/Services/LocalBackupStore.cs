using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.App.Services;

public sealed class LocalBackupStore(KeycapStore keycaps) : IBackupStore
{
    public async Task<string> SaveAsync(ProfileSnapshot snapshot, CancellationToken ct)
    {
        var directory = Path.Combine(FileSystem.AppDataDirectory, "Backups");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"w909-profile{snapshot.Profile + 1}-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
        var temporary = path + ".partial";
        await keycaps.LoadAsync();
        await File.WriteAllTextAsync(temporary, snapshot.ToBackupJson(keycaps.Current), ct);
        File.Move(temporary, path);
        return path;
    }
}
