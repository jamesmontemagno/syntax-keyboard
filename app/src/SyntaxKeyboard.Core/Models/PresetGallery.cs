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
        new[] { "Windows", "macOS" }.SelectMany(platform => new[]
        {
            BuildCode(platform), BuildTeams(platform), BuildCopilot(platform), BuildSlack(platform),
            BuildZoom(platform), BuildChrome(platform), BuildEdge(platform), BuildFigma(platform), BuildDiscord(platform)
        }).Append(BuildObs()).Append(BuildMedia()).Append(Factory).ToArray();

    private static LayoutMapping Key(int index, string label, byte usage) => new(index, false, label, [2, usage, 0, 0]);
    private static LayoutMapping Shortcut(int index, string label, byte usage, params byte[] mods) =>
        new(index, false, label, [10, 0, 0, 0], ActionCatalog.Shortcut(usage, mods));
    private static LayoutMapping Action(int index, string label, string action, bool encoder = false) =>
        new(index, encoder, label, ActionCatalog.Actions.Single(a => a.Name == action).Bytes.ToArray());
    private static byte Mod(string platform) => (byte)(platform == "macOS" ? 0xe3 : 0xe0);

    // Knob turns change the volume and the joystick sends arrows, as on the other starters.
    private static LayoutMapping[] VolumeAndArrows(string press, byte pressUsage) =>
    [
        Action(0, "Volume down", "Volume down", true), Action(1, "Volume up", "Volume up", true),
        Key(50, "Left", 0x50), Key(58, "Right", 0x4f), Key(74, "Up", 0x52), Key(66, "Down", 0x51), Key(42, press, pressUsage)
    ];

    private static SavedLayout Make(string name, string platform, string description, string source, bool setup, params LayoutMapping[] mappings)
    {
        // Starters leave the underside RGB switch cycling lighting modes, as it does from the factory.
        if (!mappings.Any(m => m.Index == 2 && !m.IsEncoder)) mappings = [.. mappings, Action(2, "LED mode cycle", "LED mode cycle")];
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
            Key(18, "Tab", 0x2b), Key(26, "Space", 0x2c), Key(34, "Escape", 0x29),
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
            Key(26, "Tab (not send)", 0x2b), Action(34, "System audio mute", "Mute"),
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
            Key(10, "Backspace", 0x2a), Key(18, "Tab", 0x2b), Key(26, "Space", 0x2c), Key(34, "Escape", 0x29),
            Action(0, "Volume down", "Volume down", true), Action(1, "Volume up", "Volume up", true),
            Key(50, "Left", 0x50), Key(58, "Right", 0x4f), Key(74, "Up", 0x52), Key(66, "Down", 0x51), Key(42, "Tab", 0x2b));
    }

    private static SavedLayout BuildSlack(string platform)
    {
        var mod = Mod(platform);
        var mac = platform == "macOS";
        return Make("Slack", platform,
            "Jump between conversations, catch up on unreads and run huddles in the Slack desktop app. Slack must have focus. No send-message key.",
            "https://slack.com/help/articles/201374536-Slack-keyboard-shortcuts", false,
            [
                Shortcut(40, "Quick switcher", 0x0e, mod), Shortcut(32, "Search", 0x0a, mod),
                Shortcut(24, "Start / leave huddle", 0x0b, mod, 0xe1), Shortcut(16, "Mute huddle", 0x2c, mod, 0xe1),
                Shortcut(8, "Threads", 0x17, mod, 0xe1), Shortcut(0, "All unreads", 0x04, mod, 0xe1),
                Shortcut(41, "Activity", 0x10, mod, 0xe1), Shortcut(33, "Set status", 0x1c, mod, 0xe1),
                Shortcut(25, "New message", 0x11, mod), Shortcut(17, "Upload a file", 0x12, mod),
                Shortcut(9, "Previous unread", 0x52, 0xe2, 0xe1), Shortcut(1, "Next unread (not send)", 0x51, 0xe2, 0xe1),
                mac ? Shortcut(10, "Back", 0x2f, mod) : Shortcut(10, "Back", 0x50, 0xe2),
                mac ? Shortcut(18, "Forward", 0x30, mod) : Shortcut(18, "Forward", 0x4f, 0xe2),
                Key(26, "Mark conversation read", 0x29), Shortcut(34, "Mark all read", 0x29, 0xe1),
                .. VolumeAndArrows("Tab", 0x2b)
            ]);
    }

    private static SavedLayout BuildZoom(string platform)
    {
        var mac = platform == "macOS";
        LayoutMapping Meeting(int index, string label, byte usage) =>
            mac ? Shortcut(index, label, usage, 0xe3, 0xe1) : Shortcut(index, label, usage, 0xe2);
        return Make("Zoom Workplace", platform,
            mac ? "Meeting controls for the Zoom desktop app. Zoom must have focus. Hold the space bar to talk while muted. No leave-meeting key."
                : "Meeting controls for the Zoom desktop app. Zoom must have focus; Share screen works when the meeting toolbar is focused. Hold the space bar to talk while muted. No leave-meeting key.",
            "https://support.zoom.com/hc/en/article?id=zm_kb&sysparm_article=KB0067050", false,
            [
                Meeting(40, "Mute / unmute", 0x04), Meeting(32, "Start / stop video", 0x19),
                mac ? Shortcut(24, "Raise / lower hand", 0x1c, 0xe2) : Meeting(24, "Raise / lower hand", 0x1c),
                Meeting(16, "Share screen", 0x16), Meeting(8, "Chat", 0x0b),
                mac ? Shortcut(0, "Participants", 0x18, 0xe3) : Meeting(0, "Participants", 0x18),
                Meeting(41, "Record", 0x15), Meeting(33, "Pause / resume recording", 0x13), Meeting(25, "Full screen", 0x09),
                mac ? Meeting(17, "Speaker / gallery view", 0x1a) : Meeting(17, "Speaker view", 0x3a),
                mac ? Key(9, "Tab", 0x2b) : Meeting(9, "Gallery view", 0x3b),
                Key(1, "Escape (not send)", 0x29),
                Action(10, "Volume down", "Volume down"), Action(18, "Volume up", "Volume up"),
                Key(26, "Hold to talk", 0x2c), Action(34, "System audio mute", "Mute"),
                .. VolumeAndArrows("Tab", 0x2b)
            ]);
    }

    private static SavedLayout BuildChrome(string platform)
    {
        var mod = Mod(platform);
        var mac = platform == "macOS";
        return Make("Google Chrome", platform,
            "Tabs, history, zoom and developer tools for Chrome. The space bar scrolls a page at a time.",
            "https://support.google.com/chrome/answer/157179", false,
            [
                Shortcut(40, "New tab", 0x17, mod), Shortcut(32, "Close tab", 0x1a, mod),
                Shortcut(24, "Reopen closed tab", 0x17, mod, 0xe1), Shortcut(16, "Address bar", 0x0f, mod),
                Shortcut(8, "Find on page", 0x09, mod),
                mac ? Shortcut(0, "Developer tools", 0x0c, 0xe3, 0xe2) : Key(0, "Developer tools", 0x45),
                mac ? Shortcut(41, "Previous tab", 0x50, 0xe3, 0xe2) : Shortcut(41, "Previous tab", 0x2b, 0xe0, 0xe1),
                mac ? Shortcut(33, "Next tab", 0x4f, 0xe3, 0xe2) : Shortcut(33, "Next tab", 0x2b, 0xe0),
                Shortcut(25, "Hard reload", 0x15, mod, 0xe1),
                mac ? Shortcut(17, "History", 0x1c, mod) : Shortcut(17, "History", 0x0b, mod),
                mac ? Shortcut(9, "Downloads", 0x0d, mod, 0xe1) : Shortcut(9, "Downloads", 0x0d, mod),
                Key(1, "Enter", 0x28),
                Shortcut(10, "Zoom out", 0x2d, mod), Shortcut(18, "Zoom in", 0x2e, mod),
                Key(26, "Scroll down a page", 0x2c), Shortcut(34, "Reset zoom", 0x27, mod),
                Action(0, "Volume down", "Volume down", true), Action(1, "Volume up", "Volume up", true),
                mac ? Shortcut(50, "Back", 0x2f, mod) : Shortcut(50, "Back", 0x50, 0xe2),
                mac ? Shortcut(58, "Forward", 0x30, mod) : Shortcut(58, "Forward", 0x4f, 0xe2),
                Key(74, "Page up", 0x4b), Key(66, "Page down", 0x4e), Key(42, "Enter", 0x28)
            ]);
    }

    private static SavedLayout BuildEdge(string platform)
    {
        var mod = Mod(platform);
        var mac = platform == "macOS";
        return Make("Microsoft Edge", platform,
            "Tabs, favorites, Read Aloud, Immersive Reader and developer tools for Edge. The space bar scrolls a page at a time.",
            "https://support.microsoft.com/en-us/edge/keyboard-shortcuts-in-microsoft-edge", false,
            [
                Shortcut(40, "New tab", 0x17, mod), Shortcut(32, "Close tab", 0x1a, mod),
                Shortcut(24, "Reopen closed tab", 0x17, mod, 0xe1), Shortcut(16, "Address bar", 0x0f, mod),
                Shortcut(8, "Find on page", 0x09, mod), Key(0, "Developer tools", 0x45),
                Shortcut(41, "Previous tab", 0x2b, 0xe0, 0xe1), Shortcut(33, "Next tab", 0x2b, 0xe0),
                Shortcut(25, "Read Aloud", 0x18, mod, 0xe1), Key(17, "Immersive Reader", 0x42),
                Shortcut(9, "Add to favorites", 0x07, mod), Key(1, "Enter", 0x28),
                Shortcut(10, "Zoom out", 0x2d, mod), Shortcut(18, "Zoom in", 0x2e, mod),
                Key(26, "Scroll down a page", 0x2c), Shortcut(34, "Mute tab", 0x10, 0xe0),
                Action(0, "Volume down", "Volume down", true), Action(1, "Volume up", "Volume up", true),
                mac ? Shortcut(50, "Back", 0x2f, mod) : Shortcut(50, "Back", 0x50, 0xe2),
                mac ? Shortcut(58, "Forward", 0x30, mod) : Shortcut(58, "Forward", 0x4f, 0xe2),
                Key(74, "Page up", 0x4b), Key(66, "Page down", 0x4e), Shortcut(42, "Favorites bar", 0x05, mod, 0xe1)
            ]);
    }

    private static SavedLayout BuildFigma(string platform)
    {
        var mod = Mod(platform);
        return Make("Figma", platform,
            "Design tools on the top row, then grouping, components and zoom for the Figma desktop app or browser tab. Hold the space bar to pan. Figma must have focus.",
            "https://help.figma.com/hc/en-us/articles/360040328653-Use-Figma-products-with-a-keyboard", false,
            [
                Key(40, "Move", 0x19), Key(32, "Frame", 0x09), Key(24, "Rectangle", 0x15),
                Key(16, "Text", 0x17), Key(8, "Pen", 0x13), Key(0, "Hand", 0x0b),
                Shortcut(41, "Group", 0x0a, mod), Shortcut(33, "Ungroup", 0x0a, mod, 0xe1),
                Shortcut(25, "Duplicate", 0x07, mod), Shortcut(17, "Auto layout", 0x04, 0xe1),
                Shortcut(9, "Create component", 0x0e, mod, 0xe2), Shortcut(1, "Undo", 0x1d, mod),
                Shortcut(10, "Zoom to fit", 0x1e, 0xe1), Shortcut(18, "Zoom to selection", 0x1f, 0xe1),
                Key(26, "Hold to pan", 0x2c), Shortcut(34, "Show / hide UI", 0x31, mod),
                .. VolumeAndArrows("Escape", 0x29)
            ]);
    }

    private static SavedLayout BuildDiscord(string platform)
    {
        var mod = Mod(platform);
        return Make("Discord", platform,
            "Voice and navigation for the Discord desktop app. Bind F13 to Push to Talk in User Settings > Keybinds; the other keys use Discord's default hotkeys. No send-message key.",
            "https://support.discord.com/hc/en-us/articles/225977308--Windows-Discord-Hotkeys", true,
            [
                Shortcut(40, "Toggle mute", 0x10, mod, 0xe1), Shortcut(32, "Toggle deafen", 0x07, mod, 0xe1),
                Shortcut(24, "Quick switcher", 0x0e, mod), Shortcut(16, "Search", 0x09, mod),
                Shortcut(8, "Pinned messages", 0x13, mod), Shortcut(0, "Inbox", 0x0c, mod),
                Shortcut(41, "Previous channel", 0x52, 0xe2), Shortcut(33, "Next channel", 0x51, 0xe2),
                Shortcut(25, "Upload a file", 0x18, mod, 0xe1), Key(17, "Mark channel read", 0x29),
                Shortcut(9, "Copy", 0x06, mod), Key(1, "Tab (not send)", 0x2b),
                Action(10, "Volume down", "Volume down"), Action(18, "Volume up", "Volume up"),
                Key(26, "F13 - push to talk", 0x68), Action(34, "System audio mute", "Mute"),
                .. VolumeAndArrows("Tab", 0x2b)
            ]);
    }

    // OBS ships without action hotkeys, so the pad sends F13-F24 for the user to bind.
    private static SavedLayout BuildObs() => Make("OBS Studio", "Any",
        "Streaming and recording controls. OBS has no default hotkeys: in Settings > Hotkeys, click each action's field and press the pad key shown here (F13-F24).",
        "https://obsproject.com/kb/keyboard-shortcuts", true,
        [
            Key(40, "F13 - Start / stop streaming", 0x68), Key(32, "F14 - Start / stop recording", 0x69),
            Key(24, "F15 - Pause recording", 0x6a), Key(16, "F16 - Save replay", 0x6b),
            Key(8, "F17 - Scene 1", 0x6c), Key(0, "F18 - Scene 2", 0x6d),
            Key(41, "F19 - Scene 3", 0x6e), Key(33, "F20 - Scene 4", 0x6f),
            Key(25, "F21 - Mute microphone", 0x70), Key(17, "F22 - Mute desktop audio", 0x71),
            Key(9, "F23 - Studio mode transition", 0x72), Key(1, "F24 - Screenshot", 0x73),
            Action(10, "Previous track", "Previous track"), Action(18, "Next track", "Next track"),
            Action(26, "Play / Pause", "Play / Pause"), Action(34, "System audio mute", "Mute"),
            .. VolumeAndArrows("Enter", 0x28)
        ]);

    private static SavedLayout BuildMedia() => Make("Media & music", "Any",
        "Playback, volume and browser keys that work in any app, with no macros. Media keys are widely supported; what the launcher and browser keys do depends on your OS.",
        "https://github.com/syntaxfm/keyboard", false,
        [
            Action(40, "Previous track", "Previous track"), Action(32, "Play / Pause", "Play / Pause"),
            Action(24, "Next track", "Next track"), Action(16, "Stop", "Stop"),
            Action(8, "Mute", "Mute"), Action(0, "Media player", "Media player"),
            Action(41, "Browser back", "Browser back"), Action(33, "Browser forward", "Browser forward"),
            Action(25, "Browser refresh", "Browser refresh"), Action(17, "Browser home", "Browser home"),
            Action(9, "Calculator", "Calculator"), Key(1, "Enter", 0x28),
            Action(10, "Volume down", "Volume down"), Action(18, "Volume up", "Volume up"),
            Key(26, "Space", 0x2c), Action(34, "Play / Pause", "Play / Pause"),
            .. VolumeAndArrows("Enter", 0x28)
        ]);
}
