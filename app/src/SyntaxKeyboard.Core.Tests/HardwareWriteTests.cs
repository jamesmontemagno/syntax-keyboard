using SyntaxKeyboard.App.Hardware;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.Core.Tests;

[Collection("HID hardware")]
public sealed class HardwareWriteTests
{
    [HardwareWriteFact]
    public async Task KeyOneTemporarilyUsesF24ThenRestoresOriginalBytes()
    {
        var provider = new WindowsHidProvider();
        var device = (await provider.DiscoverAsync()).First(d => !d.IsReadOnly);
        var transport = await provider.OpenAsync(device);
        await using var session = new KeyboardSession(transport, new DiskBackups());
        var before = await session.LoadAsync();
        Assert.Equal("2.3.0400", before.Firmware);
        var key = Control.All.Single(c => c.Index == 40 && !c.IsEncoder);
        var original = before.Action(key);
        var protocol = new W909Protocol(transport);
        var differences = new List<string>();
        try
        {
            await session.ApplyAsync(key, [2, 0x73, 0, 0]);
            Console.WriteLine($"Recovery backup: {session.RecoveryPath}");
            var written = before.Keys.ToArray();
            new byte[] { 2, 0x73, 0, 0 }.CopyTo(written, 40 * 4);
            differences.AddRange(KeyDiff("after F24 write", written, session.Snapshot!.Keys));
        }
        finally
        {
            var active = await protocol.ReadAsync(2, 2, 0, 1, default);
            Assert.Equal(before.Profile, active[0]);
            await protocol.WriteAsync(4, 0, 40 * 4, original, default);
            Assert.Equal(original, await protocol.ReadAsync(4, 0, 40 * 4, 4, default));
            Console.WriteLine("Original Key 1 bytes restored and verified. No profile switch, lighting or macro write was performed.");
        }
        var after = await session.LoadAsync();
        differences.AddRange(KeyDiff("after restore", before.Keys, after.Keys));
        foreach (var difference in differences) Console.WriteLine(difference);
        Assert.Empty(differences);
        Assert.Equal(before.Knob[0], after.Knob[0]);
        Assert.Equal(before.Knob[1], after.Knob[1]);
        Assert.Equal(before.LightHeader, after.LightHeader);
        for (var mode = 0; mode < 8; mode++) Assert.Equal(before.LightModes[mode], after.LightModes[mode]);
        for (var slot = 0; slot < 16; slot++) Assert.Equal(before.Macros[slot], after.Macros[slot], MacroComparer.Instance);
        Assert.Equal(before.SleepSeconds, after.SleepSeconds);
    }

    // Every one of the 80 records, including unused and hidden indexes, must match.
    private static IEnumerable<string> KeyDiff(string step, byte[] expected, byte[] actual)
    {
        for (var index = 0; index < 80; index++)
        {
            var e = Convert.ToHexString(expected, index * 4, 4);
            var a = Convert.ToHexString(actual, index * 4, 4);
            if (e != a) yield return $"{step}: index {index} expected {e} actual {a}";
        }
    }

    private sealed class MacroComparer : IEqualityComparer<MacroData>
    {
        public static readonly MacroComparer Instance = new();
        public bool Equals(MacroData? x, MacroData? y) => x!.Repeat == y!.Repeat && x.Events.AsSpan().SequenceEqual(y.Events);
        public int GetHashCode(MacroData obj) => obj.Repeat;
    }

    private sealed class DiskBackups : IBackupStore
    {
        public async Task<string> SaveAsync(ProfileSnapshot snapshot, CancellationToken ct)
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SyntaxKeyboard", "HardwareChecks");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, $"profile{snapshot.Profile + 1}-{Guid.NewGuid():N}.json");
            await File.WriteAllTextAsync(path, snapshot.ToBackupJson(), ct);
            return path;
        }
    }
}
