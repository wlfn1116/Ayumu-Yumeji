using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private readonly List<MapOnScreen> _copies = [], _repeats = [];

    private bool Around => work.Settings.ShowLoopCopies;

    private (int Across, int Down) LoopCopies(Map map)
    {
        int rings = Around ? Math.Clamp(work.Settings.LoopCopyRings, 1, 99) : 0;
        return (map.LoopsHorizontally ? rings : 0, map.LoopsVertically ? rings : 0);
    }

    private (int X, int Y) Own(Map map, (int X, int Y) at) => map.Square(at.X, at.Y, Around);

    private SquareRange Reach(Map map)
    {
        var (across, down) = LoopCopies(map);
        return new(-across * map.Width, (across + 1) * map.Width - 1, -down * map.Height, (down + 1) * map.Height - 1);
    }

    private SquareRange CopyRange(Map map)
    {
        var reach = Reach(map);
        bool across = reach.X0 < 0, down = reach.Y0 < 0;
        return new(across ? reach.X0 : int.MinValue, across ? reach.X1 : int.MaxValue, down ? reach.Y0 : int.MinValue, down ? reach.Y1 : int.MaxValue);
    }

    private (int X, int Y)? Inside(Map map, (int X, int Y, int Width, int Height) area, (int X, int Y) square)
    {
        var (x, y) = Own(map, (square.X - area.X, square.Y - area.Y));
        return x >= 0 && y >= 0 && x < area.Width && y < area.Height ? (area.X + x, area.Y + y) : null;
    }

    private (int X, int Y) Nearest(Map map, (int X, int Y) square, (int X, int Y) to)
    {
        int halfX = map.Width / 2, halfY = map.Height / 2;
        var (x, y) = Own(map, (square.X - to.X + halfX, square.Y - to.Y + halfY));
        return (to.X + x - halfX, to.Y + y - halfY);
    }

    private (int X, int Y) CopyNear(Map map, (int X, int Y) square, (int X, int Y) to)
    {
        var at = Nearest(map, square, to);
        return Reach(map).Holds(at.X, at.Y) ? at : square;
    }

    private void FindCopies(MapScene scene, in MapOnScreen view)
    {
        static (int First, int Last) Along(int rings, int first, int last) => rings > 0 ? (Math.Max(-rings - 1, first - 1), last) : (0, 0);

        var map = scene.Map;
        var (across, down) = LoopCopies(map);
        var seen = view.Wider(scene.LargestSprite * view.Zoom).InSight(new Vector2(map.Width, map.Height) * view.Tile, (-across - 1, across + 1), (-down - 1, down + 1));
        var (left, right) = Along(across, seen.X0, seen.X1);
        var (top, bottom) = Along(down, seen.Y0, seen.Y1);
        _copies.Clear();
        _repeats.Clear();
        for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
            {
                var copy = view with { TopLeft = view.At(x * map.Width, y * map.Height) };
                _repeats.Add(copy);
                if ((x, y) != (0, 0) && seen.Holds(x, y) && Math.Abs(x) <= across && Math.Abs(y) <= down) _copies.Add(copy);
            }
    }

    private void ClipToCopies(ImDrawListPtr dl, Map map, in MapOnScreen view)
    {
        var range = CopyRange(map);
        var rim = new Vector2(2f);
        dl.PushClipRect(view.At(range.X0, range.Y0) - rim, view.At(range.X1 + 1f, range.Y1 + 1f) + rim, true);
    }

    private void DrawFrames(ImDrawListPtr dl, Map map, in MapOnScreen view, MapCanvas.RimSquare[] rim, uint color)
    {
        if (rim.Length == 0) return;
        ClipToCopies(dl, map, view);
        foreach (var copy in _repeats) MapCanvas.SquaresFrame(dl, copy, rim, color, copy.Squares(SquareRange.All));
        dl.PopClipRect();
    }

    private void DrawCopies(ImDrawListPtr dl, Game game, MapScene scene, in MapOnScreen view, ReadOnlySpan<(MapEvent Event, EventPage? Page)> sprites, Texture? back, Vector2 shift,
                            MapMotion motion, ref int budget)
    {
        var map = scene.Map;
        var copies = CollectionsMarshal.AsSpan(_copies);
        foreach (ref readonly var copy in copies)
        {
            dl.AddRectFilled(copy.TopLeft, copy.MapEnd(map), Rgba(0, 0, 0));
            if (back != null) MapCanvas.Parallax(dl, back, map, copy, shift, tiledFrom: view.TopLeft);
        }
        MapCanvas.Layers(dl, scene, sprites, copies, motion, EventAlpha, ref budget);
        Sampling.Smooth(dl);
        foreach (ref readonly var copy in copies) DrawCopyMarks(dl, game, scene, copy);
        uint veil = MapCanvas.Faded(GameArt.Back, 255 - CopyAlpha);
        foreach (ref readonly var copy in copies) dl.AddRectFilled(Vector2.Max(copy.TopLeft, view.Origin), Vector2.Min(copy.MapEnd(map), view.End), veil);
        Sampling.Pixel(dl);
    }

    private int CopyAlpha => AlphaOf(work.Settings.LoopCopyOpacity);

    private static int AlphaOf(float opacity) => Math.Clamp((int)MathF.Round(opacity * 255f), 0, 255);
}
