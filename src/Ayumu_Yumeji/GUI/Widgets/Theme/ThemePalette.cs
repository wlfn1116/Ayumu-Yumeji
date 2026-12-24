using System.Numerics;

using Ayumu_Yumeji.Config;

namespace Ayumu_Yumeji.GUI;

internal sealed record ThemePalette(Vector3 Background, Vector3 Text, Vector3 Accent)
{
    private const float Readable = 4.5f, ReadableOnFill = 2.5f, LeastReadable = 3f;
    private const int Steps = 64;

    public static readonly ThemePalette Dark = Of(AppSettings.ReadyThemes[0].Colors);

    public static ThemePalette Of(ThemeColors colors)
    {
        Vector3 background = UI.FromHex(colors.Background);
        return new ThemePalette(background, Legible(UI.FromHex(colors.Text), background, LeastReadable), UI.FromHex(colors.Accent));
    }

    public bool Light => Luminance(Background) > Luminance(Text);

    public ThemePalette OnCanvas => Light ? new ThemePalette(Text, Background, Accent) : this;

    public Vector3 Mixed(Vector3 dark)
    {
        Vector3 toText = Dark.Text - Dark.Background, toAccent = Dark.Accent - Dark.Background, way = dark - Dark.Background;
        float text = Vector3.Dot(way, toText), accent = Vector3.Dot(way, toAccent), both = Vector3.Dot(toText, toAccent);
        float textAlone = toText.LengthSquared(), accentAlone = toAccent.LengthSquared(), whole = textAlone * accentAlone - both * both;
        (text, accent) = ((text * accentAlone - accent * both) / whole, (accent * textAlone - text * both) / whole);
        return Vector3.Clamp(dark + (Background - Dark.Background) * (1f - text - accent) + (Text - Dark.Text) * text + (Accent - Dark.Accent) * accent,
                             Vector3.Zero, Vector3.One);
    }

    public Vector3 Legible(Vector3 color, Vector3 dark) =>
        Legible(color, Background, MathF.Min(MathF.Min(Readable, Contrast(Text, Background)), Contrast(dark, Dark.Background)));

    public Vector3 TextOver(Vector3 fill)
    {
        var (light, dark) = Light ? (Background, Text) : (Text, Background);
        return Contrast(light, fill) >= ReadableOnFill ? light : Legible(dark, fill, Readable);
    }

    private static Vector3 Legible(Vector3 color, Vector3 background, float least)
    {
        if (Contrast(color, background) >= least) return color;
        float light = (Highest(color) + Lowest(color)) * 0.5f, end = Luminance(color) < Luminance(background) ? 0f : 1f;
        if (Contrast(new Vector3(end), background) < least) end = 1f - end;
        for (int step = 1; step < Steps; step++)
        {
            var shown = Relit(color, light, light + (end - light) * step / Steps);
            if (Contrast(shown, background) >= least) return shown;
        }
        return new Vector3(end);
    }

    private static Vector3 Relit(Vector3 color, float from, float to)
    {
        static float Room(float light) => 1f - MathF.Abs(2f * light - 1f);
        return Highest(color) == Lowest(color) ? new Vector3(to) : new Vector3(to) + (color - new Vector3(from)) * (Room(to) / Room(from));
    }

    private static float Highest(Vector3 color) => MathF.Max(color.X, MathF.Max(color.Y, color.Z));

    private static float Lowest(Vector3 color) => MathF.Min(color.X, MathF.Min(color.Y, color.Z));

    private static float Contrast(Vector3 one, Vector3 other)
    {
        float a = Luminance(one), b = Luminance(other);
        return (MathF.Max(a, b) + 0.05f) / (MathF.Min(a, b) + 0.05f);
    }

    private static float Luminance(Vector3 color)
    {
        static float Linear(float part) => part <= 0.04045f ? part / 12.92f : MathF.Pow((part + 0.055f) / 1.055f, 2.4f);
        return 0.2126f * Linear(color.X) + 0.7152f * Linear(color.Y) + 0.0722f * Linear(color.Z);
    }
}
