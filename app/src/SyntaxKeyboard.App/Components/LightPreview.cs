using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using SyntaxKeyboard.Core;

namespace SyntaxKeyboard.App.Components;

/// <summary>A firmware lighting mode and its 25-byte record, as shown by the on-screen approximation. Never sent to the pad.</summary>
public sealed record LightPreview(byte Mode, byte[]? Record)
{
    public string Key => Record is null ? $"{Mode}:off" : $"{Mode}:{Convert.ToHexString(Record)}";

    public static LightPreview? FromSnapshot(ProfileSnapshot? snapshot)
    {
        if (snapshot is null) return null;
        var mode = (byte)(snapshot.LightHeader[0] & 0x3f);
        return mode is >= 1 and <= 8 && snapshot.LightModes[mode - 1] is { Length: 25 } record ? new(mode, record) : null;
    }

    public static LightPreview FromScene(LightingScene scene) => new(scene.Mode, scene.Record);
}

/// <summary>Binds one element to the shared lighting animation in wwwroot/padlights.js and releases it on disposal.</summary>
public abstract class LightBoundComponent : ComponentBase, IAsyncDisposable
{
    [Inject] private IJSRuntime Js { get; set; } = default!;
    [Parameter] public LightPreview? Lights { get; set; }
    protected ElementReference Host { get; set; }
    private string? boundKey;
    private bool released;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        var key = Lights?.Key ?? "off";
        if (!firstRender && key == boundKey) return;
        boundKey = key;
        object? config = Lights is { Record: { } record }
            ? new { mode = (int)Lights.Mode, record = record.Select(b => (int)b).ToArray() }
            : null;
        try { await Js.InvokeVoidAsync("syntaxLights.bind", Host, config); }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException) { }
    }

    protected virtual void OnReleased() { }

    public async ValueTask DisposeAsync()
    {
        if (released) return;
        released = true;
        OnReleased();
        try { await Js.InvokeVoidAsync("syntaxLights.release", Host); }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException) { }
        GC.SuppressFinalize(this);
    }
}
