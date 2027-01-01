using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal readonly record struct MapMotion(int Water, int Animated, long EventTicks);

internal static class MapCanvas
{
    public static void Chunks(ImDrawListPtr dl, MapScene scene, in MapOnScreen view, in SquareRange chunks, MapMotion motion, bool above, ref int budget)
    {
        float side = MapScene.ChunkTiles * view.Tile;
        for (int cy = chunks.Y0; cy <= chunks.Y1; cy++)
            for (int cx = chunks.X0; cx <= chunks.X1; cx++)
                if (scene.Chunk(cx, cy, motion.Water, motion.Animated, view.Zoom, ref budget) is { } chunk && (above ? chunk.Above : chunk.Below) is { } picture)
                {
                    Vector2 at = view.TopLeft + new Vector2(cx, cy) * side;
                    dl.AddImage(picture.Ref, at, at + new Vector2(chunk.Width, chunk.Height) * view.Zoom);
                }
    }

    public static void Sprites(ImDrawListPtr dl, MapScene scene, ReadOnlySpan<(MapEvent Event, EventPage? Page)> shown, in MapOnScreen view, long ticks, int alpha, bool above)
    {
        foreach (var (ev, page) in shown)
            if (page != null && page.Layer >= 2 == above) Sprite(dl, scene, ev, page, view, ticks, alpha);
    }

    public static void Layers(ImDrawListPtr dl, MapScene scene, ReadOnlySpan<(MapEvent Event, EventPage? Page)> shown, ReadOnlySpan<MapOnScreen> views, MapMotion motion, int alpha,
                              ref int budget)
    {
        for (int layer = 0; layer < 2; layer++)
        {
            foreach (ref readonly var view in views) Chunks(dl, scene, view, view.Chunks(scene), motion, above: layer == 1, ref budget);
            foreach (ref readonly var view in views) Sprites(dl, scene, shown, view, motion.EventTicks, alpha, above: layer == 1);
        }
    }

    public static void WholeMap(ImDrawListPtr dl, MapScene scene, AppSettings settings, ReadOnlySpan<(MapEvent Event, EventPage? Page)> shown, bool editor, in MapOnScreen view)
    {
        var map = scene.Map;
        Vector2 end = view.MapEnd(map);
        dl.AddRectFilled(view.TopLeft, end, Rgba(0, 0, 0));
        scene.NextFrame();
        Sampling.Pixel(dl);
        if (settings.ShowParallax && scene.Parallax is { } back) Parallax(dl, back, map, view, Vector2.Zero);
        int budget = MapScene.FrameBudget;
        Layers(dl, scene, editor ? [] : shown, [view], default, 255, ref budget);
        Sampling.Smooth(dl);
        var squares = view.Squares(map);
        if (settings.ShowGrid && view.Tile >= 6f) SquareGrid(dl, scene, view, squares);
        dl.AddOutline(view.TopLeft - Vector2.One, end + Vector2.One, GameArt.Edge);
        EventBoxes(dl, scene, shown, view, squares, editor, settings.ShowEventMarks, 255);
    }

    public static void Parallax(ImDrawListPtr dl, Texture parallax, Map map, in MapOnScreen view, Vector2 shift, Vector2? tiledFrom = null)
    {
        Vector2 step = new Vector2(parallax.Width, parallax.Height) * view.Zoom;
        Vector2 clipMin = Vector2.Max(view.Origin, view.TopLeft), clipMax = Vector2.Min(view.End, view.MapEnd(map));
        if (clipMax.X <= clipMin.X || clipMax.Y <= clipMin.Y) return;
        dl.PushClipRect(clipMin, clipMax, true);
        Vector2 first = (tiledFrom ?? view.TopLeft) + shift * view.Zoom;
        int ix0 = (int)MathF.Floor((clipMin.X - first.X) / step.X), ix1 = (int)MathF.Floor((clipMax.X - first.X) / step.X);
        int iy0 = (int)MathF.Floor((clipMin.Y - first.Y) / step.Y), iy1 = (int)MathF.Floor((clipMax.Y - first.Y) / step.Y);
        for (int iy = iy0; iy <= iy1; iy++)
            for (int ix = ix0; ix <= ix1; ix++)
            {
                Vector2 at = first + new Vector2(ix, iy) * step;
                dl.AddImage(parallax.Ref, at, at + step);
            }
        dl.PopClipRect();
    }

