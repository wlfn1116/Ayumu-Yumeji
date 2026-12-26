using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private const float LeastZoom = 0.012f, MostZoom = 8f;
    private const float FarNode = 9f, ThumbnailNode = 12f;
    private const double MoveSeconds = 0.25;
    private static readonly Vector2 NodeSize = new(MapArrangement.NodeWidth, MapArrangement.NodeHeight);

    private Vector2 _canvasMin, _canvasSize;
    private Vector2 _center;
    private float _zoom = 0.1f;
    private (Vector2 Center, float Zoom, Vector2 ToCenter, float ToZoom, double At)? _move;
    private (Vector2 Center, float Zoom)? _viewBefore;
    private bool _fit = true, _fitGlides, _follow, _dragged;
    private GraphView _view;

    private readonly struct GraphView
    {
        public readonly Vector2 Origin, Size, Middle, Center, Min, Max, Box, Edge;
        public readonly float Zoom, NodeWide, Dot, Arrow, LineHeight;
        public readonly bool Pictures, Thumbnails, Far;

        public GraphView(Vector2 origin, Vector2 size, Vector2 center, float zoom, bool pictures)
        {
            (Origin, Size, Center, Zoom, Pictures, LineHeight) = (origin, size, center, zoom, pictures, ImGui.GetTextLineHeight());
            Vector2 middle = origin + size * 0.5f, half = size * 0.5f / zoom;
            (Middle, Min, Max) = (new Vector2(MathF.Round(middle.X), MathF.Round(middle.Y)), center - half, center + half);
            NodeWide = MapArrangement.NodeWidth * zoom;
            (Dot, Arrow) = (Math.Clamp(NodeWide * 0.22f, 2f, 9f), Math.Clamp(NodeWide * 0.13f, 5f, 10f));
            (Far, Thumbnails) = (NodeWide < FarNode, pictures && NodeWide >= ThumbnailNode);
            Box = pictures ? Vector2.Max(NodeSize * zoom, new Vector2(3f)) * 0.5f : new Vector2(Dot);
            Edge = Thumbnails ? new Vector2(NodeWide >= 48f ? 2f : 1f) : Vector2.Zero;
        }

        public Vector2 Corner => Center * Zoom - (Middle - Origin);
    }

    private Vector2 PlaceOf(int node) => new(_x[node], _y[node]);

    private Vector2 At(int node) => _view.Middle + (PlaceOf(node) - _view.Center) * _view.Zoom;

    private bool Beyond(int a, int b)
    {
        Vector2 min = Vector2.Min(PlaceOf(a), PlaceOf(b)), max = Vector2.Max(PlaceOf(a), PlaceOf(b));
        return max.X < _view.Min.X || min.X > _view.Max.X || max.Y < _view.Min.Y || min.Y > _view.Max.Y;
    }

    private (Vector2 Min, Vector2 Max)? Extent((float[] X, float[] Y) places)
    {
        Vector2 min = new(float.MaxValue), max = new(float.MinValue);
        for (int node = 0; node < places.X.Length; node++)
        {
            if (!_shown[node]) continue;
            var at = new Vector2(places.X[node], places.Y[node]);
            (min, max) = (Vector2.Min(min, at), Vector2.Max(max, at));
        }
        return min.X > max.X ? null : (min, max);
    }

    private void FitView((float[] X, float[] Y) places, bool alone, bool rings)
    {
        if (Extent(places) is not var (least, most)) return;
        if (rings && ShownRings is [.., var outer])
        {
            float around = outer.Outer + RingEdge + 40f;
            (least, most) = (Vector2.Min(least, new Vector2(-around)), Vector2.Max(most, new Vector2(around)));
        }
        if (alone)
        {
            float names = ImGui.GetTextLineHeight() * 2f + 14f;
            Vector2 span = most - least + new Vector2(RouteColumn, MapArrangement.NodeHeight * 1.4f);
            float fit = MathF.Min(RoutesZoom, MathF.Min((_canvasSize.X - 16f) / span.X, MathF.Max(1f, _canvasSize.Y - names) / span.Y));
            MoveTo((least + most) * 0.5f + new Vector2(0f, names * 0.5f / fit), fit, _fitGlides || _glide != null);
        }
        else FitAll(least, most, 1.6f, _fitGlides || (_glide != null && !_follow));
        (_fit, _fitGlides) = (false, false);
    }

    private void FitAll(Vector2 least, Vector2 most, float margin, bool glides)
    {
        Vector2 extent = most - least + NodeSize * margin;
        MoveTo((least + most) * 0.5f, MathF.Min(1f, MathF.Min(_canvasSize.X / extent.X, _canvasSize.Y / extent.Y)), glides);
    }

    private void MoveTo(Vector2 center, float zoom, bool glides)
    {
        zoom = Math.Clamp(zoom, LeastZoom, MostZoom);
        if (glides) _move = (_center, _zoom, center, zoom, ImGui.GetTime());
        else (_center, _zoom, _move) = (center, zoom, null);
    }

    private void MoveView()
    {
        if (_move is not { } move) return;
        float along = (float)((ImGui.GetTime() - move.At) / MoveSeconds);
        if (along >= 1f)
        {
            (_center, _zoom, _move) = (move.ToCenter, move.ToZoom, null);
            return;
        }
        float eased = Eased(along);
        (_center, _zoom) = (Vector2.Lerp(move.Center, move.ToCenter, eased), move.Zoom * MathF.Pow(move.ToZoom / move.Zoom, eased));
    }

    private static float Eased(float along) => 1f - MathF.Pow(1f - along, 3f);

    private bool DragView(bool hovered, bool active)
    {
        var io = ImGui.GetIO();
        if (hovered && io.MouseWheel != 0f) ZoomBy(MathF.Pow(1.2f, io.MouseWheel), io.MousePos - (_canvasMin + _canvasSize * 0.5f));
        if (!active || !(ImGui.IsMouseDragging(ImGuiMouseButton.Left, 4f) || ImGui.IsMouseDragging(ImGuiMouseButton.Right, 4f) ||
                         ImGui.IsMouseDragging(ImGuiMouseButton.Middle, 0f))) return false;
        (_move, _follow, _dragged) = (null, false, true);
        _center -= io.MouseDelta / _zoom;
        return true;
    }

    private void ZoomBy(float factor, Vector2? about)
    {
        (_move, _follow) = (null, false);
        float zoom = Math.Clamp(_zoom * factor, LeastZoom, MostZoom);
        if (about is { } offset) _center += offset / _zoom - offset / zoom;
        _zoom = zoom;
    }

    private void Reveal(int node, bool always = false)
    {
        if (node < 0 || node >= _x.Length || !_placed) return;
        Vector2 at = PlaceOf(node);
        float zoom = MathF.Max(_zoom, 0.45f);
        Vector2 reach = _canvasSize * 0.5f / zoom - NodeSize * 1.5f;
        if (!always && zoom == _zoom && MathF.Abs(at.X - _center.X) < reach.X && MathF.Abs(at.Y - _center.Y) < reach.Y) return;
        _follow = false;
        MoveTo(at, zoom, glides: true);
    }

    private bool CenterShown(MapGraph graph) => graph.Center >= 0 && _shown.Length == graph.Count && _shown[graph.Center];

    private void ShowAll(IReadOnlyList<int> nodes)
    {
        if (nodes.Count == 0 || !_placed || _canvasSize.X < 1f) return;
        Vector2 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (int node in nodes) (min, max) = (Vector2.Min(min, PlaceOf(node)), Vector2.Max(max, PlaceOf(node)));
        _follow = false;
        FitAll(min, max, 2.5f, glides: true);
    }

    private void DrawCanvas(MapGraph graph, ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers)
    {
        Vector2 size = ImGui.GetContentRegionAvail();
        if (size.X < 32f || size.Y < 32f) return;
        Vector2 origin = ImGui.GetCursorScreenPos();
        Canvas("##explorer_canvas", size);
        if (_floatingPane.GivesKeys || _focusPane && work.Settings.IsMinimized(work.Settings.ExplorerPane))
        {
            _focusPane = false;
            FocusOnItem();
        }
        bool hovered = MouseOver(), active = ImGui.IsItemActive(), released = ImGui.IsItemDeactivated();
        bool escape = ImGuiP.GetKeyOwner(ImGuiKey.Escape) == ImGui.GetItemID();
        bool keys = GridCursor.TakeKeys(escape: _selected != 0);
        if (keys && escape && ImGui.IsKeyPressed(ImGuiKey.Escape, false)) _selected = 0;
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(origin, origin + size, GameArt.Back);
        (_canvasMin, _canvasSize) = (origin, size);
        uint gray = ImGui.GetColorU32(Theme.Faint.OnCanvas);
        var pad = ImGui.GetStyle().WindowPadding;
        float high = ImGui.GetTextLineHeight();
        if (graph.Count == 0)
        {
            float top = origin.Y + pad.Y;
            dl.AddText(new Vector2(PanePlace.Uncovered(origin.X, pad.X, top, top + high, covers), top), gray, "The game has no maps.");
            return;
        }
        dl.PushClipRect(origin, origin + size, true);
        if (_placed) DrawGraph(graph, dl, hovered, active, released, keys);
        else _hover = -1;

        float line = ImGui.GetTextLineHeightWithSpacing(), last = PanePlace.BesideTabs(origin.Y + size.Y - pad.Y - high, high, covers);
        Vector2 status = new(PanePlace.Uncovered(origin.X, pad.X, last - line, last + high, covers), last);
        if (_thumbnails?.Progress is { Total: > 0 } drawn)
        {
            dl.AddText(status, gray, $"Drawing thumbnails: {drawn.Done} of {drawn.Total}");
            status.Y -= line;
        }
        if (_progress >= 0f) dl.AddText(status, gray, $"Arranging the maps: {(int)(_progress * 100f)}%");
        dl.PopClipRect();
        if (_pictureTo is { } path) SavePicture(dl, path);
    }
}
