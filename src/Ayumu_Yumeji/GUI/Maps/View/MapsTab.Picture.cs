using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private int EventAlpha => _layer == EditLayer.Events ? 255 : MapScene.SeeThroughAlpha;

    private void DrawPicture(ImDrawListPtr dl, Game game, MapScene scene, in MapOnScreen view)
    {
        var settings = work.Settings;
        var map = scene.Map;
        RefreshShown(game, map);
        RefreshLinks(map);
        dl.ChannelsSplit(3);
        dl.AddRectFilled(view.TopLeft, view.MapEnd(map), Rgba(0, 0, 0));
        scene.NextFrame();
        scene.SeeThrough = _layer == EditLayer.Lower;
        long clock = settings.EditorView ? 0 : (long)(ImGui.GetTime() * 60.0), ticks = settings.AnimateTiles ? clock : 0;
        var motion = new MapMotion(scene.Tiles?.WaterFrame(ticks) ?? 0, TileSet.AnimatedFrame(ticks), settings.AnimateEvents ? clock : 0);

        Sampling.Pixel(dl);
        var back = settings.ShowParallax ? scene.Parallax : null;
        Vector2 shift = back != null && settings.AnimateParallax ? ParallaxShift(map, back, clock) : Vector2.Zero;
        if (back != null) MapCanvas.Parallax(dl, back, map, view, shift);
        var chunks = view.Chunks(scene);
        int budget = MapScene.FrameBudget;
        MapCanvas.Chunks(dl, scene, view, chunks, motion, above: false, ref budget);

        ReadOnlySpan<(MapEvent Event, EventPage? Page)> sprites = settings.ShowEvents && !settings.EditorView ? _shown : [];
        dl.ChannelsSetCurrent(2);
        MapCanvas.Sprites(dl, scene, sprites, view, motion.EventTicks, EventAlpha, above: false);
        MapCanvas.Chunks(dl, scene, view, chunks, motion, above: true, ref budget);
        MapCanvas.Sprites(dl, scene, sprites, view, motion.EventTicks, EventAlpha, above: true);

        dl.ChannelsSetCurrent(1);
        if (_copies.Count > 0) DrawCopies(dl, game, scene, view, sprites, back, shift, motion, ref budget);
        dl.ChannelsMerge();
        if (settings.ShowMapBorder && LoopCopies(map) != (0, 0)) MapCanvas.Border(dl, view.TopLeft, view.MapEnd(map), view.Zoom);
        Sampling.Smooth(dl);
    }

    private static Vector2 ParallaxShift(Map map, Texture parallax, long ticks)
    {
        static float Along(bool loops, bool scrolls, int speed, long ticks, int length)
        {
            if (!loops || !scrolls || speed == 0 || length <= 0) return 0f;
            long moved = ticks * (1L << Math.Abs(Math.Clamp(speed, -8, 8))) / 32 % length;
            return Math.Sign(speed) * moved;
        }
        return new Vector2(Along(map.ParallaxLoopX, map.ParallaxAutoX, map.ParallaxSpeedX, ticks, parallax.Width),
                           Along(map.ParallaxLoopY, map.ParallaxAutoY, map.ParallaxSpeedY, ticks, parallax.Height));
    }
}
