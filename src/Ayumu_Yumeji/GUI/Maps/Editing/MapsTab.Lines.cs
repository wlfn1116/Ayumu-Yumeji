using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private ((int X, int Y) From, (int X, int Y) To, (int X, int Y) Peak)? _bending;

    private bool Spans => _tool is Tool.Line or Tool.Curve or Tool.Rectangle or Tool.Oval;

    private void BendTo((int X, int Y)? to)
    {
        if (_bending is { } line && to is { } peak) _bending = line with { Peak = peak };
    }

    private void UseShape(Map map, (int X, int Y) from, (int X, int Y) to, bool exact)
    {
        if (_tool is Tool.Rectangle or Tool.Oval) FillShape(map, from, to, exact);
        else if (_tool == Tool.Curve && _bending == null && from != to) _bending = (from, to, to);
        else
        {
            foreach (var (x, y) in LineStamps(from, to)) Stamp(map, x, y, exact);
            _bending = null;
        }
    }

    private HashSet<(int X, int Y)> LineStamps((int X, int Y) from, (int X, int Y) to)
    {
        var squares = _bending is { } line ? TileLine.Curve(line.From, line.To, peak: to) : TileLine.Straight(from, to);
        return [.. squares.Select(at => StampAt(from, at.X, at.Y))];
    }

    private (int Width, int Height) StampSize => Scattered ? (1, 1) : (Current.Width, Current.Height);

    private (int X, int Y) StampAt((int X, int Y) from, int x, int y)
    {
        var (width, height) = StampSize;
        return (x - Map.Wrapped(x - from.X, width), y - Map.Wrapped(y - from.Y, height));
    }

    private void DrawLineOutline(ImDrawListPtr dl, Map map, in MapOnScreen view, (int X, int Y) from, (int X, int Y) to)
    {
        var stamps = LineStamps(from, to);
        var (width, height) = StampSize;
        var reach = Reach(map);
        dl.PushClipRect(view.At(reach.X0, reach.Y0) - Vector2.One, view.At(reach.X1 + 1f, reach.Y1 + 1f) + Vector2.One, true);
        foreach (var (rim, color) in ((float, uint)[])[(1f, OutlineDark), (0f, OutlineLight)])
            foreach (var (x, y) in stamps)
            {
                Vector2 min = Snap(view.At(x, y)), max = Snap(view.At(x + width, y + height));
                bool left = !stamps.Contains((x - width, y)), right = !stamps.Contains((x + width, y)),
                     up = !stamps.Contains((x, y - height)), down = !stamps.Contains((x, y + height));
                if (rim == 0f) dl.AddRectFilled(min, max, OutlineInside);
                min -= new Vector2(left ? rim : 0f, up ? rim : 0f);
                max += new Vector2(right ? rim : 0f, down ? rim : 0f);
                if (left) dl.AddVLine(min.X, min.Y, max.Y, color);
                if (right) dl.AddVLine(max.X - 1f, min.Y, max.Y, color);
                float first = left ? min.X + 1f : min.X, last = right ? max.X - 1f : max.X;
                if (up) dl.AddHLine(min.Y, first, last, color);
                if (down) dl.AddHLine(max.Y - 1f, first, last, color);
            }
        dl.PopClipRect();
    }
}
