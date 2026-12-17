namespace SyntaxKeyboard.App;

internal static class AppBranding
{
    public const string MacName = "W909 Keyboard Configurator";
#if STORE_PREVIEW
    public static bool IsMac => string.Equals(
        Environment.GetEnvironmentVariable("SYNTAX_PREVIEW_PLATFORM"),
        "macOS",
        StringComparison.OrdinalIgnoreCase);
#else
    public static bool IsMac => OperatingSystem.IsMacCatalyst();
#endif
    public static string ShortName => IsMac ? MacName : "Syntax Keyboard";
    public static string PadName => IsMac ? "W909" : "Syntax W909";
}
