using System.Diagnostics;
using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private const double GlideSeconds = 0.35;

    private float[] _linkX = [], _linkY = [];
    private bool _placed;
    private Dictionary<int, (float X, float Y, bool Linked)>? _saved;
    private float[] _ringX = [], _ringY = [];
    private MapArrangement.Ring[] _rings = [];
    private MapGraph? _ringsOf;
    private (MapGraph? Graph, string Kind, float[] X, float[] Y) _blocks;
    private CancellationTokenSource? _arranging;
    private volatile Arranged? _arranged;
    private Arranged? _taken;
    private float _progress = -1f;
    private float[] _x = [], _y = [];
    private (float[] X, float[] Y, double At)? _glide;
    private float[] _glideX = [], _glideY = [];
    private bool _wasAlone;

    private sealed record Arranged(MapGraph Graph, float[] X, float[] Y, float Progress, bool Done, double Seconds);

    private void Rebuild(GameIndex index, MapGraph graph)
    {
        var before = _placed && _progress < 0f ? _graph : null;
        ApplyMarks(graph);
        (_index, _graph) = (index, graph);
        ForgetRoutes();
        _hover = -1;
        _glide = null;
        _arranging?.Cancel();
        _arranging = null;
        _progress = -1f;

        float[] wasX = _linkX, wasY = _linkY;
        Func<int, (float X, float Y, bool Linked)?>? places =
            before != null ? map => before.NodeOf(map) is >= 0 and int node ? (wasX[node], wasY[node], before.Groups[node] >= 0) : null
            : _saved is { } saved ? map => saved.TryGetValue(map, out var place) ? place : null
            : null;
        bool written = before == null && _saved is { } file && file.Count == graph.Count;
        for (int node = 0; written && node < graph.Count; node++)
            written = _saved!.TryGetValue(graph.Ids[node], out var place) && place.Linked == graph.Groups[node] >= 0;
        if (before != null && before.Ids.AsSpan().SequenceEqual(graph.Ids) && SameLinked(before, graph)) (_placed, written) = (true, true);
        else if (places != null && MapArrangement.Kept(graph, places) is { } kept) (_linkX, _linkY, _placed) = (kept.X, kept.Y, true);
        else
        {
            _placed = false;
            if (graph.Count > 0) Arrange(graph);
        }
        _saved = null;
        if (_placed && !written) WritePlaces(graph, _linkX, _linkY);
    }

    private static bool SameLinked(MapGraph a, MapGraph b)
    {
        for (int node = 0; node < a.Count; node++)
            if (a.Groups[node] >= 0 != b.Groups[node] >= 0) return false;
        return true;
    }

    private void Arrange(MapGraph graph)
    {
        _arranging?.Cancel();
        var cancel = _arranging = new CancellationTokenSource();
        (_progress, _follow, _viewBefore) = (0f, true, null);
        var log = work.Log;
        _ = Task.Run(() =>
        {
            long began = Stopwatch.GetTimestamp();
            try
            {
                MapArrangement.ByLinks(graph, (x, y, progress) =>
                {
                    if (!cancel.IsCancellationRequested)
                        _arranged = new Arranged(graph, x, y, progress, progress >= 1f, Stopwatch.GetElapsedTime(began).TotalSeconds);
                }, cancel.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { log.LogError("Could not arrange the maps: " + ex.Message); }
        });
    }

    private void TakeArranged(MapGraph graph)
    {
        if (_arranged is not { } arranged || ReferenceEquals(arranged, _taken)) return;
        _taken = arranged;
        if (!ReferenceEquals(arranged.Graph, graph)) return;
        (_linkX, _linkY, _placed) = (arranged.X, arranged.Y, true);
        _progress = arranged.Done ? -1f : arranged.Progress;
        if (!arranged.Done) return;
        _arranging = null;
        _fit |= _follow;
        WritePlaces(graph, _linkX, _linkY);
        if (arranged.Seconds >= 0.1) work.Log.Log($"Arranged {Words.Counted(graph.Count, "map")} for the Explorer in {arranged.Seconds:0.0} s.");
    }

    private void WritePlaces(MapGraph graph, float[] x, float[] y) => Data.KeepArrangement(ExplorerMarks.ArrangementText(graph, x, y));

    private (float[] X, float[] Y) ArrangedAs(MapGraph graph, string kind)
    {
        if (kind == "distance")
        {
            if (!ReferenceEquals(_ringsOf, graph)) ((_ringX, _ringY, _rings), _ringsOf) = (MapArrangement.ByDistance(graph), graph);
            return (_ringX, _ringY);
        }
        if (kind is not ("levels" or "branches" or "tree" or "folders")) return (_linkX, _linkY);
        if (!ReferenceEquals(_blocks.Graph, graph) || _blocks.Kind != kind)
        {
            var (x, y) = kind switch
            {
                "levels" => MapArrangement.ByLevels(graph),
                "branches" => MapArrangement.ByBranches(graph),
                "tree" => MapArrangement.ByTree(graph),
                _ => MapArrangement.ByGroups(graph, node => graph.Folders[node]),
            };
            _blocks = (graph, kind, x, y);
        }
        return (_blocks.X, _blocks.Y);
    }

    private (float[] X, float[] Y) Place(MapGraph graph, bool only, bool links)
    {
        var places = ArrangedAs(graph, work.Settings.ExplorerArrangement);
        bool alone = only || links, relaid = only ? LayRoutes(places.X, places.Y) : links && LayConnections(graph, places.X, places.Y);
        if (alone != _wasAlone || relaid)
        {
            if (_x.Length == graph.Count) GlideFromHere();
            if (alone && !_wasAlone) _viewBefore = (_center, _zoom);
            if (!alone && _viewBefore is { } before)
            {
                _follow = false;
                MoveTo(before.Center, before.Zoom, glides: true);
                _viewBefore = null;
            }
            else (_fit, _fitGlides) = (true, true);
            _wasAlone = alone;
        }
        if (only) places = (_wayX, _wayY);
        else if (links) places = (_nearX, _nearY);
        (_x, _y) = Gliding(places);
        return places;
    }

    private void GlideFromHere() => _glide = ([.. _x], [.. _y], ImGui.GetTime());

    private (float[] X, float[] Y) Gliding((float[] X, float[] Y) to)
    {
        if (_glide is not { } from) return to;
        int count = to.X.Length;
        float along = (float)((ImGui.GetTime() - from.At) / GlideSeconds);
        if (along >= 1f || from.X.Length != count)
        {
            _glide = null;
            return to;
        }
        if (_glideX.Length != count) (_glideX, _glideY) = (new float[count], new float[count]);
        float eased = Eased(along);
        for (int node = 0; node < count; node++)
        {
            _glideX[node] = from.X[node] + (to.X[node] - from.X[node]) * eased;
            _glideY[node] = from.Y[node] + (to.Y[node] - from.Y[node]) * eased;
        }
        return (_glideX, _glideY);
    }
}
