namespace SyntaxKeyboard.Core;

/// <summary>
/// The 25-byte per-mode lighting record: [speed 0-7, direction (0 forward, 1 reverse), brightness 0-5 stored
/// inverted (0 = brightest), color-enable mask (7 bits), 7 × (R,G,B)]. Layout from syntaxfm/keyboard#11 and #12;
/// the factory records (04 00 00 …) read as speed 4, forward, brightest.
/// </summary>
public static class LightingRecord
{
    public const int SpeedByte = 0, DirectionByte = 1, BrightnessByte = 2, ColorMaskByte = 3;
    public const byte MaxSpeed = 7, MaxBrightness = 5;

    /// <summary>Brightness on the app's scale, 0 (dimmest) to 5 (brightest).</summary>
    public static byte Brightness(byte[] record) => (byte)(MaxBrightness - Math.Min(record[BrightnessByte], MaxBrightness));
    public static byte Speed(byte[] record) => record[SpeedByte];
    public static bool Reverse(byte[] record) => record[DirectionByte] == 1;

    /// <summary>A copy of <paramref name="template"/> with the given settings; colors that don't parse keep the template's.</summary>
    public static byte[] Compose(byte[] template, byte brightness, byte speed, bool reverse, byte colorMask, IReadOnlyList<string> colors)
    {
        var record = template.ToArray();
        record[SpeedByte] = speed;
        record[DirectionByte] = (byte)(reverse ? 1 : 0);
        record[BrightnessByte] = (byte)(MaxBrightness - Math.Min(brightness, MaxBrightness));
        record[ColorMaskByte] = colorMask;
        for (var index = 0; index < Math.Min(7, colors.Count); index++)
        {
            if (!LightingScene.TryParseColor(colors[index], out var red, out var green, out var blue)) continue;
            record[4 + index * 3] = red;
            record[5 + index * 3] = green;
            record[6 + index * 3] = blue;
        }
        return record;
    }
}

public sealed record LightingScene(Guid Id, string Name, string Description, byte Mode, byte[]? Record,
    int Version = 1, bool IsOriginal = false)
{
    public static bool UsesColorPalette(byte mode) => mode is 1 or 2 or 4 or 5 or 6;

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
        if (Record is { } record && (record[LightingRecord.SpeedByte] > LightingRecord.MaxSpeed ||
            record[LightingRecord.BrightnessByte] > LightingRecord.MaxBrightness || record[LightingRecord.ColorMaskByte] > 0x7f))
            throw new InvalidDataException("Lighting brightness, speed or color selection is outside the supported range.");
    }

    /// <summary>
    /// The scene as it should be written to the pad. Before the record layout was corrected, the app stored its speed
    /// in the direction byte; the firmware doesn't run flowing effects with a direction other than 0 or 1, so those
    /// values become forward (the app never offered reverse then).
    /// </summary>
    public LightingScene ForPad()
    {
        if (Record is not { Length: 25 } record || record[LightingRecord.DirectionByte] <= 1) return this;
        var repaired = record.ToArray();
        repaired[LightingRecord.DirectionByte] = 0;
        return this with { Record = repaired };
    }

    /// <summary>True when the slot already shows this scene: the header selects its mode and the mode record holds its settings.</summary>
    public bool MatchesPad(ProfileSnapshot snapshot)
    {
        var scene = ForPad();
        return (snapshot.LightHeader[0] & 0x3f) == scene.Mode &&
            (scene.Mode == 9 || snapshot.LightModes[scene.Mode - 1].SequenceEqual(scene.Record!));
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

    /// <param name="brightness">0 (dimmest) to 5 (brightest).</param>
    public LightingScene WithValues(byte brightness, byte speed, bool reverse, byte colorMask, IReadOnlyList<string> colors)
    {
        Validate();
        if (Mode == 9) throw new InvalidOperationException("The LED-off mode has no brightness, speed or color controls.");
        if (brightness > LightingRecord.MaxBrightness || speed > LightingRecord.MaxSpeed || colorMask > 0x7f || colors.Count != 7)
            throw new InvalidDataException("Choose brightness 0-5, speed 0-7, and up to seven palette colors.");
        for (var index = 0; index < 7; index++)
            if (!TryParseColor(colors[index], out _, out _, out _))
                throw new InvalidDataException($"Palette color {index + 1} is invalid.");
        var record = LightingRecord.Compose(Record!, brightness, speed, reverse, colorMask, colors);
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
        "Constant / Syntax Amber", "Flowing Water / Blue", "Mono Water / Spectrum",
        "Breathing / Calm", "Cycle Breathing", "Enraptured", "Neon / Spectrum", "Ambilight / Spectrum"
    ];

    private static readonly string[] Descriptions =
    [
        "A warm constant-color starting point.",
        "A blue palette for the firmware's key-by-key fill and reverse-clear effect.",
        "The firmware generates a moving spectrum; saved palette colors are ignored.",
        "A restrained blue palette for breathing.",
        "A multicolor starting palette for cycle breathing.", "A multicolor starting palette for enraptured.",
        "The firmware generates its own color transitions; saved palette colors are ignored.",
        "The firmware generates its own color wash; saved palette colors are ignored."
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
            baseRecord[3] = (byte)(index is 1 or 4 ? 1 : LightingScene.UsesColorPalette(mode) ? 0x7f : 0);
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
        var palette = theme.Colors.Concat(Enumerable.Repeat("#000000", 7 - colors.Length)).ToArray();
        var record = LightingRecord.Compose(Factory.LightModes[theme.Mode - 1], theme.Brightness, theme.Speed,
            theme.Direction == 1, (byte)(theme.Mode == 1 ? 1 : (1 << colors.Length) - 1), palette);
        var scene = new LightingScene(Guid.NewGuid(), theme.Name, theme.About, theme.Mode, record);
        scene.Validate();
        return scene;
    }).ToArray();

    /// <summary>Every built-in scene: the firmware effects, the themed looks and the factory setting.</summary>
    public static IReadOnlyList<LightingScene> Catalog { get; } = All.Concat(Themes).Append(FactoryDefault).ToArray();

    private static (byte Red, byte Green, byte Blue)[] Palette(int mode) => mode switch
    {
        1 => [(255, 198, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0)],
        2 => [(22, 111, 190), (53, 190, 222), (11, 42, 91), (30, 78, 131), (70, 190, 220), (12, 72, 140), (30, 120, 200)],
        3 or 7 or 8 => [(0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0)],
        4 => [(48, 86, 155), (79, 159, 203), (11, 42, 91), (30, 78, 131), (70, 190, 220), (12, 72, 140), (30, 120, 200)],
        _ => [(255, 198, 0), (61, 190, 220), (228, 70, 109), (111, 91, 214), (255, 139, 43), (56, 184, 132), (235, 231, 217)]
    };
}
