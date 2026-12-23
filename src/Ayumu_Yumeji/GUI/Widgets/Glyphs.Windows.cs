using System.Numerics;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static partial class Glyphs
{
    public const bool Drawn = false;

    private static readonly Dictionary<Glyph, string> Chars = [];

    private static partial void Symbol(Glyph glyph, Vector2 corner, float side, uint color)
    {
        if (!Chars.TryGetValue(glyph, out string? text)) Chars[glyph] = text = ((char)glyph).ToString();
        ImGui.GetWindowDrawList().AddText(new Vector2(corner.X, corner.Y + side - MathF.Round(ImGui.GetFontBaked().Ascent)), color, text);
    }
}