    private static readonly uint BorderLight = Rgba(255, 207, 0, 150), BorderDark = Rgba(0, 0, 0, 120);

    public static void Border(ImDrawListPtr dl, Vector2 mapMin, Vector2 mapMax, float z)
    {
        float line = MathF.Max(1f, MathF.Round(z));
        Ring(dl, mapMin, mapMax, line, BorderLight);
        Ring(dl, mapMin - new Vector2(line), mapMax + new Vector2(line), line, BorderDark);
    }

    private static void Ring(ImDrawListPtr dl, Vector2 min, Vector2 max, float width, uint color)
    {
        dl.AddRectFilled(min - new Vector2(width), new Vector2(max.X + width, min.Y), color);
        dl.AddRectFilled(new Vector2(min.X - width, max.Y), max + new Vector2(width), color);
        dl.AddRectFilled(new Vector2(min.X - width, min.Y), new Vector2(min.X, max.Y), color);
        dl.AddRectFilled(new Vector2(max.X, min.Y), new Vector2(max.X + width, max.Y), color);
    }

    public static void Sprite(ImDrawListPtr dl, MapScene scene, MapEvent ev, EventPage page, in MapOnScreen view, long ticks, int alpha)
    {
        bool anySize = CharSetGrid.AnySize(page.CharSet);
        var at = scene.Map.Square(ev.X, ev.Y, view.Loops);
        if (!anySize && Outside(at, 24, 32, view)) return;
        if (scene.GameSprite(page, ticks) is not { } sprite || anySize && Outside(at, sprite.Width, sprite.Height, view)) return;
        SpriteImage(dl, sprite, page, SpriteAt(at, sprite.Width, sprite.Height, view), view.Zoom, alpha);
    }

    private static Vector2 SpriteAt((int X, int Y) at, int width, int height, in MapOnScreen view) =>
        view.TopLeft + new Vector2(at.X * 16f + 8f - width / 2, at.Y * 16f + 16f - height) * view.Zoom;

    private static bool Outside((int X, int Y) at, int width, int height, in MapOnScreen view)
    {
        Vector2 min = SpriteAt(at, width, height, view), max = min + new Vector2(width, height) * view.Zoom;
        return max.X <= view.Origin.X || max.Y <= view.Origin.Y || min.X >= view.End.X || min.Y >= view.End.Y;
    }

    public static void SpriteAlone(ImDrawListPtr dl, Sprite sprite, EventPage page, Vector2 min, float z)
    {
        if (z >= 1f) Sampling.Pixel(dl);
        SpriteImage(dl, sprite, page, min, z, 255);
        if (z >= 1f) Sampling.Smooth(dl);
    }

    private static void SpriteImage(ImDrawListPtr dl, Sprite sprite, EventPage page, Vector2 min, float z, int alpha) =>
        dl.AddImage(sprite.Texture.Ref, min, min + new Vector2(sprite.Width, sprite.Height) * z, sprite.Uv0, sprite.Uv1,
                    Faded(page.Translucent ? (uint)EventPage.TranslucentAlpha << 24 | 0xFFFFFFu : 0xFFFFFFFFu, alpha));

    public static float BoxInset(float z) => z >= 0.375f ? MathF.Max(1f, MathF.Round(2f * z)) : 0f;

    public static (int Num, int Den) Reduced(int num, int den)
    {
        int most = num, rest = den;
        while (rest != 0) (most, rest) = (rest, most % rest);
        return (num / most, den / most);
    }

