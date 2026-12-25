using Hexa.NET.SDL3;

namespace Ayumu_Yumeji.GUI;

internal static class Platform
{
    public const string ShaderVersion = "#version 130";
    public const string? BackendShaderVersion = null;
    public const bool SizesOpenWindow = false;

    public static readonly (string Name, string Url, string Text)[] MadeWith = [];

    public static string FolderPlayersCanRead => Path.GetTempPath();

    public static void BeforeWindow() { }

    public static void AfterStart() { }

    public static void AskBeforeShutdown(SDLWindowPtr window, Func<bool> unsaved) => SessionEnd.Watch(window, unsaved);

    public static void BeforeQuit() { }

    public static void Note(ref SDLEvent sdlEvent) { }

    public static string Keys(string text) => text;
}
