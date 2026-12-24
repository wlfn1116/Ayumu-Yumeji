using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

namespace Ayumu_Yumeji.GUI;

internal readonly record struct FrameGrip(int X, int Y)
{
    public static readonly Vector2 Center = new(0.5f);

    public bool Holds => X != 0 || Y != 0;

    public static FrameGrip Under(Vector2 at, Vector2 min, Vector2 max, Vector2 origin)
    {
        Vector2 outside = new(MathF.Round(Em(0.3f))), inside = Vector2.Min(outside, (max - min) * 0.25f);
        if (!Inside(at, min - outside, max + outside)) return default;
        return new(Side(at.X, min.X + inside.X, max.X - inside.X, origin.X), Side(at.Y, min.Y + inside.Y, max.Y - inside.Y, origin.Y));

        static int Side(float at, float first, float last, float origin) => at < first && origin > 0f ? -1 : at >= last && origin < 1f ? 1 : 0;
    }

    public void Point(float angle = 0f)
    {
        int eighth = (int)MathF.Round((MathF.Atan2(Y, X) + angle) / MathF.PI * 4f);
        ImGui.SetMouseCursor(!Holds ? ImGuiMouseCursor.ResizeAll
            : ((eighth % 4 + 4) % 4) switch { 0 => ImGuiMouseCursor.ResizeEw, 1 => ImGuiMouseCursor.ResizeNwse, 2 => ImGuiMouseCursor.ResizeNs, _ => ImGuiMouseCursor.ResizeNesw });
    }

    public Vector2 Growth(Vector2 way, Vector2 size, Vector2 origin)
    {
        float across = Part(X, way.X / size.X, origin.X), down = Part(Y, way.Y / size.Y, origin.Y);
        return X == 0 ? new(down) : Y == 0 ? new(across) : new(across, down);

        static float Part(int side, float way, float origin) => side == 0 ? 0f : way / (MathF.Max(side, 0f) - origin);
    }
}
