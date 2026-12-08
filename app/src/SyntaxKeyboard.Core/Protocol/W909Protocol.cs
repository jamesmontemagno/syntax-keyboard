namespace SyntaxKeyboard.Core;

public sealed class W909Protocol(IHidTransport transport)
{
    private byte sequence;

    public static byte[] Packet(byte command, byte sequence, byte argument, ushort address, int length, byte[]? data = null)
    {
        if (length is < 0 or > 32 || (data is not null && data.Length != length))
            throw new ArgumentOutOfRangeException(nameof(length));
        var packet = new byte[40];
        packet[1] = 1;
        packet[2] = command;
        packet[3] = sequence;
        packet[4] = argument;
        packet[5] = (byte)address;
        packet[6] = (byte)(address >> 8);
        packet[7] = (byte)length;
        data?.CopyTo(packet, 8);
        return packet;
    }

    public static byte[] Normalize(byte[] report)
    {
        if (report.Length == 41 && report[0] == 6) return report[1..];
        if (report.Length == 40) return report;
        throw new IOException($"Expected report 6 with 40 payload bytes; received {report.Length} bytes.");
    }

    public async Task<byte[]> ReadAsync(byte command, byte argument, int address, int length, CancellationToken ct)
    {
        if (address < 0 || length < 0 || address + (long)length > 65536)
            throw new ArgumentOutOfRangeException(nameof(length));
        var result = new byte[length];
        for (var offset = 0; offset < length; offset += 32)
        {
            ct.ThrowIfCancellationRequested();
            var count = Math.Min(32, length - offset);
            var request = Packet((byte)(command | 0x80), unchecked(++sequence), argument, (ushort)(address + offset), count);
            await transport.SendFeatureAsync(request, ct);
            var matched = false;
            for (var attempt = 0; attempt < 15; attempt++)
            {
                await Task.Delay(attempt == 0 ? 10 : 20, ct);
                var reply = Normalize(await transport.GetFeatureAsync(ct));
                if (reply[2] != request[2] || reply[3] != request[3]) continue;
                if (reply[0] != 0 || reply[1] != 1 || reply[4] != argument ||
                    reply[5] != request[5] || reply[6] != request[6] || reply[7] != count)
                    throw new IOException("Malformed HID reply header.");
                reply.AsSpan(8, count).CopyTo(result.AsSpan(offset));
                matched = true;
                break;
            }
            if (!matched) throw new TimeoutException("The keyboard did not reply. Use the USB cable and close other configurators.");
        }
        return result;
    }

    public async Task WriteAsync(byte command, byte argument, int address, byte[] data, CancellationToken ct)
    {
        if (transport.Device.IsReadOnly) throw new InvalidOperationException("The 2.4G receiver cannot save settings. Connect the USB cable.");
        if (address < 0 || address + (long)data.Length > 65536) throw new ArgumentOutOfRangeException(nameof(address));
        for (var offset = 0; offset < data.Length; offset += 32)
        {
            ct.ThrowIfCancellationRequested();
            var part = data.Skip(offset).Take(32).ToArray();
            await transport.SendFeatureAsync(Packet(command, unchecked(++sequence), argument, (ushort)(address + offset), part.Length, part), ct);
            await Task.Delay(50, ct);
        }
    }

    public static int[] DecodeKeys(ReadOnlySpan<byte> payload)
    {
        var held = new List<int>();
        for (var row = 0; row + 1 < payload.Length; row++)
            for (var column = 0; column < 8; column++)
                if ((payload[row + 1] & (1 << column)) != 0) held.Add(row * 8 + column);
        return held.ToArray();
    }
}
