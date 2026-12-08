namespace SyntaxKeyboard.Core;

/// <summary>An editable copy of one control's action, shared by the pad editor and the saved-profile editor.</summary>
public sealed class ActionDraft
{
    public static readonly (string Value, string Label)[] AllKinds =
        [("key", "Key"), ("shortcut", "Shortcut"), ("text", "Type text"), ("special", "Media & more"), ("none", "Disable")];

    private byte[] originalAction = new byte[4];
    private MacroData? originalMacro;

    public string Kind { get; set; } = "key";
    public string LoadedKind { get; private set; } = "key";
    public bool IsEncoder { get; private set; }
    public byte Usage { get; set; } = 4;
    public int Special { get; set; }
    public HashSet<byte> Modifiers { get; } = [];
    public string Text { get; set; } = "";
    public int TextDelay { get; set; } = 10;
    public int Repeat { get; set; } = 1;
    // Increases on every load so editors can reset transient state such as key capture.
    public int Revision { get; private set; }
    // True after an edit since the last load. Choosing "Keep as is" reloads and clears it.
    public bool Modified { get; private set; }

    public void MarkModified() => Modified = true;

    public void Load(byte[] action, MacroData? macro, bool isEncoder)
    {
        originalAction = action.ToArray();
        originalMacro = macro;
        IsEncoder = isEncoder;
        Usage = action[0] == 2 ? action[1] : (byte)4;
        Special = Array.FindIndex(ActionCatalog.Actions, a => a.Bytes.SequenceEqual(action));
        Kind = action.All(b => b == 0) ? "none" : action[0] == 2 ? "key" : Special >= 0 ? "special" : "preserve";
        Special = Math.Max(0, Special);
        Modifiers.Clear();
        Text = ""; TextDelay = 10; Repeat = 1;
        if (!isEncoder && action[0] == 10 && macro is not null && ActionCatalog.ParseMacro(macro) is { } info)
        {
            Repeat = Math.Clamp(info.Repeat, 1, 255);
            if (info.Kind == MacroKind.Shortcut)
            {
                Kind = "shortcut"; Usage = info.Usage;
                Modifiers.UnionWith(info.Modifiers.Select(m => (byte)(0xe0 + (m - 0xe0) % 4)));
            }
            else
            {
                Kind = "text"; Text = info.Text!; TextDelay = Math.Clamp(info.Delay, 1, 1000);
            }
        }
        LoadedKind = Kind;
        Modified = false;
        Revision++;
    }

    public void Reset() => Load(originalAction, originalMacro, IsEncoder);

    public IEnumerable<(string Value, string Label)> KindOptions =>
        AllKinds.Where(k => !IsEncoder || k.Value is not ("shortcut" or "text"))
            .Concat(LoadedKind == "preserve" ? [("preserve", "Keep as is")] : Array.Empty<(string, string)>());

    // Choosing "Keep as is" restores the loaded bytes.
    public void ChangeKind(string value)
    {
        if (value == "preserve") { Reset(); return; }
        Kind = value;
        if (Kind == "shortcut" && Usage >= 0xe0) Usage = 4;
    }

    public MacroData? BuildMacro() => Kind switch
    {
        "shortcut" => ActionCatalog.Shortcut(Usage, Modifiers, Repeat),
        "text" => ActionCatalog.TypeText(Text, TextDelay, Repeat),
        _ => null
    };

    public string? Problem
    {
        get
        {
            try { _ = BuildMacro(); return null; }
            catch (ArgumentException ex) { return ex.Message; }
        }
    }

    public int? MacroBytes
    {
        get
        {
            try { return BuildMacro()?.Events.Length; }
            catch (ArgumentException) { return null; }
        }
    }

    /// <summary>The direct action bytes for the pad. Shortcuts and text return zeros; the session assigns their macro slot.</summary>
    public byte[] BuildAction() => Kind switch
    {
        "key" => [2, Usage, 0, 0],
        "special" => ActionCatalog.Actions[Special].Bytes.ToArray(),
        "none" or "shortcut" or "text" => new byte[4],
        _ => throw new InvalidOperationException("Choose a replacement action first.")
    };

    /// <summary>The mapping for a saved profile, where macros use the placeholder action 0a 00 00 00 until loaded.</summary>
    public (byte[] Action, MacroData? Macro) BuildMapping()
    {
        if (Kind == "preserve") return (originalAction.ToArray(), originalMacro);
        MacroData? macro;
        try { macro = BuildMacro(); }
        catch (ArgumentException ex) { throw new InvalidOperationException(ex.Message, ex); }
        return macro is null ? (BuildAction(), null) : ([10, 0, 0, 0], macro);
    }

    /// <summary>A short description of the draft, used as the default purpose of a mapping.</summary>
    public string Describe()
    {
        var (action, macro) = Kind == "preserve" ? (originalAction, originalMacro) : (BuildAction(), Problem is null ? BuildMacro() : null);
        if (Kind is "shortcut" or "text" && macro is null) return Kind == "text" ? "Type text" : "Shortcut";
        return macro is null ? ActionCatalog.Describe(action) : ActionCatalog.DescribeMacro(macro);
    }
}
