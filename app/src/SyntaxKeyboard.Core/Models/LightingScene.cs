namespace SyntaxKeyboard.Core;

public sealed record LightingScene(Guid Id, string Name, string Description, byte Mode, byte[]? Record,
    int Version = 1, bool IsOriginal = false)
{
    public static IReadOnlyDictionary<byte, string> Modes { get; } = new Dictionary<byte, string>
    {
        [1] = "Constant", [2] = "Flowing water", [3] = "Mono water", [4] = "Breathing",
        [5] = "Cycle breathing", [6] = "Enraptured", [7] = "Neon", [8] = "Ambilight", [9] = "LED off"
    };

    public void Validate()
    {
        if (Version != 1 || string.IsNullOrWhiteSpace(Name) || Name.Length > 80 ||
            string.IsNullOrWhiteSpace(Description) || Description.Length > 500 ||
            !Modes.ContainsKey(Mode) || (Mode == 9 ? Record is not null : Record is not { Length: 25 }))
            throw new InvalidDataException("This lighting preset has an unsupported version or invalid metadata.");
        if (Record is { } record && (record[0] > 6 || record[1] > 7 || record[3] > 0x7f))
            throw new InvalidDataException("Lighting brightness, speed or color selection is outside the supported range.");
    }

    public static LightingScene Capture(ProfileSnapshot snapshot, string name, bool isOriginal = false)
    {
        var mode = (byte)(snapshot.LightHeader[0] & 0x3f);
        if (!Modes.ContainsKey(mode)) throw new InvalidDataException($"The keyboard uses an unknown lighting mode {mode}; preserve it in the recovery backup.");
        var scene = new LightingScene(Guid.NewGuid(), name, "Lighting settings captured from this onboard slot.", mode,
            mode == 9 ? null : snapshot.LightModes[mode - 1].ToArray(), IsOriginal: isOriginal);
        scene.Validate();
        return scene;
    }

    public LightingScene WithValues(byte brightness, byte speed, byte colorMask, IReadOnlyList<string> colors)
    {
        Validate();
        if (Mode == 9) throw new InvalidOperationException("The LED-off mode has no brightness, speed or color controls.");
        if (brightness > 6 || speed > 7 || colorMask > 0x7f || colors.Count != 7)
            throw new InvalidDataException("Choose brightness 0-6, speed 0-7, and up to seven palette colors.");
        var record = Record!.ToArray();
        record[0] = brightness;
        record[1] = speed;
        record[3] = colorMask;
        for (var index = 0; index < 7; index++)
        {
            if (!TryParseColor(colors[index], out var red, out var green, out var blue))
                throw new InvalidDataException($"Palette color {index + 1} is invalid.");
            record[4 + index * 3] = red;
            record[5 + index * 3] = green;
            record[6 + index * 3] = blue;
        }
        var scene = this with { Id = Guid.NewGuid(), Record = record, IsOriginal = false };
        scene.Validate();
        return scene;
    }

    public string[] GetColors()
    {
        if (Record is not { Length: 25 } record) return [];
        return Enumerable.Range(0, 7).Select(index =>
            $"#{record[4 + index * 3]:X2}{record[5 + index * 3]:X2}{record[6 + index * 3]:X2}").ToArray();
    }

    public static bool TryParseColor(string color, out byte red, out byte green, out byte blue)
    {
        red = green = blue = 0;
        if (color.Length != 7 || color[0] != '#') return false;
        if (!byte.TryParse(color.AsSpan(1, 2), System.Globalization.NumberStyles.HexNumber, null, out red) ||
            !byte.TryParse(color.AsSpan(3, 2), System.Globalization.NumberStyles.HexNumber, null, out green) ||
            !byte.TryParse(color.AsSpan(5, 2), System.Globalization.NumberStyles.HexNumber, null, out blue))
            return false;
        return true;
    }
}

