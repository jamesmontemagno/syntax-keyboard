namespace SyntaxKeyboard.Core;

public sealed record KeyDefinition(byte Usage, string Name, string Code);
public sealed record DeviceAction(string Name, string Group, byte[] Bytes);

public static partial class ActionCatalog
{
    public static string Describe(byte[] value)
    {
        if (value.All(b => b == 0)) return "Disabled";
        if (value[0] == 2) return Keys.FirstOrDefault(k => k.Usage == value[1])?.Name ?? $"Key 0x{value[1]:x2}";
        if (value[0] == 10) return $"Macro {value[2] + 1}";
        return Actions.FirstOrDefault(a => a.Bytes.SequenceEqual(value))?.Name ?? $"Unknown: {Convert.ToHexString(value)}";
    }

    public static MacroData Shortcut(byte usage, IEnumerable<byte> modifiers)
    {
        if (!Keys.Any(k => k.Usage == usage) || usage >= 0xe0) throw new ArgumentException("Select a non-modifier key.");
        var mods = modifiers.Distinct().Order().ToArray();
        if (mods.Any(m => m < 0xe0 || m > 0xe7)) throw new ArgumentException("Invalid shortcut modifier.");
        var events = new List<byte>();
        foreach (var m in mods) events.AddRange([m, 10]);
        events.AddRange([usage, 10, usage, 0x8a]);
        foreach (var m in mods.Reverse()) events.AddRange([m, 0x8a]);
        return new(1, events.ToArray());
    }

    public static string DescribeMacro(MacroData macro)
    {
        var events = macro.Events;
        if (macro.Repeat != 1 || events.Length < 4 || events.Length % 2 != 0)
            return $"Stored macro ({events.Length} bytes)";
        var modifiers = new List<byte>();
        var offset = 0;
        while (offset + 1 < events.Length && events[offset] is >= 0xe0 and <= 0xe7 && events[offset + 1] < 0x7f)
        {
            modifiers.Add(events[offset]);
            offset += 2;
        }
        if (offset + 3 >= events.Length) return $"Stored macro ({events.Length} bytes)";
        var key = events[offset];
        var expectedLength = (modifiers.Count * 2 + 2) * 2;
        if (events.Length != expectedLength || events[offset + 1] >= 0x7f || events[offset + 2] != key ||
            events[offset + 3] < 0x80 || events[offset + 3] == 0xff)
            return $"Stored macro ({events.Length} bytes)";
        var remaining = offset + 4;
        foreach (var modifier in modifiers.AsEnumerable().Reverse())
        {
            if (events[remaining] != modifier || events[remaining + 1] < 0x80 || events[remaining + 1] == 0xff)
                return $"Stored macro ({events.Length} bytes)";
            remaining += 2;
        }
        var labels = modifiers.Select(m => m switch { 0xe0 or 0xe4 => "Ctrl", 0xe1 or 0xe5 => "Shift", 0xe2 or 0xe6 => "Alt/Option", _ => "Win/Cmd" });
        return string.Join("+", labels.Append(Keys.FirstOrDefault(k => k.Usage == key)?.Name ?? $"0x{key:x2}"));
    }
}