    public static void SquareGrid(ImDrawListPtr dl, MapScene scene, in MapOnScreen view, in SquareRange squares)
    {
        int across = squares.X1 - squares.X0 + 2, down = squares.Y1 - squares.Y0 + 2;
        if (across < 2 || down < 2) return;
        uint dark = Rgba(0, 0, 0, 56), light = Rgba(255, 255, 255, 28);
        Span<float> xs = across <= 512 ? stackalloc float[across] : new float[across];
        Span<float> ys = down <= 512 ? stackalloc float[down] : new float[down];
        for (int i = 0; i < across; i++) xs[i] = Snap(view.At(squares.X0 + i, 0f)).X;
        for (int j = 0; j < down; j++) ys[j] = Snap(view.At(0f, squares.Y0 + j)).Y;
        foreach (float x in xs) Band(dl, new Vector2(x - 1f, ys[0] - 1f), new Vector2(x + 1f, ys[^1] + 1f), dark, light);
        if (float.IsInteger(view.Tile) && view.Tile <= 32f)
        {
            GridDashes(dl, scene.GridDashes((int)view.Tile), xs[0] - 1f, xs[^1] - 1f, ys, dark, light);
            return;
        }
        foreach (float y in ys)
            for (int i = 0; i + 1 < across; i++) Band(dl, new Vector2(xs[i] + 1f, y - 1f), new Vector2(xs[i + 1] - 1f, y + 1f), dark, light);

        static void Band(ImDrawListPtr dl, Vector2 min, Vector2 max, uint dark, uint light)
        {
            dl.AddRectFilled(min, max, dark);
            dl.AddRectFilled(min, max, light);
        }
    }

    private static void GridDashes(ImDrawListPtr dl, Texture dashes, float left, float right, ReadOnlySpan<float> ys, uint dark, uint light)
    {
        Sampling.Pixel(dl);
        foreach (float y in ys)
            for (float x = left; x < right; x += dashes.Width)
            {
                float width = MathF.Min(dashes.Width, right - x);
                Vector2 min = new(x, y - 1f), max = new(x + width, y + 1f), uv = new(width / dashes.Width, 1f);
                dl.AddImage(dashes.Ref, min, max, Vector2.Zero, uv, dark);
                dl.AddImage(dashes.Ref, min, max, Vector2.Zero, uv, light);
            }
        Sampling.Smooth(dl);
    }

    private static void EditorBox(ImDrawListPtr dl, MapScene scene, EventPage? page, Vector2 min, Vector2 max, bool framed, bool pictures, int num, int den, int alpha)
    {
        if (framed) dl.AddOutline(min - Vector2.One, max + Vector2.One, Faded(Rgba(0, 0, 0, 150), alpha));
        if (pictures && page != null && scene.EditorSprite(page, num, den) is { } sprite)
        {
            if (sprite.Backing != 0) dl.AddRectFilled(min, max, Faded(sprite.Backing, alpha));
            dl.AddImage(sprite.Texture.Ref, min, max, sprite.Uv0, sprite.Uv1, Faded(0xFFFFFFFFu, alpha));
        }
        else dl.AddRectFilled(min, max, Faded(TriggerColor(page, 56), alpha));
        dl.AddOutline(min, max, Faded(TriggerColor(page, 240), alpha));
    }

    public static (MapEvent Event, EventPage? Page)[] Shown(Map map, IPageState pages, bool editor, bool is2003) =>
        [.. from ev in map.Events.Values
            let page = editor ? ev.Pages.FirstOrDefault() : PageRules.Active(ev, pages, is2003)
            let at = map.Square(ev.X, ev.Y)
            orderby MapPicture.Depth(page, at.X, at.Y)
            select (ev, page)];

