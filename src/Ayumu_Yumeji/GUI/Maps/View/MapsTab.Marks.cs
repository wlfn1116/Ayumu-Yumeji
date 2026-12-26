using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private readonly Dictionary<int, string> _startLabels = [];
    private readonly List<(int X, int Y)> _framing = [], _framed = [];
    private (int X, int Y) _framedSeam;
    private MapCanvas.RimSquare[] _frame = [];

    private void DrawMarks(ImDrawListPtr dl, Game game, MapScene scene, in MapOnScreen view)
    {
        var map = scene.Map;
        DrawBlocked(dl, scene, view);
        if (work.Settings.ShowGrid && view.Tile >= 6f) MapCanvas.SquareGrid(dl, scene, view, view.Squares(Reach(map)));
        DrawEventBoxes(dl, scene, view);
        DrawChosenFrame(dl, map, view);
        DrawLinks(dl, map, view);
        if (view.Tile >= 6f)
            foreach (var copy in _copies) DrawPlaces(dl, game, map, copy, CopyAlpha);
        DrawPlaces(dl, game, map, view, 255);
        DrawFlash(dl, view);
        DrawPickedArea(dl, game, map, view);
    }

    private void DrawCopyMarks(ImDrawListPtr dl, Game game, MapScene scene, in MapOnScreen copy)
    {
        DrawBlocked(dl, scene, copy);
        DrawEventBoxes(dl, scene, copy);
        DrawLinks(dl, scene.Map, copy);
        DrawPickedArea(dl, game, scene.Map, copy);
    }

    private void DrawPickedArea(ImDrawListPtr dl, Game game, Map map, in MapOnScreen view)
    {
        if (PickedArea(game, map) is { Area: var (left, top, right, bottom) }) MapCanvas.AreaFrame(dl, view.At(left, top), view.At(right, bottom));
    }

    private void DrawBlocked(ImDrawListPtr dl, MapScene scene, in MapOnScreen view)
    {
        if (!work.Settings.ShowPassability || scene.Tiles is not { } tiles) return;
        var map = scene.Map;
        var squares = view.Squares(map);
        for (int y = squares.Y0; y <= squares.Y1; y++)
            for (int x = squares.X0; x <= squares.X1; x++)
            {
                int from = x;
                while (x <= squares.X1 && !tiles.Passable(map.LowerAt(x, y), map.UpperAt(x, y))) x++;
                if (x > from) dl.AddRectFilled(view.At(from, y), view.At(x, y + 1), Rgba(230, 60, 60, 70));
            }
    }

    private bool Circled => work.Settings.EditorView && _layer != EditLayer.Events;

    private void DrawEventBoxes(ImDrawListPtr dl, MapScene scene, in MapOnScreen view)
    {
        var settings = work.Settings;
        if (!settings.ShowEvents) return;
        var squares = view.Squares(scene.Map);
        if (Circled)
        {
            foreach (var (ev, _) in _shown)
                if (squares.Holds(ev.X, ev.Y)) MapCanvas.EventCircle(dl, view.At(ev.X, ev.Y), view.Zoom);
            return;
        }
        int alpha = EventAlpha;
        MapCanvas.EventBoxes(dl, scene, _shown, view, squares, settings.EditorView, settings.ShowEventMarks, alpha);
        if (!settings.ShowEventIds || view.Tile < 24f) return;
        foreach (var (ev, _) in _shown)
        {
            if (!squares.Holds(ev.X, ev.Y)) continue;
            Vector2 square = view.At(ev.X, ev.Y);
            string id = ev.Id.ToString();
            dl.AddText(square + new Vector2(3f, 2f), MapCanvas.Faded(Rgba(0, 0, 0, 220), alpha), id);
            dl.AddText(square + new Vector2(2f, 1f), MapCanvas.Faded(Rgba(255, 255, 255, 235), alpha), id);
        }
    }

    private void DrawChosenFrame(ImDrawListPtr dl, Map map, in MapOnScreen view)
    {
        if (!work.Settings.ShowEvents || Circled) return;
        _framing.Clear();
        foreach (var (ev, _) in _shown)
            if (_chosen.ContainsKey(ev.Id) && map.Holds(ev.X, ev.Y)) _framing.Add((ev.X, ev.Y));
        var seam = Own(map, (-1, -1));
        if (seam != _framedSeam || !_framing.SequenceEqual(_framed))
        {
            _framedSeam = seam;
            _framed.Clear();
            _framed.AddRange(_framing);
            _frame = FrameOf(map, _framed);
        }
        DrawFrames(dl, map, view, _frame, MapCanvas.Faded(ImGui.GetColorU32(Theme.Mark.OnCanvas), EventAlpha));
    }

    private MapCanvas.RimSquare[] FrameOf(Map map, IEnumerable<(int X, int Y)> squares) => MapCanvas.Rim(squares.ToHashSet(), Around ? map : null);

    private static readonly uint LinkColor = Rgba(240, 132, 214), LinkMark = Rgba(240, 132, 214, 230);

    private readonly LinkShapes _linkShapes = new();
    private (int Links, float Tile, uint Line, uint Origin, uint Destination) _linkLook;

    private void DrawLinks(ImDrawListPtr dl, Map map, in MapOnScreen view)
    {
        static uint Color(bool shown, float opacity) => shown ? MapCanvas.Faded(LinkColor, AlphaOf(opacity)) : 0;

        var settings = work.Settings;
        bool marks = settings.ShowLinks && view.Tile >= 6f;
        var look = (_linksStamp, view.Tile, Color(settings.ShowLinkLines, settings.LinkLineOpacity),
                    Color(marks && settings.OriginDots, settings.OriginDotOpacity), Color(marks && settings.DestinationDots, settings.DestinationDotOpacity));
        if (look != _linkLook)
        {
            _linkLook = look;
            ShapeLinks(dl, map);
        }
        _linkShapes.Draw(dl, view.TopLeft);
        if (marks && !settings.OriginDots) DrawLinkCorners(dl, view);
    }

    private void ShapeLinks(ImDrawListPtr dl, Map map)
    {
        var (_, tile, line, origin, destination) = _linkLook;
        Vector2 Middle((int X, int Y) square) => new Vector2(square.X + 0.5f, square.Y + 0.5f) * tile;
        bool Dotted((int, int) square) => origin != 0 && _marked.Contains(square) || destination != 0 && _arrivals.ContainsKey(square);
        void AddDots(IEnumerable<(int X, int Y)> squares, bool hollow, uint color)
        {
            foreach (var square in squares)
                if (color != 0 && map.Holds(square.X, square.Y))
                    _linkShapes.AddDot(Middle(square), line != 0 && _joined.TryGetValue(square, out var ways) ? ways : [], hollow, color);
        }

        _linkShapes.Start(dl, MathF.Max(2.5f, tile * 0.15f));
        if (line != 0)
            foreach (var (from, to, way) in _lines) _linkShapes.AddLine(Middle(from), Middle(to), way, Dotted(from), Dotted(to), line);
        AddDots(_marks, hollow: false, origin);
        AddDots(_arrivals.Keys, hollow: true, destination);
    }

    private void DrawLinkCorners(ImDrawListPtr dl, in MapOnScreen view)
    {
        float inset = MapCanvas.BoxInset(view.Zoom);
        int side = (int)MathF.Max(4f, MathF.Round(view.Tile * 0.25f));
        foreach (var (x, y) in _marks)
        {
            Vector2 corner = Snap(view.At(x, y) + new Vector2(view.Tile - inset, inset));
            for (int row = 0; row < side; row++)
                dl.AddRectFilled(corner + new Vector2(row - side, row), corner + new Vector2(0f, row + 1), LinkMark);
        }
    }

    private static readonly string[] StartMarks = ["Start", "Boat start", "Ship start", "Airship start"];

    private static string StartLabel(int sharing) => string.Join(", ", StartMarks.Where((_, k) => (sharing >> k & 1) != 0));

    private void DrawPlaces(ImDrawListPtr dl, Game game, Map map, MapOnScreen view, int alpha)
    {
        void Ring(int x, int y, uint color, string label)
        {
            color = MapCanvas.Faded(color, alpha);
            Vector2 middle = view.At(x + 0.5f, y + 0.5f);
            float radius = MathF.Max(6f, view.Tile * 0.75f);
            dl.AddCircle(middle, radius, color, 0, 2f);
            Vector2 text = ImGui.CalcTextSize(label), pad = new(MathF.Round(Em(0.18f)), MathF.Round(Em(0.06f)));
            Vector2 at = Snap(middle + new Vector2(-text.X * 0.5f, -radius - text.Y - pad.Y * 2f));
            dl.AddRectFilled(at - pad, at + text + pad, Rgba(0, 0, 0, alpha), pad.X);
            dl.AddText(at, color, label);
        }
        for (int i = 0; i < StartMarks.Length; i++)
        {
            var place = game.Tree.StartOf(i);
            if (place.Map != map.Id) continue;
            int sharing = 0;
            for (int k = 0; k < StartMarks.Length; k++)
                if (game.Tree.StartOf(k) == place) sharing |= 1 << k;
            if ((sharing & (1 << i) - 1) != 0) continue;
            if (!_startLabels.TryGetValue(sharing, out string? label)) _startLabels[sharing] = label = StartLabel(sharing);
            Ring(place.X, place.Y, Rgba(120, 220, 140), label);
        }
        if (work.Save is { } save && save.MapId == map.Id) Ring(save.X, save.Y, ImGui.GetColorU32(Theme.Mark.OnCanvas), "Party");
        if (work.Profile is { HasShortcut: true, ShortcutVariables: var shortcut } && work.Save is { } s && s.Variable(shortcut.Map) == map.Id)
            Ring(s.Variable(shortcut.X), s.Variable(shortcut.Y), Rgba(255, 210, 90), "Phone shortcut");
    }

    private void DrawFlash(ImDrawListPtr dl, in MapOnScreen view)
    {
        if (_flash is not { } flash) return;
        var (min, max) = view.Box(flash.X, flash.Y);
        if (!MapCanvas.Flash(dl, min, max, flash.At)) _flash = null;
    }

    private void DrawStatus(ImDrawListPtr dl, MapScene scene, in MapOnScreen view, (int X, int Y)? hover, ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers)
    {
        if (hover is not { } at) return;
        var map = scene.Map;
        var (x, y) = Own(map, at);
        int lower = map.LowerAt(x, y), upper = map.UpperAt(x, y);
        string text = $"({x}, {y})   lower {lower}   upper {upper - TileId.Upper}";
        if (scene.Tiles is { } tiles)
            text += $"   terrain {tiles.Chipset.Terrain[TileId.LowerKind(lower)]}   {(tiles.Passable(lower, upper) ? "passable" : "blocked")}";
        MapCanvas.ViewLine(dl, view.Origin, view.Size.Y, MapCanvas.LabelText, text, covers);
    }
}
