using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ItemCompare
{
    private readonly Dictionary<Version, Layer> _layers = [];
    private readonly MapLens _lens = new();
    private readonly GridCursor _cursor = new();
    private Version _version;
    private Mark[] _marks = [];
    private bool _fit;
    private (Vector2 Min, Vector2 Max)? _look;
    private double _lookedAt;
    private (int X, int Y)? _spot;
    private Map? _result;

    private enum Version { Result, Here, There, Original }

    private sealed class Layer(MapScene scene, Map map) : IDisposable
    {
        public MapScene Scene { get; } = scene;
        public Map Map { get; set; } = map;
        public (MapEvent Event, EventPage? Page)[] Events { get; private set; } = [];
        public HashSet<(int Id, int X, int Y)> Places { get; private set; } = [];
        private (Map Map, IPageState Pages, bool Editor)? _for;

        public void Refresh(IPageState pages, bool editor, bool is2003)
        {
            if (_for == (Map, pages, editor)) return;
            _for = (Map, pages, editor);
            Events = MapCanvas.Shown(Map, pages, editor, is2003);
            Places = [.. Map.Events.Values.Select(ev => (ev.Id, ev.X, ev.Y))];
        }

        public void Dispose() => Scene.Dispose();
    }

    private readonly record struct Spot(int X, int Y, MapEvent? Event, bool Old);

    private sealed record Mark(MergeChange Change, Spot[] Spots, (Spot From, Spot To)[] Lines, IReadOnlySet<(int X, int Y)> Squares, MapCanvas.RimSquare[] Rim)
    {
        public (Vector2 Min, Vector2 Max)? Bounds { get; } = BoundsOf([.. Spots.Select(spot => (spot.X, spot.Y)), .. Squares]);
    }

    private Version[] Versions => _of!.Chooses && _merge!.Whole == null ? [Version.Result, Version.Here, Version.There, Version.Original]
        : _of.Chooses ? [Version.Here, Version.There, Version.Original] : [Version.Here, Version.There];

    private bool Has(Version version) => version != Version.Original || _map!.Original != null;

    private string NameOf(Version version) => version switch
    {
        Version.Result => "Result",
        Version.Here => Ours,
        Version.There => Theirs,
        _ => _map!.Again ? "Last merge" : "Original",
    };

    private string HelpOf(Version version) => version switch
    {
        Version.Result => "The map as it will be with the choices made so far.",
        Version.Here => $"The map as {_map!.Ours} has it.",
        Version.There => $"The map as {_map!.Theirs} has it.",
        _ when _map!.Again => $"The {Words.Delta}'s map as it was when you last merged it.",
        _ when _map!.Original != null => "The map as it was before either side changed it.",
        _ when _map!.Known => $"The original map isn't here. The {Words.Delta}'s {DeltaFolder.MetadataFile} tells which side changed what.",
        _ => "The original map isn't known.",
    };

    private Map ResultMap => _result ??= _map!.Result();

    private void RefreshResult()
    {
        _result = null;
        if (!_layers.TryGetValue(Version.Result, out var layer)) return;
        var (was, now) = (layer.Scene.Map, ResultMap);
        if ((was.Width, was.Height) != (now.Width, now.Height) || was.Settings != now.Settings)
        {
            layer.Dispose();
            _layers.Remove(Version.Result);
            return;
        }
        for (int y = 0; y < now.Height; y++)
            for (int x = 0; x < now.Width; x++)
            {
                if ((was.LowerAt(x, y), was.UpperAt(x, y)) == (now.LowerAt(x, y), now.UpperAt(x, y))) continue;
                was.SetLower(x, y, now.LowerAt(x, y));
                was.SetUpper(x, y, now.UpperAt(x, y));
                layer.Scene.InvalidateChunk(x / MapScene.ChunkTiles, y / MapScene.ChunkTiles);
            }
        layer.Map = now;
    }

    private Layer LayerOf(Version version)
    {
        if (!_layers.TryGetValue(version, out var layer))
        {
            var of = _of!;
            var map = version switch { Version.Result => ResultMap, Version.Here => _map!.Here, Version.There => _map!.There, _ => _map!.Original! };
            var (own, beside) = version switch
            {
                Version.There => (of.There, of.Here),
                Version.Original when of.Origin != null => (of.Origin, of.Here),
                _ => (of.Here, of.There),
            };
            var art = TileArt.Load(own, map);
            if (art.Tiles == null && TileArt.Load(beside, map) is { Tiles: not null } other) art = other;
            var drawn = version == Version.Result ? _map!.Result() : map;
            _layers[version] = layer = new Layer(new MapScene(own, drawn, art, beside), map);
        }
        layer.Refresh(work.Pages, work.Settings.EditorView, _of!.Here.Database.Is2003);
        return layer;
    }

    private void DropLayers()
    {
        foreach (var layer in _layers.Values) layer.Dispose();
        _layers.Clear();
        _result = null;
    }

    private static Mark MarkOf(MergeChange change)
    {
        if (change is MapTileChange tiles)
        {
            var squares = tiles.Squares.ToHashSet();
            return new Mark(change, [], [], squares, MapCanvas.Rim(squares));
        }
        var spots = new List<Spot>();
        var lines = new List<(Spot, Spot)>();
        if (change is MapEventChange ev)
        {
            Spot? At(MapEvent? found, bool old = false) => found == null ? null : new Spot(found.X, found.Y, found, old);
            void Move(Spot? from, Spot? to)
            {
                if (to is { } now) spots.Add(now);
                if (from is not { } was || to is { } at && (at.X, at.Y) == (was.X, was.Y)) return;
                spots.Add(was);
                if (to is { } end) lines.Add((was, end));
            }
            if (ev.Side == MergeSide.Here) Move(At(ev.There, ev.ByHere != EventDeed.Removed), At(ev.Here));
            else if (ev.Side != MergeSide.Both) Move(At(ev.Here, ev.Deed != EventDeed.Removed), At(ev.There));
            else
            {
                Spot? was = ev.Was is (int x, int y) ? new Spot(x, y, ev.Original, true) : null;
                Move(was, At(ev.Here));
                Move(was, At(ev.There));
            }
        }
        return new Mark(change, [.. spots.OrderBy(spot => spot.Old).DistinctBy(spot => (spot.X, spot.Y))], [.. lines], new HashSet<(int X, int Y)>(), []);
    }

    private static (Vector2 Min, Vector2 Max)? BoundsOf((int X, int Y)[] all) =>
        all.Length == 0 ? null : (new Vector2(all.Min(at => at.X), all.Min(at => at.Y)) * 16f, new Vector2(all.Max(at => at.X) + 1, all.Max(at => at.Y) + 1) * 16f);

    private Mark MarkFor(MergeChange change) => Array.Find(_marks, mark => mark.Change == change)!;

    private void DrawCanvas(ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers)
    {
        Vector2 origin = ImGui.GetCursorScreenPos(), size = ImGui.GetContentRegionAvail();
        if (size.X < 16f || size.Y < 16f) return;
        Canvas("##compare_map", size);
        if (_pane.GivesKeys) FocusOnItem();
        bool hovered = MouseOver(), active = ImGui.IsItemActive();
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(origin, origin + size, GameArt.Back);
        if (!Has(_version)) _version = Versions[0];
        var layer = LayerOf(_version);
        var map = layer.Scene.Map;
        var extent = MapLens.Extent(map);
        bool keys = _cursor.Update(map.Width, map.Height);
        bool minimized = work.Settings.IsMinimized(work.Settings.ComparePane);
        var beside = Uncovered(origin, size, covers, sideways: minimized);
        var (clear, room) = minimized ? (origin, size) : beside;
        if (_fit)
        {
            _fit = false;
            _lens.Fit(room, extent);
        }
        if (_look is var (min, max))
        {
            (_look, _lookedAt) = (null, ImGui.GetTime());
            _lens.Look((min + max) * 0.5f, room, extent);
            _cursor.Place((int)(min.X / 16f), (int)(min.Y / 16f));
        }
        _lens.Move(clear, room, hovered, active);
        if (keys) _cursor.View(ref _lens.Center, room * 0.5f / _lens.Zoom);
        var view = _lens.View(clear, room, extent) with { Origin = origin, Size = size };

        dl.PushClipRect(origin, view.End, true);
        MapCanvas.WholeMap(dl, layer.Scene, work.Settings, layer.Events, work.Settings.EditorView, view);
        DrawMarks(dl, layer, view);
        if (_spot is (int sx, int sy) && !MapCanvas.Flash(dl, view.At(sx, sy), view.At(sx + 1, sy + 1), _lookedAt)) _spot = null;
        var under = hovered && !keys ? view.Under(ImGui.GetIO().MousePos, map) : null;
        if (under is (int hx, int hy))
        {
            _cursor.Place(hx, hy);
            dl.AddOutline(view.At(hx, hy), view.At(hx + 1, hy + 1), Rgba(255, 255, 255, 110));
        }
        if (keys) GridCursor.Draw(dl, view.At(_cursor.X, _cursor.Y), view.At(_cursor.X + 1, _cursor.Y + 1), inside: true);
        DrawKey(dl, beside.Min, beside.Size, covers);
        if (layer.Scene.Problem != null) MapCanvas.ViewNote(dl, origin, layer.Scene.Problem, covers);
        dl.PopClipRect();

        if ((under ?? (keys ? (_cursor.X, _cursor.Y) : null)) is not { } square) return;
        var here = MarksAt(square);
        if (here.Count == 0) return;
        if (under != null && ImGui.IsMouseClicked(ImGuiMouseButton.Left) || _cursor.Space || _cursor.Enter)
            Select(here[(here.FindIndex(mark => mark.Change == _selected) + 1) % here.Count].Change, look: false);
        if (under != null && MouseUsedLast && ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip)) HoverTip(here);
    }

    private static void ZoomKeys(MapLens lens, ref bool fit)
    {
        if (ImGui.IsKeyPressed(ImGuiKey.Equal) || ImGui.IsKeyPressed(ImGuiKey.KeypadAdd)) lens.Step(1);
        else if (ImGui.IsKeyPressed(ImGuiKey.Minus) || ImGui.IsKeyPressed(ImGuiKey.KeypadSubtract)) lens.Step(-1);
        else if (ImGui.IsKeyPressed(ImGuiKey.Key0, false) || ImGui.IsKeyPressed(ImGuiKey.Keypad0, false)) fit = true;
    }

    private void LookAt(MapEvent ev) => (_version, _spot, _look) = (Version.Result, (ev.X, ev.Y), BoundsOf([(ev.X, ev.Y)]));

    private static (Vector2 Min, Vector2 Size) Uncovered(Vector2 min, Vector2 size, ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers, bool sideways)
    {
        foreach (var (low, high) in covers)
        {
            Vector2 max = min + size, from = Vector2.Clamp(low, min, max), to = Vector2.Clamp(high, min, max);
            if (from.X >= to.X || from.Y >= to.Y) continue;
            (Vector2 Min, Vector2 Size)[] beside =
            [
                (min, size with { X = from.X - min.X }), (min with { X = to.X }, size with { X = max.X - to.X }),
                (min, size with { Y = from.Y - min.Y }), (min with { Y = to.Y }, size with { Y = max.Y - to.Y }),
            ];
            (min, size) = beside.Take(sideways ? 2 : 4).MaxBy(part => part.Size.X * part.Size.Y);
        }
        return (min, size);
    }

    private bool Shows(MergeChange change) => _shown.ContainsKey(change);

    private List<Mark> MarksAt((int X, int Y) square) =>
        [.. _marks.Where(mark => Shows(mark.Change) && (mark.Squares.Contains(square) || Array.Exists(mark.Spots, spot => (spot.X, spot.Y) == square))).OrderBy(mark => mark.Squares.Count)];

    private const int MostListed = 4;

    private void HoverTip(List<Mark> here)
    {
        ImGui.BeginTooltip();
        foreach (var mark in here.Take(MostListed))
        {
            Swatch(ImGui.GetColorU32(ColorOf(mark.Change).OnCanvas));
            ImGui.TextUnformatted(NameOf(mark.Change));
            ColoredText(Gray, Summary(mark.Change));
        }
        if (here.Count > MostListed) ColoredText(Gray, $"and {here.Count - MostListed} more");
        ImGui.EndTooltip();
    }

    private string Summary(MergeChange change)
    {
        if (change.Conflict && change.Why.Length > 0) return change.Why;
        if (change.Side == MergeSide.Unknown)
            return change is MapEventChange { There: null } ? $"Only in {_map!.Ours}" : change is MapEventChange { Here: null } ? $"Only in {_map!.Theirs}" : $"Different in {_map!.Theirs}";
        var row = new Row(change, change.Side == MergeSide.Here);
        return $"{WhatOf(row)} in {(row.Here ? _map!.Ours : _map!.Theirs)}" + (Taken(row) ? "" : ", left out");
    }

    private void DrawMarks(ImDrawListPtr dl, Layer layer, in MapOnScreen view)
    {
        var seen = view.Squares(layer.Scene.Map).Wider;
        foreach (var mark in _marks)
            if (mark.Change != _selected && Shows(mark.Change)) DrawMark(dl, layer, mark, view, seen);
        if (_selected != null) DrawMark(dl, layer, MarkFor(_selected), view, seen);
    }

    private void DrawMark(ImDrawListPtr dl, Layer layer, Mark mark, in MapOnScreen view, in SquareRange seen)
    {
        float tile = view.Tile;
        bool chosen = mark.Change == _selected, left = Chooses && !mark.Change.Conflict && !Taken(new Row(mark.Change, mark.Change.Side == MergeSide.Here));
        uint color = MapCanvas.Faded(ImGui.GetColorU32(ColorOf(mark.Change).OnCanvas), left ? 110 : 235);
        foreach (var spot in mark.Spots)
            if (spot.Event is { } ev && seen.Holds(spot.X, spot.Y) && !Holds(layer, (MapEventChange)mark.Change, ev)) Ghost(dl, layer, ev, view);
        foreach (var (from, to) in mark.Lines) Connect(dl, view, from, to, color);
        foreach (var spot in mark.Spots)
        {
            if (!seen.Holds(spot.X, spot.Y)) continue;
            var (min, max) = view.Box(spot.X, spot.Y);
            if (tile < 4f) dl.AddRectFilled(min, max, color);
            else if (spot.Old) dl.AddOutline(min, max, MapCanvas.Faded(color, 170));
            else dl.AddOutline(min - new Vector2(2f), max + new Vector2(2f), color, 2f);
        }
        if (mark.Rim.Length > 0) MapCanvas.SquaresFrame(dl, view, mark.Rim, color, seen);
        if (!chosen) return;
        uint accent = ImGui.GetColorU32(Theme.Mark.OnCanvas);
        var reach = new Vector2(tile < 4f ? 2f : 4f);
        foreach (var spot in mark.Spots)
            if (seen.Holds(spot.X, spot.Y)) Pick(view.At(spot.X, spot.Y), view.At(spot.X + 1, spot.Y + 1));
        if (mark.Squares.Count > 0 && mark.Bounds is var (low, high)) Pick(view.TopLeft + low * view.Zoom, view.TopLeft + high * view.Zoom);

        void Pick(Vector2 min, Vector2 max)
        {
            dl.AddOutline(min - reach, max + reach, accent, 2f);
            MapCanvas.Flash(dl, min - reach, max + reach, _lookedAt);
        }
    }

    private static bool Holds(Layer layer, MapEventChange change, MapEvent ev) =>
        layer.Places.Contains((ev.Id, ev.X, ev.Y)) || layer.Places.Contains((change.Id, ev.X, ev.Y)) || change.CopyId > 0 && layer.Places.Contains((change.CopyId, ev.X, ev.Y));

    private void Ghost(ImDrawListPtr dl, Layer layer, MapEvent ev, in MapOnScreen view)
    {
        const int alpha = MapScene.SeeThroughAlpha;
        var settings = work.Settings;
        bool editor = settings.EditorView;
        var page = editor ? ev.Pages.FirstOrDefault() : PageRules.Active(ev, work.Pages, _of!.Here.Database.Is2003) ?? ev.Pages.FirstOrDefault();
        if (!editor && page != null)
        {
            Sampling.Pixel(dl);
            MapCanvas.Sprite(dl, layer.Scene, ev, page, view, 0, alpha);
            Sampling.Smooth(dl);
        }
        MapCanvas.EventBoxes(dl, layer.Scene, [(ev, page)], view, SquareRange.All, editor, settings.ShowEventMarks, alpha);
    }

    private static void Connect(ImDrawListPtr dl, in MapOnScreen view, Spot from, Spot to, uint color)
    {
        Vector2 a = view.At(from.X + 0.5f, from.Y + 0.5f), b = view.At(to.X + 0.5f, to.Y + 0.5f), way = b - a;
        Vector2 Edge(float half) => way * MathF.Min(half / MathF.Max(MathF.Abs(way.X), 0.001f), half / MathF.Max(MathF.Abs(way.Y), 0.001f));
        Vector2 start = a + Edge(view.Tile * 0.5f), end = b - Edge(view.Tile * 0.5f + 2f);
        if (Vector2.Dot(end - start, way) > 0f) dl.AddLine(start - new Vector2(0.5f), end - new Vector2(0.5f), color, 2f);
    }

    private static readonly (string Name, ThemeColor Color)[] KeyNames =
        [("Added", Theme.Added), ("Removed", Theme.Removed), ("Changed", Theme.Changed), ("Moved", Theme.Moved), ("Conflict", Theme.Conflict)];

    private void DrawKey(ImDrawListPtr dl, Vector2 clear, Vector2 room, ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers)
    {
        var used = _marks.Where(mark => Shows(mark.Change) && (mark.Spots.Length > 0 || mark.Squares.Count > 0)).Select(mark => ColorOf(mark.Change)).ToHashSet();
        var names = KeyNames.Where(key => used.Contains(key.Color)).ToList();
        if (names.Count == 0) return;
        Vector2 pad = new(MathF.Round(Em(0.4f)), MathF.Round(Em(0.25f)));
        float line = ImGui.GetTextLineHeight(), side = SwatchSide, gap = MathF.Round(Em(0.3f)), apart = MathF.Round(Em(0.8f));
        float limit = room.X - pad.X * 4f, last = MathF.Max(0f, room.Y * 0.5f - line - pad.Y * 2f), wide = 0f;
        Vector2 next = default;
        var places = new Vector2[names.Count];
        for (int i = 0; i < places.Length; i++)
        {
            float own = side + gap + TextWidth(names[i].Name);
            if (next.X > 0f && next.X + own > limit && next.Y + line <= last) next = new Vector2(0f, next.Y + line);
            places[i] = next;
            wide = MathF.Max(wide, next.X + own);
            next.X += own + apart;
        }
        float tall = line + pad.Y * 2f, foot = PanePlace.BesideTabs(clear.Y + room.Y - pad.X - tall, tall, covers);
        Vector2 box = new(MathF.Round(wide) + pad.X * 2f, next.Y + tall), at = Snap(new Vector2(clear.X + pad.X, foot - next.Y));
        dl.AddRectFilled(at, at + box, Rgba(10, 11, 14, 225), pad.Y);
        foreach (var ((name, color), place) in names.Zip(places))
        {
            Vector2 text = at + pad + place, min = Snap(new Vector2(text.X, text.Y + (line - side) * 0.5f));
            dl.AddRectFilled(min, min + new Vector2(side), ImGui.GetColorU32(color.OnCanvas));
            dl.AddText(new Vector2(MathF.Round(text.X + side + gap), text.Y), MapCanvas.LabelText, name);
        }
    }
}
