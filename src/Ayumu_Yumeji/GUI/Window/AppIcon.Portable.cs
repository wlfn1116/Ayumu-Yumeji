using Hexa.NET.SDL3;

namespace Ayumu_Yumeji.GUI;

internal static unsafe class AppIcon
{
    public static void Apply(SDLWindowPtr window)
    {
        if (OperatingSystem.IsMacOS()) return;
        using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream("icon.ico")!;
        var file = new byte[stream.Length];
        stream.ReadExactly(file);
        int size = BitConverter.ToInt32(file, 14), start = BitConverter.ToInt32(file, 18);
        if (Lcf.PictureFile.Decode(file[start..(start + size)], keyed: false, ownAlpha: true) is not { } picture) return;
        fixed (uint* pixels = picture.Pixels)
        {
            var surface = SDL.CreateSurfaceFrom(picture.Width, picture.Height, SDLPixelFormat.Abgr8888, pixels, picture.Width * sizeof(uint));
            SDL.SetWindowIcon(window, surface);
            SDL.DestroySurface(surface);
        }
    }
}
