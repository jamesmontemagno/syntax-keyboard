using SyntaxKeyboard.App.Hardware;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.Core.Tests;

[Collection("HID hardware")]
public sealed class ProtocolTests
{
    [Fact]
    public async Task PacketsChunkAndNormalizeReportIds()
    {
        await using var demo = new DemoTransport();
        var protocol = new W909Protocol(demo);
        var keys = await protocol.ReadAsync(4, 0, 0, 36, default);
        Assert.Equal(ActionCatalog.Factory().Keys[..36], keys);
        Assert.Equal(2, demo.Requests.Count);
        Assert.Equal(new byte[] { 0, 1, 0x84, 2, 0, 32, 0, 4 }, demo.Requests[1][..8]);
        Assert.Equal(demo.Requests[0], W909Protocol.Normalize([6, .. demo.Requests[0]]));
        Assert.Throws<IOException>(() => W909Protocol.Normalize(new byte[39]));
        Assert.Throws<IOException>(() => W909Protocol.Normalize([7, .. new byte[40]]));
    }

    [Fact]
    public async Task StaleRepliesTimeoutAndSequenceWraps()
    {
        await using var demo = new DemoTransport { StaleReplies = true };
        var protocol = new W909Protocol(demo);
        await Assert.ThrowsAsync<TimeoutException>(() => protocol.ReadAsync(4, 0, 0, 4, default));
        demo.StaleReplies = false;
        for (var batch = 0; batch < 26; batch++) await protocol.ReadAsync(4, 0, 0, 320, default);
        Assert.Contains(demo.Requests.Skip(1), p => p[3] == 0);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => protocol.ReadAsync(4, 0, 0, 4, cancel.Token));
    }

    [Fact]
    public void MatrixInputUsesRowOffset()
    {
        var input = new byte[24];
        input[1] = 1;
        input[6] = 1;
        Assert.Equal([0, 40], W909Protocol.DecodeKeys(input));
    }

    [HardwareFact]
    public async Task HardwareReadOnlyProbe()
    {
        // Opt-in only. Read opcodes use SET_FEATURE, but never mutate configuration.
        IHidProvider provider = OperatingSystem.IsMacOS() ? new MacHidProvider() : new WindowsHidProvider();
        var device = (await provider.DiscoverAsync()).First(d => !d.IsReadOnly);
        await using var transport = await provider.OpenAsync(device);
        await using var session = new KeyboardSession(transport, new MemoryBackups());
        var profile = await session.LoadAsync();
        Assert.NotEmpty(profile.Firmware);
        Assert.Equal(320, profile.Keys.Length);
        Assert.Equal(16, profile.Macros.Length);
        Assert.All(profile.Macros, m => Assert.InRange(m.Events.Length, 0, 508));
        Console.WriteLine($"Read-only HID verified: {profile.Firmware}, {profile.Board}, profile {profile.Profile + 1}.");
        var second = await session.LoadAsync();
        var differences = Enumerable.Range(0, 80).Where(i => !profile.Keys.AsSpan(i * 4, 4).SequenceEqual(second.Keys.AsSpan(i * 4, 4))).ToArray();
        Console.WriteLine($"Key records differing across two read-only snapshots: {string.Join(", ", differences)}");
        foreach (var control in Control.All.Where(c => !c.IsEncoder))
            Assert.Equal(profile.Action(control), second.Action(control));
    }
}

internal sealed class HardwareFactAttribute : FactAttribute
{
    public HardwareFactAttribute()
    {
        if (!(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()) || Environment.GetEnvironmentVariable("SYNTAX_HID_READ_TEST") != "1")
            Skip = "Opt-in Windows/macOS hardware read: set SYNTAX_HID_READ_TEST=1 with the pad attached.";
    }
}

internal sealed class HardwareWriteFactAttribute : FactAttribute
{
    public HardwareWriteFactAttribute()
    {
        if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("SYNTAX_HID_WRITE_TEST") != "KEY1_F24_RESTORE")
            Skip = "Requires separate approval: temporarily map Key 1 to F24, then restore it.";
    }
}

internal sealed class MemoryBackups : IBackupStore
{
    public List<string> Saved { get; } = [];
    public Task<string> SaveAsync(ProfileSnapshot snapshot, CancellationToken ct)
    {
        Saved.Add(snapshot.ToBackupJson());
        return Task.FromResult("memory-backup.json");
    }
}
