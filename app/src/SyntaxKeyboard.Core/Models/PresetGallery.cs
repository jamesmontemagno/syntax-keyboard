namespace SyntaxKeyboard.Core;

public static class PresetGallery
{
    public static SavedLayout Factory { get; } = SavedLayout.Capture(ActionCatalog.Factory(), "Factory defaults", "Any") with
    {
        Id = new Guid("344f6524-2a54-4ba7-91d2-8b2fdab968be"),
        Description = "The browser configurator's canonical factory mappings. This original stays available; create a copy to customize it.",
        IsOriginal = true,
        Lighting = LightingGallery.FactoryDefault
    };
    public static IReadOnlyList<SavedLayout> All { get; } =
        new[] { "Windows", "macOS" }.SelectMany(platform => new[] { BuildCode(platform), BuildTeams(platform), BuildCopilot(platform) }).Append(Factory).ToArray();

    private static LayoutMapping Key(int index, string label, byte usage) => new(index, false, label, [2, usage, 0, 0]);
    private static LayoutMapping Shortcut(int index, string label, byte usage, params byte[] mods) =>
        new(index, false, label, [10, 0, 0, 0], ActionCatalog.Shortcut(usage, mods));
    private static LayoutMapping Action(int index, string label, string action, bool encoder = false) =>
        new(index, encoder, label, ActionCatalog.Actions.Single(a => a.Name == action).Bytes.ToArray());

    private static SavedLayout Make(string name, string platform, string description, string source, bool setup, params LayoutMapping[] mappings)
    {
        var layout = new SavedLayout(Guid.Empty, name, platform, description, source, setup, mappings);
        layout.Validate();
        return layout;
    }

    private static SavedLayout BuildCode(string platform)
    {
        var mod = (byte)(platform == "macOS" ? 0xe3 : 0xe0);
        return Make("VS Code", platform, "Everyday editing: copy, paste, undo, find, save and the command palette. Uses default US-layout shortcuts; custom keymaps may differ.",
            "https://code.visualstudio.com/docs/reference/default-keybindings", false,
            Shortcut(40, "Copy", 6, mod), Shortcut(32, "Paste", 25, mod), Shortcut(24, "Cut", 27, mod),
            Shortcut(16, "Undo", 29, mod), Shortcut(8, "Find", 9, mod), Shortcut(0, "Save", 22, mod),
            Shortcut(41, "Command palette", 19, mod, 0xe1), Shortcut(33, "Quick open", 19, mod),
            Shortcut(25, "Select all", 4, mod), Shortcut(17, "Toggle terminal", 0x35, 0xe0),
            Key(9, "Escape", 0x29), Key(1, "Enter", 0x28), Key(10, "Backspace", 0x2a),
            Key(18, "Tab", 0x2b), Key(26, "Space", 0x2c), Key(2, "Escape", 0x29),
            Action(0, "Volume down", "Volume down", true), Action(1, "Volume up", "Volume up", true),
            Key(50, "Left", 0x50), Key(58, "Right", 0x4f), Key(74, "Up", 0x52), Key(66, "Down", 0x51), Key(42, "Enter", 0x28));
    }

    private static SavedLayout BuildTeams(string platform)
    {
        var mod = (byte)(platform == "macOS" ? 0xe3 : 0xe0);
        return Make("Microsoft Teams", platform, "Meeting controls and navigation for Teams desktop. Teams must have focus; verify your customized shortcuts before using it in a call. No send-message or hang-up key.",
            "https://support.microsoft.com/en-us/accessibility/teams/keyboard-shortcuts-for-microsoft-teams", false,
            Shortcut(40, "Toggle microphone", 16, mod, 0xe1), Shortcut(32, "Toggle camera", 18, mod, 0xe1),
            Shortcut(24, "Raise / lower hand", 14, mod, 0xe1), Shortcut(16, "Search", 8, mod),
            Shortcut(8, "Find in chat", 9, mod), Shortcut(0, "Keyboard shortcuts", 0x37, mod),
            Shortcut(41, "Copy", 6, mod), Shortcut(33, "Paste", 25, mod), Shortcut(25, "Select all", 4, mod),
            Key(17, "Tab", 0x2b), Key(9, "Escape", 0x29), Key(1, "Escape (not send)", 0x29),
            Action(10, "Volume down", "Volume down"), Action(18, "Volume up", "Volume up"),
            Key(26, "Tab (not send)", 0x2b), Action(2, "System audio mute", "Mute"),
            Action(0, "Volume down", "Volume down", true), Action(1, "Volume up", "Volume up", true),
            Key(50, "Left", 0x50), Key(58, "Right", 0x4f), Key(74, "Up", 0x52), Key(66, "Down", 0x51), Key(42, "Tab", 0x2b));
    }

    private static SavedLayout BuildCopilot(string platform)
    {
        var mod = (byte)(platform == "macOS" ? 0xe3 : 0xe0);
        return Make("GitHub Copilot app", platform,
            "Standalone app starter, not IDE shortcuts. Assign F13-F18 in Help > Keyboard Shortcuts for your preferred session actions. Those six keys require setup; other keys provide editing/navigation. No prompt-send key.",
            "https://docs.github.com/en/copilot/how-tos/github-copilot-app/agent-sessions#keyboard-shortcuts", true,
            Key(40, "F13 - assign in Copilot", 0x68), Key(32, "F14 - assign in Copilot", 0x69),
            Key(24, "F15 - assign in Copilot", 0x6a), Key(16, "F16 - assign in Copilot", 0x6b),
            Key(8, "F17 - assign in Copilot", 0x6c), Key(0, "F18 - assign in Copilot", 0x6d),
            Shortcut(41, "Copy", 6, mod), Shortcut(33, "Paste", 25, mod), Shortcut(25, "Select all", 4, mod),
            Shortcut(17, "Find", 9, mod), Key(9, "Escape", 0x29), Key(1, "Tab (not send)", 0x2b),
            Key(10, "Backspace", 0x2a), Key(18, "Tab", 0x2b), Key(26, "Space", 0x2c), Key(2, "Escape", 0x29),
            Action(0, "Volume down", "Volume down", true), Action(1, "Volume up", "Volume up", true),
            Key(50, "Left", 0x50), Key(58, "Right", 0x4f), Key(74, "Up", 0x52), Key(66, "Down", 0x51), Key(42, "Tab", 0x2b));
    }
}
