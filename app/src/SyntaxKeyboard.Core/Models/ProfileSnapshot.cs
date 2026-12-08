using System.Text.Json;

namespace SyntaxKeyboard.Core;

public sealed record MacroData(ushort Repeat, byte[] Events)
{
    public const int MaxEventBytes = 508;

    public byte[] Encode()
    {
        if (Events is null || Events.Length > MaxEventBytes) throw new InvalidDataException($"A macro must contain at most {MaxEventBytes} event bytes.");
        return [(byte)Repeat, (byte)(Repeat >> 8), (byte)Events.Length, (byte)(Events.Length >> 8), .. Events];
    }
}

public sealed record ProfileSnapshot(
    string Firmware, string Board, byte Profile, byte[] Keys, byte[][] Knob,
    MacroData[] Macros, byte[] LightHeader, byte[][] LightModes, ushort SleepSeconds)
{
    public byte[] Action(Control control) => control.IsEncoder
        ? Knob[0].AsSpan(control.Index * 4, 4).ToArray()
        : Keys.AsSpan(control.Index * 4, 4).ToArray();

    /// <param name="keycaps">Optional display-only keycaps (the browser configurator's <c>keycaps</c> field). Version-1 readers ignore it.</param>
    public string ToBackupJson(IReadOnlyDictionary<int, Keycap>? keycaps = null)
    {
        var backup = JsonSerializer.SerializeToNode(new
        {
            format = "w909-backup",
            version = 1,
            savedAt = DateTimeOffset.UtcNow.ToString("O"),
            firmware = Firmware,
            board = Board,
            profile = Profile + 1,
            keys = Hex(Keys),
            knob = Knob.Select(Hex).ToArray(),
            lighting = new { header = Hex(LightHeader), modes = LightModes.Select((m, i) => (m, i)).ToDictionary(x => (x.i + 1).ToString(), x => Hex(x.m)) },
            macros = Macros.Select((m, i) => (m, i)).Where(x => x.m.Events.Length > 0)
                .ToDictionary(x => x.i.ToString(), x => new { repeat = x.m.Repeat, events = Hex(x.m.Events) }),
            sleepSeconds = SleepSeconds
        })!.AsObject();
        if (keycaps is not null) backup["keycaps"] = Keycaps.ToJson(keycaps);
        return backup.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static string Hex(byte[] value) => Convert.ToHexString(value).ToLowerInvariant();
}

public sealed record Control(int Index, string Legend, string Name, int Row, double Width = 1, string Color = "dark", bool IsEncoder = false)
{
    public static readonly Control[] All =
    [
        new(40, "1", "Key 1", 0, Color: "orange"), new(32, "2", "Key 2", 0), new(24, "3", "Key 3", 0),
        new(16, "4", "Key 4", 0), new(8, "5", "Key 5", 0, Color: "light"), new(0, "6", "Key 6", 0, Color: "light"),
        new(41, "7", "Key 7", 1), new(33, "8", "Key 8", 1), new(25, "9", "Key 9", 1, Color: "light"),
        new(17, "0", "Key 0", 1, Color: "light"), new(9, ".", "Decimal key", 1, Color: "light"),
        new(1, "ENTER", "Enter", 1, 2, "orange"), new(10, "-", "Minus", 2, 1.25, "orange"),
        new(18, "+", "Plus", 2, 1.25), new(26, "SPACE", "Space", 2, 2.75),
        new(34, "PRESS", "Knob press", 3, Color: "orange"), new(0, "LEFT", "Knob turn left", 3, IsEncoder: true),
        new(1, "RIGHT", "Knob turn right", 3, IsEncoder: true),
        new(74, "UP", "Joystick up", 4), new(50, "LEFT", "Joystick left", 4),
        new(42, "PRESS", "Joystick press", 4, Color: "orange"), new(58, "RIGHT", "Joystick right", 4), new(66, "DOWN", "Joystick down", 4),
        // The small switch on the underside (factory: LED mode cycle). Matrix stream confirmed: knob press 34, this switch 2.
        new(2, "RGB", "RGB switch", 5)
    ];
}
