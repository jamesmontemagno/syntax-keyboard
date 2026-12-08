using System.Text;

namespace SyntaxKeyboard.Core;

public sealed class DemoTransport : IHidTransport
{
    private readonly Dictionary<(byte Profile, byte Command, byte Arg), byte[]> memory = new();
    private byte active;
    private int[] held = [];
    private byte[] reply = new byte[40];
    public HidDeviceInfo Device { get; }
    public event Action<int[]>? KeysChanged;
    public List<byte[]> Requests { get; } = [];
    public bool CorruptWrites { get; set; }
    public bool StaleReplies { get; set; }
    // Simulates the unexplained hardware change of an unrelated key record to "Profile cycle".
    public int? KeyWriteSideEffect { get; set; }
    public DemoTransport(bool receiver = false)
    {
        Device = new("demo", "Demo pad - no hardware", 0xb6a4, (ushort)(receiver ? 0x4101 : 0x4100));
        for (byte profile = 0; profile < 2; profile++)
        {
            var factory = ActionCatalog.Factory();
            memory[(profile, 4, 0)] = factory.Keys;
            for (byte table = 0; table < 2; table++) memory[(profile, 5, table)] = factory.Knob[table];
            for (byte slot = 0; slot < 16; slot++) memory[(profile, 8, slot)] = new byte[512];
            var lights = new byte[225];
            factory.LightHeader.CopyTo(lights, 0);
            for (var m = 1; m <= 8; m++) factory.LightModes[m - 1].CopyTo(lights, m * 25);
            memory[(profile, 9, 0)] = lights;
            memory[(profile, 2, 3)] = [60, 0];
            memory[(profile, 0xf0, 1)] = Encoding.ASCII.GetBytes("2.3.0400");
            memory[(profile, 0xf0, 2)] = Encoding.ASCII.GetBytes("DEMO-NO-HARDWARE\0");
        }
    }

    public Task SendFeatureAsync(byte[] payload, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Requests.Add(payload.ToArray());
        var read = (payload[2] & 0x80) != 0;
        // Version commands are already high-bit opcodes in the documented protocol.
        var command = payload[2] >= 0xf0 ? payload[2] : (byte)(payload[2] & 0x7f);
        var arg = payload[4];
        var address = payload[5] | payload[6] << 8;
        var count = payload[7];
        reply = payload.ToArray();
        if (StaleReplies) reply[3]--;
        if (command == 2 && arg == 2)
        {
            if (read) reply[8] = active;
            else if (!Device.IsReadOnly && !CorruptWrites) active = payload[8];
        }
        else
        {
            if (!memory.TryGetValue((active, command, arg), out var bytes)) throw new IOException("Unknown demo command.");
            if (address + count > bytes.Length) throw new IOException("Demo command exceeds its record.");
            if (read) bytes.AsSpan(address, count).CopyTo(reply.AsSpan(8));
            else if (!Device.IsReadOnly && !CorruptWrites)
            {
                payload.AsSpan(8, count).CopyTo(bytes.AsSpan(address));
                if (command == 4 && KeyWriteSideEffect is { } index) new byte[] { 9, 3, 0, 0 }.CopyTo(bytes, index * 4);
            }
        }
        return Task.CompletedTask;
    }

    public Task<byte[]> GetFeatureAsync(CancellationToken ct) { ct.ThrowIfCancellationRequested(); return Task.FromResult(reply.ToArray()); }

    // Raises the matrix stream like the pad. Pressing a key mapped to a profile action switches profiles, as the firmware does.
    public void Press(params int[] indexes)
    {
        foreach (var index in indexes.Where(i => i is >= 0 and < 80 && !held.Contains(i)))
            if (ActionCatalog.ProfileAfter(memory[(active, 4, 0)].AsSpan(index * 4, 4), active) is { } next) active = next;
        held = indexes.Contains(-1) ? [] : indexes;
        KeysChanged?.Invoke(indexes);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
