using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class PicturePreview
{
    private const float LeastScale = 1f / 16f, TicksPerSecond = 60f;
    private const int OutsideAlpha = 160;

    private readonly TonedPicture _picture = new();
    private (FrameGrip Grip, Vector2 From, int X, int Y, Vector2 Zoom)? _held;
    private (Vector2 Box, Vector2 Pixels) _scaledFor;
    private float _scale;

    private readonly record struct Stage(Vector2 Middle, Vector2 Pixels, Vector2 Pivot, Vector2 Min, Vector2 Max, float Angle)
    {
        private static Vector2 Turned(Vector2 at, float angle)
        {
            var (sin, cos) = MathF.SinCos(angle);
            return new(at.X * cos - at.Y * sin, at.X * sin + at.Y * cos);
        }

        public Vector2 Corner(float x, float y) => Middle + Turned(new(x, y), Angle);

        public Vector2 Straight(Vector2 way) => Turned(way, -Angle);
    }

    public void Release()
    {
        _picture.Release();
        _held = null;
    }

    private static float Fit(Vector2 box, Vector2 content)
    {
        Vector2 room = (box - new Vector2(Em(2f))) / content;
        float fit = MathF.Min(room.X, room.Y);
        return fit >= 1f ? MathF.Floor(fit) : 1f / MathF.Ceiling(1f / fit);
    }

    public static Vector2 SizeIn(Vector2 room)
    {
        float scale = Fit(room, GameArt.Screen);
        return scale < 0.5f ? default : room with { X = MathF.Min(room.X, MathF.Floor(GameArt.Screen.X * scale * 1.5f)) };
    }

    public void Draw(Game game, ShownPicture shown, (int X, int Y) place, List<int> args, Vector2 size)
    {
        Vector2 at = GameArt.Box("##picture", size), middle = at + new Vector2(MathF.Floor(size.X * 0.5f), MathF.Floor(size.Y * 0.5f));
        var sheet = _picture.Get(game, shown.Name.Length > 0 ? game.Asset("Picture", shown.Name) : null, shown.Keyed, shown.Tone);
        Vector2 pixels = sheet != null ? new(sheet.Width / shown.Columns, sheet.Height / shown.Rows) : default;
        Vector2 pivot = new(MathF.Floor(pixels.X * 0.5f), MathF.Floor(pixels.Y * 0.5f)), zoom = shown.Zoom is { } sized ? new Vector2(sized.Width, sized.Height) / 100f : Vector2.One;
        var (x, y) = shown.MiddleFrom(place, (int)pixels.X, (int)pixels.Y);
        Vector2 half = GameArt.Screen * 0.5f, center = new Vector2(x, y) - half;
        Rescale(size, pixels, center - pivot * zoom, center + (pixels - pivot) * zoom);

        var dl = ImGui.GetWindowDrawList();
        GameArt.ClipInside(dl, at, size);
        Vector2 first = Snap(middle - half * _scale), last = Snap(middle + half * _scale);
        GameArt.EmptyScreen(dl, first, last);
        var stage = new Stage(middle + center * _scale, pixels, pivot, -pivot * zoom * _scale, (pixels - pivot) * zoom * _scale, shown.Angle * MathF.PI / 180f);
        if (sheet != null) DrawPicture(dl, sheet, shown, stage);
        DrawOutside(dl, at, at + size, first, last);
        if (sheet != null || !_picture.Reading) DrawMark(dl, stage);
        dl.PopClipRect();
        Drag(shown, args, stage);
    }

    private void Rescale(Vector2 size, Vector2 pixels, Vector2 min, Vector2 max)
    {
        if (_scaledFor == (size, pixels) && ImGui.IsAnyItemActive()) return;
        _scaledFor = (size, pixels);
        _scale = Math.Clamp(Fit(size, Vector2.Max(Vector2.Abs(min), Vector2.Abs(max)) * 2f), LeastScale, Fit(size, GameArt.Screen));
    }

    private static void DrawPicture(ImDrawListPtr dl, Texture sheet, ShownPicture shown, in Stage stage)
    {
        long frames = (long)shown.Columns * shown.Rows;
        int frame = shown.TicksPerFrame > 0 ? (int)((long)(ImGui.GetTime() * TicksPerSecond) / shown.TicksPerFrame % frames) : shown.Frame;
        if (frame < 0 || frame >= frames) return;
        Vector2 whole = new(sheet.Width, sheet.Height), from = new Vector2(frame % shown.Columns, frame / shown.Columns) * stage.Pixels / whole, to = from + stage.Pixels / whole;
        if (shown.FlipsAcross) (from.X, to.X) = (to.X, from.X);
        if (shown.FlipsDown) (from.Y, to.Y) = (to.Y, from.Y);
        float split = shown.LowerTransparency == shown.Transparency ? 1f : 1f - stage.Pivot.Y / stage.Pixels.Y;
        bool sharp = stage.Max.X - stage.Min.X >= stage.Pixels.X && stage.Max.Y - stage.Min.Y >= stage.Pixels.Y;
        if (sharp) Sampling.Pixel(dl);
        DrawPart(dl, sheet, stage, from, to, 0f, split, shown.Transparency);
        if (split < 1f) DrawPart(dl, sheet, stage, from, to, split, 1f, shown.LowerTransparency);
        if (sharp) Sampling.Smooth(dl);
    }

    private static void DrawPart(ImDrawListPtr dl, Texture sheet, in Stage stage, Vector2 from, Vector2 to, float start, float end, int transparency)
    {
        float top = float.Lerp(stage.Min.Y, stage.Max.Y, start), bottom = float.Lerp(stage.Min.Y, stage.Max.Y, end);
        float first = float.Lerp(from.Y, to.Y, start), last = float.Lerp(from.Y, to.Y, end);
        dl.AddImageQuad(sheet.Ref, stage.Corner(stage.Min.X, top), stage.Corner(stage.Max.X, top), stage.Corner(stage.Max.X, bottom), stage.Corner(stage.Min.X, bottom),
                        new(from.X, first), new(to.X, first), new(to.X, last), new(from.X, last), 0xFFFFFFu | (uint)(255 * (100 - transparency) / 100) << 24);
    }

    private static void DrawOutside(ImDrawListPtr dl, Vector2 min, Vector2 max, Vector2 first, Vector2 last)
    {
        uint veil = MapCanvas.Faded(GameArt.Back, OutsideAlpha);
        dl.AddRectFilled(min, new(max.X, first.Y), veil);
        dl.AddRectFilled(new(min.X, last.Y), max, veil);
        dl.AddRectFilled(new(min.X, first.Y), new(first.X, last.Y), veil);
        dl.AddRectFilled(new(last.X, first.Y), new(max.X, last.Y), veil);
        dl.AddOutline(first, last, GameArt.Edge);
    }

    private static void DrawMark(ImDrawListPtr dl, in Stage stage)
    {
        uint color = ImGui.GetColorU32(Theme.Mark.OnCanvas);
        var (at, min, max) = (stage.Middle, stage.Min, stage.Max);
        if (max.X - min.X < 1f || max.Y - min.Y < 1f)
        {
            float arm = MathF.Round(Em(0.5f));
            dl.AddHLine(at.Y, at.X - arm, at.X + arm, color);
            dl.AddVLine(at.X, at.Y - arm, at.Y + arm, color);
        }
        else if (stage.Angle == 0f) dl.AddOutline(at + min, at + max, color);
        else dl.AddQuad(stage.Corner(min.X, min.Y), stage.Corner(max.X, min.Y), stage.Corner(max.X, max.Y), stage.Corner(min.X, max.Y), color);
    }

    private void Drag(ShownPicture shown, List<int> args, in Stage stage)
    {
        bool known = stage.Pixels is { X: > 0f, Y: > 0f };
        Vector2 mouse = ImGui.GetIO().MousePos, at = stage.Straight(mouse - stage.Middle), origin = shown.OriginFollowsZoom ? new(shown.Origin.X, shown.Origin.Y) : stage.Pivot / stage.Pixels;
        var grip = known && shown.Zoom != null ? FrameGrip.Under(at, stage.Min, stage.Max, origin) : default;
        Vector2 reach = known ? default : new(Em(0.6f));
        bool over = grip.Holds || Inside(at, stage.Min - reach, stage.Max + reach);
        if (MouseActivated() && over) _held = (grip, mouse, args[ShownPicture.XAt], args[ShownPicture.YAt], shown.Zoom is { } zoom ? new(zoom.Width, zoom.Height) : default);
        if (_held is not { } held)
        {
            if (MouseOver() && over) grip.Point(stage.Angle);
            return;
        }
        if (!MouseActive())
        {
            _held = null;
            return;
        }
        held.Grip.Point(stage.Angle);
        Vector2 way = (mouse - held.From) / _scale;
        if (!held.Grip.Holds)
        {
            args[ShownPicture.XAt] = Moved(held.X, way.X);
            args[ShownPicture.YAt] = Moved(held.Y, way.Y);
            return;
        }
        Vector2 growth = held.Grip.Growth(stage.Straight(way), stage.Pixels, origin);
        if (shown.HeightAt is { } heightAt)
        {
            if (held.Grip.X != 0) args[ShownPicture.ZoomAt] = Zoomed(held.Zoom.X, growth.X);
            if (held.Grip.Y != 0) args[heightAt] = Zoomed(held.Zoom.Y, growth.Y);
        }
        else args[ShownPicture.ZoomAt] = Zoomed(held.Zoom.X, MathF.Max(growth.X, growth.Y));

        static int Moved(int from, float way) => Math.Clamp(from + (int)MathF.Round(way), -PlayerLimits.MostInt, PlayerLimits.MostInt);
        static int Zoomed(float from, float growth) => Math.Clamp((int)MathF.Round(from + growth * 100f), 1, ShownPicture.MostZoom);
    }
}
