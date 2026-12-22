using System.Runtime.InteropServices;
using Hexa.NET.SDL3;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static unsafe partial class Clips
{
    private const uint Dib = 8, Movable = 2;
    private const int DibHeader = 40, OpenTries = 5;

    private static partial uint Changes() => GetClipboardSequenceNumber();

    public static partial bool PutPicture(uint[] pixels, int width, int height)
    {
        byte[] png = PngWriter.Encode(pixels, width, height), dib = Bitmap(pixels, width, height);
        nint window = GetActiveWindow();
        for (int tries = 1; !OpenClipboard(window); tries++)
        {
            if (tries == OpenTries) return false;
            Thread.Sleep(10);
        }
        EmptyClipboard();
        bool put = Give(RegisterClipboardFormatW("PNG"), png) & Give(Dib, dib);
        CloseClipboard();
        return put;
    }

    private static byte[] Bitmap(uint[] pixels, int width, int height)
    {
        int row = width * sizeof(uint);
        var dib = new byte[DibHeader + row * height];
        var header = MemoryMarshal.Cast<byte, int>(dib.AsSpan(0, DibHeader));
        (header[0], header[1], header[2], header[3], header[5]) = (DibHeader, width, height, 1 | 32 << 16, row * height);
        fixed (uint* from = pixels)
        fixed (byte* to = dib)
            for (int y = 0; y < height; y++)
                SDL.ConvertPixels(width, 1, SDLPixelFormat.Abgr8888, from + y * width, row, SDLPixelFormat.Argb8888, to + DibHeader + (height - 1 - y) * row, row);
        return dib;
    }

    private static bool Give(uint format, byte[] data)
    {
        nint memory = GlobalAlloc(Movable, (nuint)data.Length);
        if (memory == 0) return false;
        Marshal.Copy(data, 0, GlobalLock(memory), data.Length);
        GlobalUnlock(memory);
        if (SetClipboardData(format, memory) != 0) return true;
        GlobalFree(memory);
        return false;
    }

    [DllImport("user32.dll")]
    private static extern nint GetActiveWindow();

    [DllImport("user32.dll")]
    private static extern bool OpenClipboard(nint window);

    [DllImport("user32.dll")]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll")]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll")]
    private static extern nint SetClipboardData(uint format, nint memory);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormatW(string name);

    [DllImport("kernel32.dll")]
    private static extern nint GlobalAlloc(uint flags, nuint size);

    [DllImport("kernel32.dll")]
    private static extern nint GlobalLock(nint memory);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(nint memory);

    [DllImport("kernel32.dll")]
    private static extern nint GlobalFree(nint memory);

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();
}
