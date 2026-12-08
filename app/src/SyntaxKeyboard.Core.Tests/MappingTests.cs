using System.Text.Json;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.Core.Tests;

public sealed class MappingTests
{
    [Fact]
    public void EveryFactoryKeyHasOneControlWithTheKnobPressAt34AndTheRgbSwitchAt2()
    {
        var factory = ActionCatalog.Factory();
        var programmed = Enumerable.Range(0, 80).Where(i => factory.Keys.AsSpan(i * 4, 4).IndexOfAnyExcept((byte)0) >= 0).ToArray();
        var keys = Control.All.Where(c => !c.IsEncoder).ToArray();
        Assert.Equal(programmed, keys.Select(c => c.Index).Order());
        Assert.Equal(34, keys.Single(c => c.Name == "Knob press").Index);
        Assert.Equal("Profile cycle", ActionCatalog.Describe(factory.Action(keys.Single(c => c.Index == 34))));
        Assert.Equal("LED mode cycle", ActionCatalog.Describe(factory.Action(keys.Single(c => c.Name == "RGB switch"))));
        Assert.Equal(2, keys.Single(c => c.Name == "RGB switch").Index);
        Assert.Equal(new[] { 42, 74, 66, 50, 58 },
            new[] { "Joystick press", "Joystick up", "Joystick down", "Joystick left", "Joystick right" }.Select(n => keys.Single(c => c.Name == n).Index));
        // Starters put their knob-press action on the knob and keep the underside switch on its factory action.
        Assert.All(PresetGallery.All.Where(p => !p.IsOriginal), preset =>
        {
            Assert.Contains(preset.Mappings, m => m.Index == 34 && !m.IsEncoder);
            Assert.Equal(new byte[] { 7, 1, 0, 0 }, preset.Mappings.Single(m => m.Index == 2 && !m.IsEncoder).Action);
        });
    }

    [Fact]
    public async Task ApplyShortcutWritesMacroBeforePointerAndPreservesOtherData()
    {
        var demo = new DemoTransport();
        var backups = new MemoryBackups();
        await using var session = new KeyboardSession(demo, backups);
        var before = await session.LoadAsync();
        var control = Control.All.First(c => c.Index == 40);
        await session.ApplyAsync(control, new byte[4], ActionCatalog.Shortcut(6, [0xe0]));
        var after = session.Snapshot!;
        Assert.Equal(new byte[] { 10, 0, 0, 0 }, after.Action(control));
        Assert.Equal(ActionCatalog.Shortcut(6, [0xe0]).Events, after.Macros[0].Events);
        Assert.Equal(before.LightHeader, after.LightHeader);
        Assert.Equal(before.Knob[1], after.Knob[1]);
        Assert.Single(backups.Saved);
        var writes = demo.Requests.Where(p => p[2] < 0x80).ToArray();
        Assert.Equal(new byte[] { 8, 4 }, writes.Select(p => p[2]).ToArray());
    }

    [Fact]
    public async Task ReceiverBlocksEveryMutation()
    {
        var demo = new DemoTransport(true);
        await using var session = new KeyboardSession(demo, new MemoryBackups());
        await session.LoadAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ApplyAsync(Control.All[0], [2, 4, 0, 0]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SwitchProfileAsync(1));
        Assert.DoesNotContain(demo.Requests, p => p[2] < 0x80);
    }