    public static void EventBoxes(ImDrawListPtr dl, MapScene scene, ReadOnlySpan<(MapEvent Event, EventPage? Page)> shown, in MapOnScreen view, in SquareRange squares, bool editor, bool marks, int alpha)
    {
        float tile = view.Tile, inset = BoxInset(view.Zoom);
        var (num, den) = Reduced((int)MathF.Round(view.Zoom * 2f), 4);
        bool pictures = editor && tile >= 8f && num > 0;
        if (pictures) Sampling.Pixel(dl);
        foreach (var (ev, page) in shown)
        {
            if (!squares.Holds(ev.X, ev.Y)) continue;
            Vector2 square = view.At(ev.X, ev.Y);
            Vector2 min = square + new Vector2(inset), max = square + new Vector2(tile - inset);
            if (editor) EditorBox(dl, scene, page, min, max, inset >= 2f, pictures, num, den, alpha);
            else if (marks && tile >= 3f && (page == null || scene.DrawsNothing(page)))
            {
                dl.AddRectFilled(min, max, Faded(TriggerColor(page, page == null ? 26 : 46), alpha));
                dl.AddOutline(min, max, Faded(TriggerColor(page, page == null ? 110 : 200), alpha));
            }
        }
        if (pictures) Sampling.Smooth(dl);
    }

    public static void Graphic(ImDrawListPtr dl, MapScene? scene, EventPage page, Vector2 at, Vector2 box, long ticks)
    {
        dl.AddRectFilled(at, at + box, Rgba(0, 0, 0));
        if (scene?.GameSprite(page, ticks) is { } sprite)
        {
            Vector2 size = new(sprite.Width, sprite.Height);
            float zoom = PixelFit(box, size, PixelZoom(2f));
            SpriteAlone(dl, sprite, page, Snap(at + (box - size * zoom) * 0.5f), zoom);
        }
        dl.AddOutline(at, at + box, ImGui.GetColorU32(ImGuiCol.Border));
    }

    public static void EventCircle(ImDrawListPtr dl, Vector2 square, float z)
    {
        int stroke = Math.Max(1, (int)MathF.Round(z));
        float radius = MathF.Floor(5.5f * z);
        if (radius < stroke) return;
        uint color = Rgba(255, 255, 255, MapScene.SeeThroughAlpha);
        Vector2 middle = square + new Vector2(8f * z);
        // ImGui strokes a circle half a pixel inside the radius it is given.
        dl.AddCircle(middle, radius - stroke * 0.5f + 0.5f, color, 0, stroke);
        if (z < 1f) return;
        float wide = MathF.Round(4f * z), high = MathF.Round(6f * z), bar = Whole((high - stroke) * 0.5f);
        Vector2 e = Snap(middle - new Vector2(wide, high) * 0.5f);
        dl.AddRectFilled(e, e + new Vector2(wide, stroke), color);
        dl.AddRectFilled(e + new Vector2(0f, bar), e + new Vector2(wide, bar + stroke), color);
        dl.AddRectFilled(e + new Vector2(0f, high - stroke), e + new Vector2(wide, high), color);
        dl.AddRectFilled(e + new Vector2(0f, stroke), e + new Vector2(stroke, bar), color);
        dl.AddRectFilled(e + new Vector2(0f, bar + stroke), e + new Vector2(stroke, high - stroke), color);
    }

    public static uint Faded(uint color, int alpha) => color & 0xFFFFFFu | (color >> 24) * (uint)alpha / 255u << 24;

    public static void AreaFrame(ImDrawListPtr dl, Vector2 min, Vector2 max)
    {
        uint light = Rgba(255, 255, 128), dark = Rgba(32, 32, 32);
        dl.AddOutline(min, max, light);
        dl.AddOutline(min + Vector2.One, max - Vector2.One, dark);
        if (max.X - min.X < 12f || max.Y - min.Y < 12f) return;
        dl.AddOutline(min + new Vector2(4f), max - new Vector2(4f), light);
        dl.AddOutline(min + new Vector2(5f), max - new Vector2(5f), dark);
    }

    public readonly record struct RimSquare(int X, int Y, int Touches);

    private static readonly (int X, int Y)[] Around = [(-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, -1), (-1, 1), (1, 1)];

    public static RimSquare[] Rim(IReadOnlySet<(int X, int Y)> squares, Map? loops = null)
    {
        (int X, int Y) Beside((int X, int Y) at, (int X, int Y) step) => loops?.Square(at.X + step.X, at.Y + step.Y) ?? (at.X + step.X, at.Y + step.Y);

        return [.. squares.SelectMany(at => Around.Select(step => Beside(at, step))).Where(at => !squares.Contains(at)).Distinct()
                          .Select(at => new RimSquare(at.X, at.Y, Around.Select((step, side) => squares.Contains(Beside(at, step)) ? 1 << side : 0).Sum()))];
    }

