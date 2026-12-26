using System.Numerics;

namespace Ayumu_Yumeji.GUI;

internal readonly record struct ListPlace(int Line, Vector2 Scroll, float Script)
{
    public static readonly ListPlace Top = new(-1, Vector2.Zero, 0f);
}
