using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private static partial (int First, int Last)[] OvalRows(int width, int height)
    {
        unsafe
        {
            var rows = new (int First, int Last)[height];
            Array.Fill(rows, (0, -1));
            nint dc = CreateCompatibleDC(0);
            if (dc == 0) return rows;
            var header = new BitmapInfoHeader { Size = (uint)sizeof(BitmapInfoHeader), Width = width, Height = -height, Planes = 1, BitCount = 32 };
            uint* pixels = null;
            nint picture = CreateDIBSection(dc, &header, 0, &pixels, 0, 0);
            if (picture != 0 && pixels != null)
            {
                nint before = SelectObject(dc, picture);
                SelectObject(dc, GetStockObject(WhiteBrush));
                SelectObject(dc, GetStockObject(WhitePen));
                Ellipse(dc, 0, 0, width, height);
                GdiFlush();
                for (int y = 0; y < height; y++)
                {
                    int first = 0, last = width - 1;
                    while (first < width && (pixels[first + y * width] & 0xFFFFFF) == 0) first++;
                    while (last >= first && (pixels[last + y * width] & 0xFFFFFF) == 0) last--;
                    rows[y] = (first, last);
                }
                SelectObject(dc, before);
            }
            if (picture != 0) DeleteObject(picture);
            DeleteDC(dc);
            return rows;
        }
    }

    private const int WhiteBrush = 0, WhitePen = 6;

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int XPelsPerMeter, YPelsPerMeter;
        public uint ClrUsed, ClrImportant;
    }

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint dc);

    [DllImport("gdi32.dll")]
    private static extern unsafe nint CreateDIBSection(nint dc, BitmapInfoHeader* info, uint usage, uint** bits, nint section, uint offset);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint dc, nint thing);

    [DllImport("gdi32.dll")]
    private static extern nint GetStockObject(int thing);

    [DllImport("gdi32.dll")]
    private static extern bool Ellipse(nint dc, int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    private static extern bool GdiFlush();

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint thing);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint dc);
}