    public static void SquaresFrame(ImDrawListPtr dl, in MapOnScreen view, RimSquare[] rim, uint color, in SquareRange seen)
    {
        float tile = view.Tile;
        foreach (var (x, y, touches) in rim)
        {
            if (!seen.Holds(x, y)) continue;
            var (min, max) = view.Box(x, y);
            if (tile < 4f)
            {
                dl.AddRectFilled(min, max, color);
                continue;
            }
            bool Touches(int side) => (touches >> side & 1) != 0;
            bool left = Touches(0), right = Touches(1), up = Touches(2), down = Touches(3);
            float l = left ? min.X + 2f : min.X, r = right ? max.X - 2f : max.X, t = up ? min.Y + 2f : min.Y, b = down ? max.Y - 2f : max.Y;
            if (left) dl.AddRectFilled(min, new Vector2(l, max.Y), color);
            if (right) dl.AddRectFilled(new Vector2(r, min.Y), max, color);
            if (up) dl.AddRectFilled(new Vector2(l, min.Y), new Vector2(r, t), color);
            if (down) dl.AddRectFilled(new Vector2(l, b), new Vector2(r, max.Y), color);
            if (!left && !up && Touches(4)) dl.AddRectFilled(min, min + new Vector2(2f), color);
            if (!right && !up && Touches(5)) dl.AddRectFilled(new Vector2(max.X - 2f, min.Y), new Vector2(max.X, min.Y + 2f), color);
            if (!left && !down && Touches(6)) dl.AddRectFilled(new Vector2(min.X, max.Y - 2f), new Vector2(min.X + 2f, max.Y), color);
            if (!right && !down && Touches(7)) dl.AddRectFilled(max - new Vector2(2f), max, color);
        }
    }

    private const double FlashSeconds = 2.5;

    public static bool Flash(ImDrawListPtr dl, Vector2 min, Vector2 max, double since)
    {
        double age = ImGui.GetTime() - since;
        if (age > FlashSeconds) return false;
        int alpha = (int)(200 * (0.5 + 0.5 * Math.Cos(age * 9.0)) * (1.0 - age / FlashSeconds));
        dl.AddOutline(min - new Vector2(3f), max + new Vector2(3f), Rgba(255, 240, 120, Math.Clamp(alpha + 40, 0, 255)), 3f);
        return true;
    }

    public static uint TriggerColor(EventPage? page, int alpha) => page?.Trigger switch
    {
        null => Rgba(150, 150, 150, alpha),
        0 => Rgba(90, 210, 120, alpha),
        1 => Rgba(96, 170, 255, alpha),
        2 => Rgba(90, 210, 210, alpha),
        3 => Rgba(255, 96, 96, alpha),
        _ => Rgba(255, 176, 80, alpha),
    };

    public static readonly uint LabelText = Rgba(223, 226, 232);

    public static void ViewLine(ImDrawListPtr dl, Vector2 origin, float high, uint color, string text, ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers)
    {
        Vector2 pad = new(MathF.Round(Em(0.3f)), MathF.Round(Em(0.18f))), box = ImGui.CalcTextSize(text) + pad * 2f;
        float top = high > 0f ? origin.Y + high - pad.X - box.Y : PanePlace.BesideTabs(origin.Y + pad.X, box.Y, covers);
        Vector2 min = Snap(new Vector2(PanePlace.Uncovered(origin.X, pad.X, top, top + box.Y, covers, wide: pad.X), top));
        dl.AddRectFilled(min, min + box, Rgba(10, 11, 14), pad.Y);
        dl.AddText(min + pad, color, text);
    }

    public static void ViewNote(ImDrawListPtr dl, Vector2 origin, string text, ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers = default) =>
        ViewLine(dl, origin, 0f, ImGui.GetColorU32(Yellow.OnCanvas), text, covers);
}
