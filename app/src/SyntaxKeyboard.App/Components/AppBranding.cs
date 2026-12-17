namespace SyntaxKeyboard.App;

internal static class AppBranding
{
    public const string MacName = "W909 Keyboard Configurator";
    public static bool IsMac => OperatingSystem.IsMacCatalyst();
    public static string ShortName => IsMac ? MacName : "Syntax Keyboard";
    public static string PadName => IsMac ? "W909" : "Syntax W909";
}
