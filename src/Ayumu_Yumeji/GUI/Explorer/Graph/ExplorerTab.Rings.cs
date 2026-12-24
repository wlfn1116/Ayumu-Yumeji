using System.Numerics;
using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private const float RingEdge = 85f;

    private ReadOnlySpan<MapArrangement.Ring> ShownRings
    {
        get
        {
            int shown = _rings.Length;
            if (work.Settings.ExplorerDepthLimit)
                while (shown > 0 && _rings[shown - 1].Distance > work.Settings.ExplorerDepth) shown--;
            return _rings.AsSpan(0, shown);
        }
    }

    private void DrawRings(ImDrawListPtr dl, bool numbers)
    {
        Vector2 start = _view.Middle - _view.Center * _view.Zoom;
        uint line = Hex(0x8C95A6, 0.14f), text = Hex(0xB4BCC8);
        float size = ImGui.GetFontSize(), last = -1000f;
        foreach (var ring in ShownRings)
        {
            float radius = (ring.Outer + RingEdge) * _view.Zoom;
            if (!numbers)
            {
                dl.AddCircle(start, radius, line, radius > 600f ? 256 : 96, 1f);
                continue;
            }
            if (radius - last < size * 1.6f) continue;
            last = radius;
            string number = ring.Distance.ToString();
            Vector2 extent = ImGui.CalcTextSize(number), at = new(MathF.Round(start.X - extent.X * 0.5f), MathF.Round(start.Y - radius - extent.Y * 0.5f));
            dl.AddRectFilled(at - new Vector2(3f, 0f), at + extent + new Vector2(3f, 0f), GameArt.Back);
            dl.AddText(at, text, number);
        }
    }
}
