namespace Ayumu_Yumeji.Lcf;

public sealed class Picture(int width, int height, uint[] pixels)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public uint[] Pixels { get; } = pixels;

    public static uint Rgba(byte r, byte g, byte b, byte a = 255) => (uint)(r | g << 8 | b << 16 | a << 24);

    public static uint Over(uint top, uint under, uint alpha)
    {
        if (under >> 24 == 0) return top & 0xFFFFFFu | alpha << 24;
        uint rest = 255 - alpha;
        return ((top & 0xFF) * alpha + (under & 0xFF) * rest) / 255 | ((top >> 8 & 0xFF) * alpha + (under >> 8 & 0xFF) * rest) / 255 << 8 |
               ((top >> 16 & 0xFF) * alpha + (under >> 16 & 0xFF) * rest) / 255 << 16 | 0xFF000000u;
    }

    public static uint Unmultiplied(uint pixel)
    {
        uint alpha = pixel >> 24;
        if (alpha is 0 or 255) return pixel;
        uint Whole(int shift) => Math.Min(255, ((pixel >> shift & 0xFF) * 255 + alpha / 2) / alpha) << shift;
        return Whole(0) | Whole(8) | Whole(16) | alpha << 24;
    }

    public static (float R, float G, float B) OfHue(int sixth, float high, float between, float low) => sixth switch
    {
        0 => (high, between, low), 1 => (between, high, low), 2 => (low, high, between), 3 => (low, between, high), 4 => (between, low, high), _ => (high, low, between),
    };

    public Picture HueShifted(int degrees)
    {
        degrees = (degrees % 360 + 360) % 360;
        if (degrees == 0) return this;
        var shifted = new uint[Pixels.Length];
        for (int i = 0; i < Pixels.Length; i++)
        {
            uint pixel = Pixels[i];
            int r = (int)(pixel & 0xFF), g = (int)(pixel >> 8 & 0xFF), b = (int)(pixel >> 16 & 0xFF);
            int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), chroma = max - min;
            if (chroma == 0)
            {
                shifted[i] = pixel;
                continue;
            }
            float hue = max == r ? (g - b) / (float)chroma % 6f : max == g ? (b - r) / (float)chroma + 2f : (r - g) / (float)chroma + 4f;
            hue = ((hue * 60f + degrees) % 360f + 360f) % 360f / 60f;
            float c = chroma, x = c * (1f - MathF.Abs(hue % 2f - 1f));
            var (tr, tg, tb) = OfHue((int)hue, c, x, 0f);
            shifted[i] = Rgba((byte)MathF.Round(tr + min), (byte)MathF.Round(tg + min), (byte)MathF.Round(tb + min), (byte)(pixel >> 24));
        }
        return new Picture(Width, Height, shifted);
    }

    public Picture Within(int side)
    {
        if (Width <= side && Height <= side) return this;
        int width = Math.Min(Width, side), height = Math.Min(Height, side);
        var fitted = new uint[width * height];
        for (int y = 0; y < height; y++)
        {
            var row = Pixels.AsSpan((int)((2L * y + 1) * Height / (2L * height)) * Width, Width);
            for (int x = 0; x < width; x++) fitted[y * width + x] = row[(int)((2L * x + 1) * Width / (2L * width))];
        }
        return new Picture(width, height, fitted);
    }

    public Picture Scaled(int num, int den)
    {
        int width = Width * num / den, height = Height * num / den;
        var scaled = new uint[width * height];
        ulong area = (ulong)(den * den);
        for (int y = 0; y < height; y++)
        {
            int top = y * den, bottom = top + den;
            for (int x = 0; x < width; x++)
            {
                int left = x * den, right = left + den;
                ulong r = 0, g = 0, b = 0, a = 0;
                for (int v = top / num; v * num < bottom; v++)
                {
                    int tall = Math.Min(bottom, (v + 1) * num) - Math.Max(top, v * num);
                    for (int u = left / num; u * num < right; u++)
                    {
                        uint pixel = Pixels[v * Width + u];
                        ulong weight = (ulong)(tall * (Math.Min(right, (u + 1) * num) - Math.Max(left, u * num))) * (pixel >> 24);
                        r += (pixel & 0xFF) * weight;
                        g += (pixel >> 8 & 0xFF) * weight;
                        b += (pixel >> 16 & 0xFF) * weight;
                        a += weight;
                    }
                }
                if (a > 0) scaled[y * width + x] = (uint)(r / a | g / a << 8 | b / a << 16 | a / area << 24);
            }
        }
        return new Picture(width, height, scaled);
    }
}
