using Hexa.NET.SDL3;

namespace Ayumu_Yumeji.GUI;

internal sealed class WindowPixelFormat : IDisposable
{
    public nint Source => 0;

    public static WindowPixelFormat Find() => new();

    public static void LoadDriver() { }

    public static bool? MarkedSrgb(SDLWindowPtr window) => null;

    public void Dispose() { }
}
