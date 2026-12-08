namespace SyntaxKeyboard.Core;

public sealed record KeyDefinition(byte Usage, string Name, string Code);
public sealed record DeviceAction(string Name, string Group, byte[] Bytes);

public static partial class ActionCatalog
{
    // The profile a key action switches the pad to when pressed (next, previous, cycle or a fixed profile), or null.
    public static byte? ProfileAfter(ReadOnlySpan<byte> value, byte current)
    {
        if (value.Length < 3 || value[0] != 9) return null;
        return value[1] switch
        {
            1 or 2 or 3 => (byte)(1 - Math.Min(current, (byte)1)), // two profiles, so next, previous and cycle all wrap
            4 when value[2] <= 1 => value[2],
            _ => null
        };
    }

    public static string Describe(byte[] value)
    {
        if (value.All(b => b == 0)) return "Disabled";
        if (value[0] == 2) return Keys.FirstOrDefault(k => k.Usage == value[1])?.Name ?? $"Key 0x{value[1]:x2}";
        if (value[0] == 10) return $"Macro {value[2] + 1}";
        return Actions.FirstOrDefault(a => a.Bytes.SequenceEqual(value))?.Name ?? $"Unknown: {Convert.ToHexString(value)}";
    }

    public static MacroData Shortcut(byte usage, IEnumerable<byte> modifiers, int repeat = 1)
    {
        if (!Keys.Any(k => k.Usage == usage) || usage >= 0xe0) throw new ArgumentException("Select a non-modifier key.");
        var mods = modifiers.Distinct().Order().ToArray();
        if (mods.Any(m => m < 0xe0 || m > 0xe7)) throw new ArgumentException("Invalid shortcut modifier.");
        return new(CheckRepeat(repeat), EncodeEvents(ShortcutEvents(mods, usage, 10)));
    }

    // Types text on a US layout, the way the browser configurator's "Type text" tab does.
    public static MacroData TypeText(string text, int delay = 10, int repeat = 1)
    {
        text = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
        if (text.Length == 0) throw new ArgumentException("Enter the text to type.");
        if (delay is < 1 or > 1000) throw new ArgumentException("The delay between keys must be 1 to 1000 ms.");
        var events = new List<MacroEvent>();
        foreach (var ch in text)
        {
            if (!Typing.Keys.TryGetValue(ch, out var key)) throw new ArgumentException($"Can't type \u201c{Visible(ch)}\u201d (US keyboard layout only).");
            events.AddRange(ShortcutEvents(key.Shift ? [0xe1] : [], key.Usage, delay));
        }
        var bytes = EncodeEvents(events);
        if (bytes.Length > MacroData.MaxEventBytes)
            throw new ArgumentException($"That text is too long for one macro ({bytes.Length} of {MacroData.MaxEventBytes} bytes). Shorten it.");
        return new(CheckRepeat(repeat), bytes);
    }

    // Recognizes macros this app and the browser configurator create, so they can be edited as a shortcut or text.
    public static MacroInfo? ParseMacro(MacroData macro)
    {
        var events = DecodeEvents(macro.Events);
        if (events is null || events.Count == 0) return null;
        var repeat = Math.Max(1, (int)macro.Repeat);
        var downs = events.Where(e => !e.Up).ToArray();
        var keys = downs.Where(e => e.Usage < 0xe0).ToArray();
        if (keys.Length == 1)
        {
            var mods = downs.Where(e => e.Usage >= 0xe0).Select(e => e.Usage).ToArray();
            if (mods.All(m => m <= 0xe7) && mods.Distinct().Count() == mods.Length &&
                SameEvents(events, ShortcutEvents(mods, keys[0].Usage, events[0].Delay)))
                return new(MacroKind.Shortcut, keys[0].Usage, mods.Order().ToArray(), null, events[0].Delay, repeat);
        }
        var text = new System.Text.StringBuilder();
        var delay = events[0].Delay;
        for (var i = 0; i < events.Count;)
        {
            var shift = events[i].Usage == 0xe1 && !events[i].Up;
            var length = shift ? 4 : 2;
            if (i + length > events.Count) return null;
            var usage = events[i + (shift ? 1 : 0)].Usage;
            if (!SameEvents(events.Skip(i).Take(length).ToList(), ShortcutEvents(shift ? [0xe1] : [], usage, delay))) return null;
            if (!Typing.Chars.TryGetValue((usage, shift), out var ch)) return null;
            text.Append(ch);
            i += length;
        }
        return new(MacroKind.Text, 0, [], text.ToString(), delay, repeat);
    }

