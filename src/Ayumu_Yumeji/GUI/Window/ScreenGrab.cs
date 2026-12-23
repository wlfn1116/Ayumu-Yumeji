using System.Numerics;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static class ScreenGrab
{
    private static Ask? _ask;

    internal sealed record Ask(ImDrawListPtr Drawing, bool Own, Vector2 Min, Vector2 Size, Vector2 Scale, Action<uint[], int, int> Done);

    public static void Part(ImDrawListPtr drawing, Vector2 min, Vector2 size, Action<uint[], int, int> done) =>
        _ask = new Ask(drawing, false, min, size, ImGui.GetIO().DisplayFramebufferScale, done);

    public static void Draw(Vector2 size, Action<ImDrawListPtr> draw, Action<uint[], int, int> done)
    {
        var drawing = ImGui.ImDrawList(ImGui.GetDrawListSharedData());
        drawing._ResetForNewFrame();
        drawing.PushTexture(ImGui.GetIO().Fonts.TexRef);
        drawing.PushClipRect(Vector2.Zero, size);
        draw(drawing);
        _ask = new Ask(drawing, true, Vector2.Zero, size, Vector2.One, done);
    }

    internal static Ask? Take()
    {
        var ask = _ask;
        _ask = null;
        return ask;
    }
}