    [Fact]
    public async Task VerificationFailureBlocksFurtherWritesUntilReload()
    {
        var demo = new DemoTransport();
        await using var session = new KeyboardSession(demo, new MemoryBackups());
        await session.LoadAsync();
        demo.CorruptWrites = true;
        await Assert.ThrowsAsync<IOException>(() => session.ApplyAsync(Control.All[0], [2, 4, 0, 0]));
        Assert.True(session.NeedsReload);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ApplyAsync(Control.All[0], [2, 5, 0, 0]));
    }

    [Fact]
    public async Task UnrelatedRecordChangedDuringSaveIsReported()
    {
        var demo = new DemoTransport { KeyWriteSideEffect = 15 };
        await using var session = new KeyboardSession(demo, new MemoryBackups());
        await session.LoadAsync();
        var key = Control.All.Single(c => c.Index == 40 && !c.IsEncoder);
        var error = await Assert.ThrowsAsync<IOException>(() => session.ApplyAsync(key, [2, 0x73, 0, 0]));
        Assert.Contains("key index 15", error.Message);
        Assert.True(session.NeedsReload);

        await using var layoutSession = new KeyboardSession(new DemoTransport { KeyWriteSideEffect = 15 }, new MemoryBackups());
        await layoutSession.LoadAsync();
        error = await Assert.ThrowsAsync<IOException>(() => layoutSession.ApplyLayoutAsync(PresetGallery.All.First()));
        Assert.Contains("key index 15", error.Message);
        Assert.True(layoutSession.NeedsReload);
    }

    [Fact]
    public async Task OutsideProfileChangeRejectsStaleDraft()
    {
        var demo = new DemoTransport();
        await using var session = new KeyboardSession(demo, new MemoryBackups());
        await session.LoadAsync();
        var protocol = new W909Protocol(demo);
        await protocol.WriteAsync(2, 2, 0, [1], default);
        await Assert.ThrowsAsync<IOException>(() => session.ApplyAsync(Control.All[0], [2, 4, 0, 0]));
        Assert.True(session.NeedsReload);
    }

    [Fact]
    public void MacroAllocationNeverOverwritesSharedOrOrphanData()
    {
        var snapshot = ActionCatalog.Factory();
        snapshot.Keys[0] = snapshot.Keys[4] = 10;
        snapshot.Macros[0] = new(1, [4, 10, 4, 0x8a]);
        Assert.Equal(1, KeyboardSession.AllocateMacro(snapshot, Control.All.First(c => c.Index == 0)));
        for (var slot = 1; slot < 16; slot++) snapshot.Macros[slot] = new(1, [5, 10]);
        Assert.Throws<InvalidOperationException>(() => KeyboardSession.AllocateMacro(snapshot, Control.All[0]));
        Assert.Throws<InvalidOperationException>(() => KeyboardSession.AllocateMacro(snapshot, Control.All.First(c => c.Index == 0)));
        Assert.Throws<InvalidDataException>(() => new MacroData(1, new byte[509]).Encode());
    }

    [Fact]
    public void TypeTextMatchesBrowserEncodingAndRoundTrips()
    {
        var macro = ActionCatalog.TypeText("Hi!\r\n", repeat: 2);
        Assert.Equal(2, macro.Repeat);
        Assert.Equal(new byte[]
        {
            0xe1, 10, 0x0b, 10, 0x0b, 0x8a, 0xe1, 0x8a, // H
            0x0c, 10, 0x0c, 0x8a,                       // i
            0xe1, 10, 0x1e, 10, 0x1e, 0x8a, 0xe1, 0x8a, // !
            0x28, 10, 0x28, 0x8a,                       // Enter
        }, macro.Events);
        var info = ActionCatalog.ParseMacro(macro);
        Assert.Equal(MacroKind.Text, info?.Kind);
        Assert.Equal("Hi!\n", info?.Text);
        Assert.Equal("Type \u201cHi!\u21b5\u201d \u00d72", ActionCatalog.DescribeMacro(macro));

        Assert.Equal(200, ActionCatalog.ParseMacro(ActionCatalog.TypeText("ok", 200))?.Delay);
        Assert.Equal(MacroData.MaxEventBytes, ActionCatalog.TypeText(new string('a', 127)).Events.Length);
        Assert.Throws<ArgumentException>(() => ActionCatalog.TypeText(new string('a', 128)));
        Assert.Throws<ArgumentException>(() => ActionCatalog.TypeText("caf\u00e9"));
        Assert.Throws<ArgumentException>(() => ActionCatalog.TypeText(""));
    }

    [Fact]
    public void ShortcutMacrosKeepRepeatAndOtherMacrosStayOpaque()
    {
        var shortcut = ActionCatalog.Shortcut(0x06, [0xe1, 0xe0], 3);
        var info = ActionCatalog.ParseMacro(shortcut);
        Assert.Equal(MacroKind.Shortcut, info?.Kind);
        Assert.Equal(new byte[] { 0xe0, 0xe1 }, info?.Modifiers);
        Assert.Equal(3, info?.Repeat);
        Assert.Equal("Ctrl+Shift+C \u00d73", ActionCatalog.DescribeMacro(shortcut));

        var mouse = new MacroData(1, [0xfb, 10, 0xfb, 0x8a]);
        Assert.Null(ActionCatalog.ParseMacro(mouse));
        Assert.Equal("Stored macro (4 bytes)", ActionCatalog.DescribeMacro(mouse));
        Assert.Throws<ArgumentException>(() => ActionCatalog.Shortcut(0x06, [0xe0], 0));
    }

    [Fact]
    public async Task ChangingAMacroKeyClearsOnlyTheSlotItStopsUsing()
    {
        await using var session = new KeyboardSession(new DemoTransport(), new MemoryBackups());
        await session.LoadAsync();
        var key = Control.All.First(c => c.Index == 40 && !c.IsEncoder);

        await session.ApplyAsync(key, new byte[4], ActionCatalog.Shortcut(0x06, [0xe0]));
        await session.ApplyAsync(key, new byte[4], ActionCatalog.TypeText("hello"));
        Assert.Equal(new byte[] { 10, 0, 1, 0 }, session.Snapshot!.Action(key));
        Assert.Empty(session.Snapshot.Macros[0].Events);
        Assert.Equal("hello", ActionCatalog.ParseMacro(session.Snapshot.Macros[1])?.Text);

        await session.ApplyAsync(key, [2, 0x04, 0, 0]);
        Assert.Empty(session.Snapshot.Macros[1].Events);

        var shared = ActionCatalog.Factory();
        shared.Keys[40 * 4] = shared.Keys[32 * 4] = 10;
        shared.Keys[40 * 4 + 2] = shared.Keys[32 * 4 + 2] = 5;
        Assert.Null(KeyboardSession.ReleasedMacro(shared, key, [2, 0x04, 0, 0]));
        shared.Keys[32 * 4] = 2;
        Assert.Equal(5, KeyboardSession.ReleasedMacro(shared, key, [2, 0x04, 0, 0]));
        Assert.Null(KeyboardSession.ReleasedMacro(shared, key, [10, 0, 5, 0]));
    }

    [Fact]
    public async Task BackupMatchesBrowserVersionOneSchema()
    {
        await using var session = new KeyboardSession(new DemoTransport(), new MemoryBackups());
        var profile = await session.LoadAsync();
        using var json = JsonDocument.Parse(profile.ToBackupJson());
        var root = json.RootElement;
        Assert.Equal("w909-backup", root.GetProperty("format").GetString());
        Assert.Equal(1, root.GetProperty("profile").GetInt32());
        Assert.Equal(320, Convert.FromHexString(root.GetProperty("keys").GetString()!).Length);
        Assert.Equal(2, root.GetProperty("knob").GetArrayLength());
        Assert.Equal(8, root.GetProperty("lighting").GetProperty("modes").EnumerateObject().Count());
        await File.WriteAllTextAsync(Path.Combine(AppContext.BaseDirectory, "compatibility.json"), JsonSerializer.Serialize(new
        {
            backup = profile.ToBackupJson(),
            packet = W909Protocol.Packet(0x84, 1, 0, 32, 4).Select(b => (int)b),
            shortcut = ActionCatalog.Shortcut(6, [0xe0, 0xe1]).Events.Select(b => (int)b)
        }));
    }
}
