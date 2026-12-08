using System.Text.Json;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.Core.Tests;

public sealed class MappingTests
{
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
