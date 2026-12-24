using System.Numerics;
using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static class ColorSample
{
    private const int HueCount = 48;

    private static readonly Picture Hues = AllHues();

    private static Picture AllHues()
    {
        var hues = new uint[HueCount];
        for (int i = 0; i < hues.Length; i++)
        {
            float sixth = i * 6f / hues.Length;
            static byte Part(float turn) => (byte)(Math.Clamp(MathF.Abs((turn % 6f + 6f) % 6f - 3f) - 1f, 0f, 1f) * 255f + 0.5f);
            hues[i] = Picture.Rgba(Part(sixth), Part(sixth - 2f), Part(sixth - 4f));
        }
        return new Picture(hues.Length, 1, hues);
    }

    public static void Tint(float width, Tone tone)
    {
        Vector2 size = new(width, ImGui.GetFrameHeight()), at = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);
        var dl = ImGui.GetWindowDrawList();
        uint[] toned = tone.On(Hues).Pixels;
        for (int i = 0; i < toned.Length; i++)
        {
            float x0 = MathF.Floor(at.X + size.X * i / toned.Length), x1 = MathF.Floor(at.X + size.X * (i + 1) / toned.Length);
            dl.AddRectFilled(new Vector2(x0, at.Y), new Vector2(x1, at.Y + size.Y), ImGui.GetColorU32(toned[i]));
        }
    }

    public static void Flash(float width, int red, int green, int blue, int value)
    {
        Vector2 size = new(width, ImGui.GetFrameHeight()), at = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);
        float strength = Math.Clamp(value, 0, 31) / 31f;
        static float Part(int part) => Math.Clamp(part, 0, 31) / 31f;
        var color = new Vector4(Part(red) * strength, Part(green) * strength, Part(blue) * strength, 1f);
        ImGui.GetWindowDrawList().AddRectFilled(at, at + size, ImGui.GetColorU32(color));
    }
}
