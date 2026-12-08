using System.Text.Json;

namespace SyntaxKeyboard.Core;

public sealed class LightingLibrary(string directory)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public async Task<IReadOnlyList<LightingScene>> ReadAsync()
    {
        if (!Directory.Exists(directory)) return [];
        var scenes = new List<LightingScene>();
        foreach (var path in Directory.EnumerateFiles(directory, "*.json").Order())
        {
            try
            {
                if (new FileInfo(path).Length > 4096) throw new InvalidDataException("Lighting preset exceeds the supported file size.");
                var scene = JsonSerializer.Deserialize<LightingScene>(await File.ReadAllTextAsync(path), JsonOptions)
                    ?? throw new InvalidDataException("The lighting preset is empty.");
                scene.Validate();
                scenes.Add(scene);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException)
            {
                throw new IOException($"Cannot load lighting preset '{Path.GetFileName(path)}': {ex.Message} Fix or move that file, then refresh the gallery.", ex);
            }
        }
        return scenes.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public async Task SaveAsync(LightingScene scene)
    {
        scene.Validate();
        if (scene.IsOriginal) throw new InvalidOperationException("Original lighting is preserved. Save a copy to customize it.");
        var current = await ReadAsync();
        if (current.Any(s => string.Equals(s.Name, scene.Name, StringComparison.OrdinalIgnoreCase)) ||
            LightingGallery.Catalog.Any(s => string.Equals(s.Name, scene.Name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("A lighting preset already has that name. Choose another name.");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{scene.Id:N}.json");
        var partial = path + ".partial";
        await using (var stream = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await JsonSerializer.SerializeAsync(stream, scene, JsonOptions);
        File.Move(partial, path);
    }
}
