using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SyntaxKeyboard.Core;

/// <summary>A changed keycap: only the fields that differ from the factory cap. Color is a preset name or "#rrggbb".</summary>
public sealed record Keycap(string? Legend = null, string? Color = null);

public sealed record KeycapPaint(string Base, string Ink);

public sealed record SpareCap(string Name, string Legend, string Color);

/// <summary>
/// Legends and colors for swapped caps (port of the browser configurator's w909-keycaps.js). Display only: the pad has
/// nowhere to store keycaps, so they are kept on this computer and in recovery backups as { [matrix index]: { legend?, color? } }.
/// </summary>
public static partial class Keycaps
{
    public const int MaxLegend = 8;
    public const string InkDark = "#2b2b2b", InkLight = "#f3f3f3";

    // Real keycap colors and legend ink. "syntax" is the black cap with the yellow logo print, "shipit" the white cap with red print.
    public static readonly IReadOnlyDictionary<string, KeycapPaint> Presets = new Dictionary<string, KeycapPaint>
    {
        ["orange"] = new("#e07c12", "#4f3c2c"),
        ["dark"] = new("#252629", "#f3f3f3"),
        ["light"] = new("#8c8d90", "#ffffff"),
        ["black"] = new("#1e1c1b", "#ffffff"),
        ["white"] = new("#ecebe8", InkDark),
        ["yellow"] = new("#f0b548", InkDark),
        ["red"] = new("#d7362b", "#ffffff"),
        ["green"] = new("#7cc35b", InkDark),
        ["syntax"] = new("#1e1c1b", "#fabf46"),
        ["shipit"] = new("#ecebe8", "#e0452b"),
    };

    // The colors the pad ships with; app.css styles these.
    public static readonly string[] Shipped = ["orange", "dark", "light"];
    // Editor swatches. "syntax" and "shipit" only come with their own spare caps.
    public static readonly string[] Swatches = ["orange", "dark", "light", "black", "white", "yellow", "red", "green"];
    public static readonly SpareCap[] Spares =
    [
        new("Syntax.", "Syntax.", "syntax"), new("Ship it!", "SHIP IT!", "shipit"), new("Escape", "\u238b", "green"),
        new("A", "A", "yellow"), new("E", "E", "yellow"), new("H", "H", "yellow"), new("M", "M", "yellow"),
        new("N", "N", "black"), new("R", "R", "red"), new("S", "S", "white"),
    ];

    /// <summary>The 15 keys with printed caps; the knob, joystick and underside switch can't be swapped.</summary>
    public static readonly Control[] Keys = Control.All.Where(c => !c.IsEncoder && c.Row < 3).ToArray();

    public static Control? KeyAt(int index) => Keys.FirstOrDefault(k => k.Index == index);

    // Encoders reuse matrix numbers 0 and 1, so check the control, not just its index.
    public static bool IsKey(Control control) => !control.IsEncoder && KeyAt(control.Index) is not null;

    public static bool IsColor(string? color) => color is not null && (Presets.ContainsKey(color) || Hex().IsMatch(color));

    /// <summary>Base and ink for a preset name or "#rrggbb"; for a custom color the ink is whichever legend color reads better.</summary>
    public static KeycapPaint Paint(string? color)
    {
        if (color is not null && Presets.TryGetValue(color, out var preset)) return preset;
        if (color is null || !Hex().IsMatch(color)) return Presets["dark"];
        var hex = color.ToLowerInvariant();
        var l = Luminance(hex);
        return new(hex, Contrast(l, Luminance(InkDark)) >= Contrast(l, Luminance(InkLight)) ? InkDark : InkLight);
    }

    /// <summary>Trimmed and cut to <see cref="MaxLegend"/> code points, so an emoji counts once.</summary>
    public static string FitLegend(string legend) => string.Concat(legend.Trim().EnumerateRunes().Take(MaxLegend));

    public static int LegendLength(string legend) => legend.EnumerateRunes().Count();

    /// <summary>The factory cap with any change on top.</summary>
    public static (string Legend, string Color) Resolve(Control key, Keycap? custom) =>
        (custom?.Legend ?? key.Legend, custom?.Color ?? key.Color);

    /// <summary>The change to store for a cap, without fields that match the factory cap once cleaned; null if nothing differs.</summary>
    public static Keycap? Override(Control key, Keycap cap)
    {
        var cleaned = CleanOne(cap);
        if (cleaned is null) return null;
        var legend = cleaned.Legend == key.Legend ? null : cleaned.Legend;
        var color = cleaned.Color == key.Color ? null : cleaned.Color;
        return legend is null && color is null ? null : new(legend, color);
    }

