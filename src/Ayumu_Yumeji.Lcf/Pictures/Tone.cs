namespace Ayumu_Yumeji.Lcf;

public readonly record struct Tone(int Red, int Green, int Blue, int Saturation)
{
    public static readonly Tone None = new(100, 100, 100, 100), White = new(200, 200, 200, 100);

    private const int Plain = 128, PlainStrength = 1024;

    public Picture On(Picture picture)
    {
        if (this == None) return picture;
        Span<byte> reds = stackalloc byte[256], greens = stackalloc byte[256], blues = stackalloc byte[256];
        for (int value = 0; value < 256; value++) (reds[value], greens[value], blues[value]) = (Tinted(value, Red), Tinted(value, Green), Tinted(value, Blue));
        int level = Level(Saturation), strength = level > Plain ? PlainStrength + (level - Plain) * 16 : level * 8;
        var pixels = new uint[picture.Pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            uint pixel = picture.Pixels[i];
            int red = (int)(pixel & 0xFF), green = (int)(pixel >> 8 & 0xFF), blue = (int)(pixel >> 16 & 0xFF);
            if (strength != PlainStrength)
            {
                int grey = (7471 * blue + 38470 * green + 19595 * red) >> 16;
                (red, green, blue) = (Saturated(red, grey, strength), Saturated(green, grey, strength), Saturated(blue, grey, strength));
            }
            pixels[i] = pixel & 0xFF000000u | reds[red] | (uint)greens[green] << 8 | (uint)blues[blue] << 16;
        }
        return new Picture(picture.Width, picture.Height, pixels);
    }

    private static int Level(int percent) => Math.Clamp(percent, 0, 1000) * Plain / 100;

    private static byte Tinted(int value, int percent)
    {
        int level = Math.Min(Level(percent), 255);
        return (byte)(level <= Plain ? Math.Min(2 * level * value / 255, 255) : 255 - 2 * (255 - level) * (255 - value) / 255);
    }

    private static int Saturated(int value, int grey, int strength) => Math.Clamp(grey * 1024 + (value - grey) * strength >> 10, 0, 255);
}
