using System.Text.Json;
using System.Security.Cryptography;
using System.Text;

namespace SyntaxKeyboard.Core;

public sealed class ProfileLibrary(string directory)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    public const int MaxPurposeLength = 60;
    private int revision;
    public string DirectoryPath => directory;
    /// <summary>Increases whenever this library writes or deletes a profile, so readers can cache the list.</summary>
    public int Revision => Volatile.Read(ref revision);

    public async Task EnsureDefaultsAsync()
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{PresetGallery.Factory.Id:N}.json");
        if (File.Exists(path)) return;
        await WriteOriginalAsync(path, JsonSerializer.Serialize(PresetGallery.Factory, JsonOptions));
        Interlocked.Increment(ref revision);
    }

    public async Task CaptureInitialAsync(HidDeviceInfo device, ProfileSnapshot snapshot, CancellationToken ct)
    {
        if (device.Id == "demo") return;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{device.Id}|{snapshot.Board}|{snapshot.Profile}"));
        var id = new Guid(hash.AsSpan(0, 16));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{id:N}.json");
        if (File.Exists(path)) return;
        var originals = Path.Combine(directory, "Originals");
        Directory.CreateDirectory(originals);
        var backup = Path.Combine(originals, $"{id:N}.json");
        if (!File.Exists(backup)) await WriteOriginalAsync(backup, snapshot.ToBackupJson(), ct);
        var layout = SavedLayout.Capture(snapshot, $"First seen slot {snapshot.Profile + 1} ({Convert.ToHexString(hash.AsSpan(0, 3))})", "Any") with
        {
            Id = id,
            IsOriginal = true,
            Lighting = LightingScene.Capture(snapshot, $"First seen slot {snapshot.Profile + 1} lighting", true),
            Description = "Mappings when this slot was first read by this installation. Not necessarily factory settings. A full version-1 backup is kept in Profiles/Originals."
        };
        await WriteOriginalAsync(path, JsonSerializer.Serialize(layout, JsonOptions), ct);
        Interlocked.Increment(ref revision);
    }

    private static async Task WriteOriginalAsync(string path, string json, CancellationToken ct = default)
    {
        var partial = path + $".{Guid.NewGuid():N}.partial";
        try
        {
            await File.WriteAllTextAsync(partial, json, ct);
            File.Move(partial, path);
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }

    public async Task<IReadOnlyList<SavedLayout>> ReadAsync()
    {
        if (!Directory.Exists(directory)) return [];
        var layouts = new List<SavedLayout>();
        foreach (var path in Directory.EnumerateFiles(directory, "*.json").Order())
        {
            try
            {
                if (new FileInfo(path).Length > 131072) throw new InvalidDataException("Layout exceeds the supported file size.");
                var layout = JsonSerializer.Deserialize<SavedLayout>(await File.ReadAllTextAsync(path), JsonOptions)
                    ?? throw new InvalidDataException("The layout file is empty.");
                layout.Validate();
                layouts.Add(layout);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException)
            {
                throw new IOException($"Cannot load local profile '{Path.GetFileName(path)}': {ex.Message} Fix or move that file, then refresh the library.", ex);
            }
        }
        return layouts.OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public async Task SaveNewAsync(SavedLayout layout)
    {
        layout.Validate();
        var current = await ReadAsync();
        if (current.Any(l => string.Equals(l.Name, layout.Name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("A local profile already has that name. Choose another name.");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{layout.Id:N}.json");
        var partial = path + ".partial";
        await using (var stream = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await JsonSerializer.SerializeAsync(stream, layout, JsonOptions);
        File.Move(partial, path);
        Interlocked.Increment(ref revision);
    }

    public async Task<SavedLayout> CreateFromAsync(SavedLayout source, string name, string platform)
    {
        source.Validate();
        var defaults = SavedLayout.Capture(ActionCatalog.Factory(), name, platform);
        var layout = Merge(defaults, source);
        await SaveNewAsync(layout);
        return layout;
    }

    public async Task<SavedLayout> ApplyToAsync(Guid profileId, SavedLayout source)
    {
        source.Validate();
        var current = await ReadEditableAsync(profileId, "Original profiles are preserved. Create a new profile to customize this layout.");
        var updated = Merge(current, source);
        await RewriteAsync(updated);
        return updated;
    }

    public async Task<SavedLayout> SetLightingAsync(Guid profileId, LightingScene? lighting)
    {
        lighting?.Validate();
        var current = await ReadEditableAsync(profileId, "Original profiles are preserved. Create a copy to change its lighting.");
        var updated = current with { Lighting = lighting };
        updated.Validate();
        await RewriteAsync(updated);
        return updated;
    }

    /// <summary>Replaces or adds one control's purpose and action in a saved profile. The pad is not changed.</summary>
    public async Task<SavedLayout> UpdateMappingAsync(Guid profileId, LayoutMapping mapping)
    {
        var label = mapping.Label?.Trim() ?? "";
        if (label.Length is < 1 or > MaxPurposeLength)
            throw new InvalidOperationException($"Enter a purpose of 1 to {MaxPurposeLength} characters.");
        var current = await ReadEditableAsync(profileId, "Original profiles are preserved. Create a copy in Gallery to customize it.");
        var replaced = false;
        var mappings = current.Mappings.Select(m =>
        {
            if ((m.Index, m.IsEncoder) != (mapping.Index, mapping.IsEncoder)) return m;
            replaced = true;
            return mapping with { Label = label };
        }).ToList();
        if (!replaced) mappings.Add(mapping with { Label = label });
        if (mapping.Macro is not null && mappings.Count(m => m.Macro is not null) > 16)
            throw new InvalidOperationException("This profile already uses all 16 macro slots. Change another shortcut or typed text to a direct action first.");
        var updated = current with { Mappings = mappings.ToArray() };
        try { updated.Validate(); }
        catch (InvalidDataException ex) { throw new InvalidOperationException(ex.Message, ex); }
        await RewriteAsync(updated);
        return updated;
    }

    /// <summary>Deletes a saved profile from this computer. Originals are preserved. Onboard slots are not changed.</summary>
    public async Task DeleteAsync(Guid profileId)
    {
        var current = await ReadEditableAsync(profileId, "Original profiles are preserved and can't be deleted.");
        File.Delete(Path.Combine(directory, $"{current.Id:N}.json"));
        Interlocked.Increment(ref revision);
    }

    private async Task<SavedLayout> ReadEditableAsync(Guid profileId, string originalMessage)
    {
        var current = (await ReadAsync()).SingleOrDefault(p => p.Id == profileId)
            ?? throw new InvalidOperationException("That saved profile no longer exists. Refresh and choose another profile.");
        if (current.IsOriginal) throw new InvalidOperationException(originalMessage);
        if (!File.Exists(Path.Combine(directory, $"{current.Id:N}.json")))
            throw new IOException("The saved profile file moved. Refresh the library before trying again.");
        return current;
    }

    private async Task RewriteAsync(SavedLayout layout)
    {
        var path = Path.Combine(directory, $"{layout.Id:N}.json");
        var partial = path + $".{Guid.NewGuid():N}.partial";
        try
        {
            await using (var stream = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await JsonSerializer.SerializeAsync(stream, layout, JsonOptions);
            File.Move(partial, path, overwrite: true);
            Interlocked.Increment(ref revision);
        }
        finally
        {
            if (File.Exists(partial)) File.Delete(partial);
        }
    }

    private static SavedLayout Merge(SavedLayout target, SavedLayout source)
    {
        var mappings = target.Mappings.ToDictionary(m => (m.Index, m.IsEncoder));
        foreach (var mapping in source.Mappings) mappings[(mapping.Index, mapping.IsEncoder)] = mapping;
        var updated = target with
        {
            Description = source.Description,
            Source = source.Source,
            RequiresSetup = source.RequiresSetup,
            Lighting = source.Lighting ?? target.Lighting,
            Mappings = mappings.Values.ToArray()
        };
        updated.Validate();
        return updated;
    }
}