    /// <summary>Which editor swatch a color selects: its name, "any" for a custom hex, or null for spare-cap-only colors.</summary>
    public static string? SwatchFor(string color) => Swatches.Contains(color) ? color : Hex().IsMatch(color) ? "any" : null;

    /// <summary>Keeps well-formed entries for the 15 keys. Data from disk or a backup file is untrusted.</summary>
    public static IReadOnlyDictionary<int, Keycap> Clean(IEnumerable<KeyValuePair<int, Keycap>>? raw)
    {
        var caps = new SortedDictionary<int, Keycap>();
        if (raw is null) return caps;
        foreach (var (index, cap) in raw)
            if (KeyAt(index) is not null && CleanOne(cap) is { } cleaned) caps[index] = cleaned;
        return caps;
    }

    public static IReadOnlyDictionary<int, Keycap> Parse(JsonNode? node)
    {
        if (node is not JsonObject caps) return Clean(null);
        var raw = new List<KeyValuePair<int, Keycap>>();
        foreach (var (key, value) in caps)
        {
            if (!int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var index) || value is not JsonObject cap) continue;
            raw.Add(new(index, new(Text(cap["legend"]), Text(cap["color"]))));
        }
        return Clean(raw);

        static string? Text(JsonNode? value) => value is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    }

    public static JsonObject ToJson(IReadOnlyDictionary<int, Keycap> caps)
    {
        var json = new JsonObject();
        foreach (var (index, cap) in caps)
        {
            var entry = new JsonObject();
            if (cap.Legend is not null) entry["legend"] = cap.Legend;
            if (cap.Color is not null) entry["color"] = cap.Color;
            json[index.ToString(CultureInfo.InvariantCulture)] = entry;
        }
        return json;
    }

    /// <summary>A darker shade for the cap's side, mixed toward black.</summary>
    public static string Shade(string hex, double amount)
    {
        var rgb = Convert.FromHexString(hex.AsSpan(1));
        var sb = new StringBuilder("#");
        foreach (var c in rgb) sb.Append(((byte)Math.Round(c * (1 - amount))).ToString("x2", CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    private static Keycap? CleanOne(Keycap? cap)
    {
        if (cap is null) return null;
        var legend = cap.Legend is null ? null : FitLegend(cap.Legend);
        var color = IsColor(cap.Color) ? (Hex().IsMatch(cap.Color!) ? cap.Color!.ToLowerInvariant() : cap.Color) : null;
        return legend is null && color is null ? null : new(legend, color);
    }

    // WCAG relative luminance of "#rrggbb".
    private static double Luminance(string hex)
    {
        var rgb = Convert.FromHexString(hex.AsSpan(1));
        double Channel(byte value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(rgb[0]) + 0.7152 * Channel(rgb[1]) + 0.0722 * Channel(rgb[2]);
    }

    private static double Contrast(double a, double b) => (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex Hex();
}

/// <summary>Keycaps.json in the app's data folder. Unreadable files fall back to the factory caps and are replaced on the next change.</summary>
public sealed class KeycapStore(string path)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private Task? loading;

    public IReadOnlyDictionary<int, Keycap> Current { get; private set; } = Keycaps.Clean(null);
    public event Action? Changed;

    public Task LoadAsync() => loading ??= ReadAsync();

    public (string Legend, string Color) Resolve(Control key) =>
        Keycaps.IsKey(key) ? Keycaps.Resolve(key, Current.GetValueOrDefault(key.Index)) : (key.Legend, key.Color);

    public bool IsCustom(Control key) => Keycaps.IsKey(key) && Current.ContainsKey(key.Index);

    /// <summary>Changes one cap; <paramref name="patch"/> fields override the current cap, and null puts the factory cap back.</summary>
    public async Task SetAsync(Control key, Keycap? patch)
    {
        if (!Keycaps.IsKey(key)) throw new ArgumentException($"{key.Name} has no swappable keycap.", nameof(key));
        await LoadAsync();
        await gate.WaitAsync();
        try
        {
            var current = Current.GetValueOrDefault(key.Index);
            var merged = patch is null ? null : Keycaps.Override(key, new(patch.Legend ?? current?.Legend, patch.Color ?? current?.Color));
            var next = new SortedDictionary<int, Keycap>(Current.ToDictionary());
            if (merged is null) next.Remove(key.Index); else next[key.Index] = merged;
            Current = next;
            Changed?.Invoke();
            await JsonFile.WriteAsync(path, Keycaps.ToJson(Current));
        }
        finally { gate.Release(); }
    }

    private async Task ReadAsync()
    {
        if (!File.Exists(path)) return;
        try
        {
            Current = Keycaps.Parse(JsonNode.Parse(await File.ReadAllTextAsync(path)));
            Changed?.Invoke();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { }
    }
}
