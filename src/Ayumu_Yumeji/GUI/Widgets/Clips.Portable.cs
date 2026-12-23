using System.Runtime.InteropServices;
using Hexa.NET.SDL3;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static unsafe partial class Clips
{
    private static uint _changes;

    public static void Changed() => _changes++;

    private static partial uint Changes() => _changes;

    private static readonly SDLClipboardDataCallback GiveCallback = Give;
    private static readonly SDLClipboardCleanupCallback DropCallback = Drop;

    public static partial bool PutPicture(uint[] pixels, int width, int height)
    {
        var png = GCHandle.Alloc(PngWriter.Encode(pixels, width, height), GCHandleType.Pinned);
        fixed (byte* type = "image/png\0"u8)
            return SDL.SetClipboardData(GiveCallback, DropCallback, GCHandle.ToIntPtr(png), &type, 1);
    }

    private static void* Give(void* png, byte* type, nuint* size)
    {
        var file = GCHandle.FromIntPtr((nint)png);
        *size = (nuint)((byte[])file.Target!).Length;
        return (void*)file.AddrOfPinnedObject();
    }

    private static void Drop(void* png) => GCHandle.FromIntPtr((nint)png).Free();
}
