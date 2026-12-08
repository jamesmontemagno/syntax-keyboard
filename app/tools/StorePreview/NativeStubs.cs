namespace SyntaxKeyboard.App;

public sealed class Clipboard
{
    public static Clipboard Default { get; } = new();
    public Task SetTextAsync(string text) => throw new NotSupportedException("Clipboard is unavailable in the screenshot host.");
}

public sealed class Launcher
{
    public static Launcher Default { get; } = new();
    public Task<bool> OpenAsync(Uri uri) => throw new NotSupportedException("External links are unavailable in the screenshot host.");
}
