namespace SyntaxKeyboard.Core;

public sealed record HidDeviceInfo(string Id, string Name, ushort VendorId, ushort ProductId)
{
    public bool IsReadOnly => ProductId == 0x4101;
    public override string ToString() => $"{Name} ({(IsReadOnly ? "2.4G, read only" : "USB cable")})";
}

public interface IHidProvider
{
    Task<IReadOnlyList<HidDeviceInfo>> DiscoverAsync();
    Task<IHidTransport> OpenAsync(HidDeviceInfo device);
}

public interface IHidTransport : IAsyncDisposable
{
    HidDeviceInfo Device { get; }
    event Action<int[]>? KeysChanged;
    Task SendFeatureAsync(byte[] payload, CancellationToken cancellationToken);
    Task<byte[]> GetFeatureAsync(CancellationToken cancellationToken);
}