public static partial class LightingGallery
{
    private static readonly ProfileSnapshot Factory = ActionCatalog.Factory();
    private static readonly string[] Names =
    [
        "Constant / Syntax Amber", "Flowing Water / Blue", "Mono Water / Ice",
        "Breathing / Calm", "Cycle Breathing", "Enraptured", "Neon Spectrum", "Ambilight"
    ];

    private static readonly string[] Descriptions =
    [
        "A warm constant-color starting point.", "A blue palette for the flowing-water firmware effect.",
        "A cool palette for the mono-water firmware effect.", "A restrained blue palette for breathing.",
        "A multicolor starting palette for cycle breathing.", "A multicolor starting palette for enraptured.",
        "A seven-color palette for the neon firmware effect.", "The factory-selected effect and record."
    ];

    public static LightingScene FactoryDefault { get; } =
        LightingScene.Capture(Factory, "Factory lighting", true) with
        {
            Id = new Guid("80ed98d4-0f65-45af-aa2c-46ea4f70bb06"),
            Description = "Factory-selected lighting mode and its settings.",
            IsOriginal = true
        };

    public static IReadOnlyList<LightingScene> All { get; } = Enumerable.Range(1, 8)
        .Select(index =>
        {
            var mode = (byte)index;
            var baseRecord = Factory.LightModes[index - 1].ToArray();
            var colors = Palette(index);
            for (var color = 0; color < 7; color++)
            {
                var (red, green, blue) = colors[color];
                baseRecord[4 + color * 3] = red;
                baseRecord[5 + color * 3] = green;
                baseRecord[6 + color * 3] = blue;
            }
            baseRecord[3] = (byte)(index is 1 or 4 ? 1 : 0x7f);
            var scene = new LightingScene(Guid.NewGuid(), Names[index - 1], Descriptions[index - 1],
                mode, baseRecord);
            scene.Validate();
            return scene;
        })
        .Append(new LightingScene(Guid.NewGuid(), "LED off", "Turns the lighting off for this onboard slot.", 9, null))
        .ToArray();

    // Themed looks generated from app/tools/lighting-looks.mjs.
    public static IReadOnlyList<LightingScene> Themes { get; } = ThemeData().Select(theme =>
    {
        var colors = theme.Colors.Select(hex =>
        {
            if (!LightingScene.TryParseColor(hex, out var red, out var green, out var blue))
                throw new InvalidDataException($"Theme color {hex} is invalid.");
            return (red, green, blue);
        }).ToArray();
        var record = Factory.LightModes[theme.Mode - 1].ToArray();
        record[0] = theme.Brightness;
        record[1] = theme.Speed;
        record[2] = theme.Direction;
        record[3] = (byte)(theme.Mode == 1 ? 1 : (1 << colors.Length) - 1);
        for (var index = 0; index < 7; index++)
        {
            var (red, green, blue) = index < colors.Length ? colors[index] : ((byte)0, (byte)0, (byte)0);
            record[4 + index * 3] = red;
            record[5 + index * 3] = green;
            record[6 + index * 3] = blue;
        }
        var scene = new LightingScene(Guid.NewGuid(), theme.Name, theme.About, theme.Mode, record);
        scene.Validate();
        return scene;
    }).ToArray();

    /// <summary>Every built-in scene: the firmware effects, the themed looks and the factory setting.</summary>
    public static IReadOnlyList<LightingScene> Catalog { get; } = All.Concat(Themes).Append(FactoryDefault).ToArray();

    private static (byte Red, byte Green, byte Blue)[] Palette(int mode) => mode switch
    {
        1 => [(255, 198, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0)],
        2 or 3 => [(22, 111, 190), (53, 190, 222), (11, 42, 91), (30, 78, 131), (70, 190, 220), (12, 72, 140), (30, 120, 200)],
        4 => [(48, 86, 155), (79, 159, 203), (11, 42, 91), (30, 78, 131), (70, 190, 220), (12, 72, 140), (30, 120, 200)],
        _ => [(255, 198, 0), (61, 190, 220), (228, 70, 109), (111, 91, 214), (255, 139, 43), (56, 184, 132), (235, 231, 217)]
    };
}
