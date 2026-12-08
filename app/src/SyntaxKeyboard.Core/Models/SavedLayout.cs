namespace SyntaxKeyboard.Core;

public sealed record LayoutMapping(int Index, bool IsEncoder, string Label, byte[] Action, MacroData? Macro = null)
{
    public Control Control => Control.All.Single(c => c.Index == Index && c.IsEncoder == IsEncoder);
    public string Summary => Macro is null ? ActionCatalog.Describe(Action) : ActionCatalog.DescribeMacro(Macro);
}

public sealed record SavedLayout(Guid Id, string Name, string Platform, string Description, string? Source,
    bool RequiresSetup, LayoutMapping[] Mappings, int Version = 1, bool IsOriginal = false, LightingScene? Lighting = null)
{
    public void Validate()
    {
        if (Version != 1 || string.IsNullOrWhiteSpace(Name) || Name.Length > 80 ||
            Platform is not ("Windows" or "macOS" or "Any") || Mappings is null || Mappings.Length < 1 || Mappings.Length > Control.All.Length || Mappings.Any(m => m is null))
            throw new InvalidDataException("This layout has an unsupported version or invalid metadata.");
        if (Mappings.DistinctBy(m => (m.Index, m.IsEncoder)).Count() != Mappings.Length)
            throw new InvalidDataException("The layout contains duplicate control mappings.");
        if (Source is not null && (!Uri.TryCreate(Source, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidDataException("A profile reference must be an HTTPS documentation link.");
        Lighting?.Validate();
        foreach (var mapping in Mappings)
        {
            if (!Control.All.Any(c => c.Index == mapping.Index && c.IsEncoder == mapping.IsEncoder) ||
                mapping.Action is not { Length: 4 } || string.IsNullOrWhiteSpace(mapping.Label))
                throw new InvalidDataException("The layout contains an invalid control or action.");
            if (mapping.IsEncoder && (mapping.Macro is not null || mapping.Action[0] == 10))
                throw new InvalidDataException("Encoder turns cannot use macros.");
            if ((mapping.Action[0] == 10) != (mapping.Macro is not null))
                throw new InvalidDataException("The layout has an incomplete macro mapping.");
            if (mapping.Macro is not null) _ = mapping.Macro.Encode();
        }
    }

    /// <summary>True when loading this layout would leave the slot's mappings, macros and attached lighting unchanged.</summary>
    public bool Matches(ProfileSnapshot snapshot)
    {
        foreach (var mapping in Mappings)
        {
            var action = snapshot.Action(mapping.Control);
            if (mapping.Macro is { } macro)
            {
                if (action is not [10, 0, < 16, 0] || !snapshot.Macros[action[2]].Encode().SequenceEqual(macro.Encode())) return false;
            }
            else if (!action.SequenceEqual(mapping.Action)) return false;
        }
        return Lighting is null || Lighting.MatchesPad(snapshot);
    }

    public static SavedLayout Capture(ProfileSnapshot snapshot, string name, string platform, LightingScene? lighting = null)
    {
        var mappings = Control.All.Select(c =>
        {
            var action = snapshot.Action(c);
            MacroData? macro = null;
            if (action[0] == 10)
            {
                if (action[2] >= 16) throw new InvalidDataException("The keyboard contains an invalid macro reference.");
                var existing = snapshot.Macros[action[2]];
                macro = new(existing.Repeat, existing.Events.ToArray());
            }
            return new LayoutMapping(c.Index, c.IsEncoder, ActionCatalog.Describe(action), action, macro);
        }).ToArray();
        var layout = new SavedLayout(Guid.NewGuid(), name.Trim(), platform, "Your saved mappings. Lighting is kept as-is unless this profile has a lighting preset attached.", null, false, mappings, Lighting: lighting);
        layout.Validate();
        return layout;
    }
}

/// <summary>The saved profile an onboard slot holds. Edited means the slot no longer matches the profile last loaded into it.</summary>
public sealed record SlotProfile(SavedLayout? Profile, bool Edited)
{
    public static SlotProfile Identify(ProfileSnapshot snapshot, IEnumerable<SavedLayout> profiles, Guid? lastLoaded)
    {
        var all = profiles.ToArray();
        var matches = all.Where(p => p.Matches(snapshot)).ToArray();
        var match = matches.FirstOrDefault(p => p.Id == lastLoaded)
            ?? matches.FirstOrDefault(p => !p.IsOriginal) ?? matches.FirstOrDefault();
        if (match is not null) return new(match, false);
        var last = all.FirstOrDefault(p => p.Id == lastLoaded);
        return new(last, last is not null);
    }
}