    public static string DescribeMacro(MacroData macro)
    {
        var info = ParseMacro(macro);
        var times = macro.Repeat > 1 ? $" \u00d7{macro.Repeat}" : "";
        if (info?.Kind == MacroKind.Shortcut)
            return string.Join("+", info.Modifiers.Select(ModifierName).Append(Keys.FirstOrDefault(k => k.Usage == info.Usage)?.Name ?? $"0x{info.Usage:x2}")) + times;
        if (info?.Kind == MacroKind.Text)
        {
            var text = string.Concat(info.Text!.Select(Visible));
            return $"Type \u201c{(text.Length > 24 ? text[..23] + "\u2026" : text)}\u201d{times}";
        }
        return $"Stored macro ({macro.Events.Length} bytes)";
    }

    public static string ModifierName(byte modifier) => ((modifier - 0xe0) % 4) switch { 0 => "Ctrl", 1 => "Shift", 2 => "Alt/Option", _ => "Win/Cmd" };

    // Event stream: [usage, (up ? 0x80 : 0) | delay] for delays up to 126 ms, otherwise
    // [usage, up ? 0xff : 0x7f, 0xff, d0, d1, d2] with d = delay - 0x7f. Usages 0xfb..0xfe are mouse events.
    public static byte[] EncodeEvents(IEnumerable<MacroEvent> events)
    {
        var bytes = new List<byte>();
        foreach (var e in events)
        {
            if (e.Delay < 0) throw new ArgumentException("Macro delays cannot be negative.");
            if (e.Delay < 0x7f) bytes.AddRange([e.Usage, (byte)((e.Up ? 0x80 : 0) | e.Delay)]);
            else
            {
                var x = e.Delay - 0x7f;
                bytes.AddRange([e.Usage, (byte)(e.Up ? 0xff : 0x7f), 0xff, (byte)x, (byte)(x >> 8), (byte)(x >> 16)]);
            }
        }
        return bytes.ToArray();
    }

    // Returns null for mouse events or a truncated stream, which only the vendor app or browser can show.
    public static IReadOnlyList<MacroEvent>? DecodeEvents(byte[] bytes)
    {
        var events = new List<MacroEvent>();
        for (var i = 0; i < bytes.Length;)
        {
            if (bytes[i] >= 0xfb || i + 1 >= bytes.Length) return null;
            var b = bytes[i + 1];
            if ((b & 0x7f) == 0x7f && i + 2 < bytes.Length && bytes[i + 2] == 0xff)
            {
                if (i + 5 >= bytes.Length) return null;
                events.Add(new(bytes[i], (b & 0x80) != 0, (bytes[i + 3] | bytes[i + 4] << 8 | bytes[i + 5] << 16) + 0x7f));
                i += 6;
            }
            else
            {
                events.Add(new(bytes[i], (b & 0x80) != 0, b & 0x7f));
                i += 2;
            }
        }
        return events;
    }

    private static List<MacroEvent> ShortcutEvents(IReadOnlyList<byte> mods, byte usage, int delay)
    {
        var events = mods.Select(m => new MacroEvent(m, false, delay)).ToList();
        events.Add(new(usage, false, delay));
        events.Add(new(usage, true, delay));
        events.AddRange(mods.Reverse().Select(m => new MacroEvent(m, true, delay)));
        return events;
    }

    private static bool SameEvents(IReadOnlyList<MacroEvent> a, IReadOnlyList<MacroEvent> b) => a.Count == b.Count && a.SequenceEqual(b);

    private static ushort CheckRepeat(int repeat) =>
        repeat is >= 1 and <= 255 ? (ushort)repeat : throw new ArgumentException("Repeat must be 1 to 255 times.");

    private static string Visible(char ch) => ch switch { '\n' => "\u21b5", '\t' => "\u21e5", _ => ch.ToString() };

    // US-layout typing tables. Nested so they're built on first use, after the generated Keys table exists.
    private static class Typing
    {
        public static readonly Dictionary<char, (byte Usage, bool Shift)> Keys = Build();
        public static readonly Dictionary<(byte, bool), char> Chars = Keys.ToDictionary(p => p.Value, p => p.Key);

        private static Dictionary<char, (byte, bool)> Build()
        {
            var map = new Dictionary<char, (byte, bool)>();
            foreach (var key in ActionCatalog.Keys.Where(k => k.Usage < 0x39 && k.Name.Length == 1))
            {
                var ch = key.Name[0];
                map[char.ToLowerInvariant(ch)] = (key.Usage, false);
                if (ch is >= 'A' and <= 'Z') map[ch] = (key.Usage, true);
            }
            map[' '] = (0x2c, false);
            map['\n'] = (0x28, false);
            map['\t'] = (0x2b, false);
            const string shifted = "!1@2#3$4%5^6&7*8(9)0_-+={[}]|\\:;\"'~`<,>.?/";
            for (var i = 0; i < shifted.Length; i += 2) map[shifted[i]] = (map[shifted[i + 1]].Item1, true);
            return map;
        }
    }
}

public enum MacroKind { Shortcut, Text }

public sealed record MacroEvent(byte Usage, bool Up, int Delay);

public sealed record MacroInfo(MacroKind Kind, byte Usage, byte[] Modifiers, string? Text, int Delay, int Repeat);
