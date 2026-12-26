using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private static readonly (string Name, string Spec)[] ExportTypes =
        [("SVG image (*.svg)", "*.svg"), ("PNG image (*.png)", "*.png"), ("JSON file (*.json)", "*.json"), ("GraphML file (*.graphml)", "*.graphml")];
    private static readonly string[] ExportExtensions = [".svg", ".png", ".json", ".graphml"];
    private string? _pictureTo;

    private static int BranchOf(MapGraph graph, int node)
    {
        if (node == graph.Center) return node;
        if (graph.Distances[node] < 0) return -1;
        int at = node;
        for (int guard = 0; guard < graph.Count && graph.Before[at] >= 0 && graph.Before[at] != graph.Center; guard++) at = graph.Before[at];
        return at;
    }

    private bool CanExport(MapGraph graph) =>
        _placed && _styled is { } styled && ReferenceEquals(styled.Graph, graph) && _x.Length == graph.Count && _shown.Length == graph.Count && _tint.Length == graph.Count;

    private static int Rgb(uint colour) => (int)(colour & 0xFF) << 16 | (int)(colour >> 8 & 0xFF) << 8 | (int)(colour >> 16 & 0xFF);

    private void Export(MapGraph graph)
    {
        if (!NativeDialogs.SaveTypedFile("Map graph", ExportTypes, out string path, out int type)) return;
        int named = Array.FindIndex(ExportExtensions, extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
        if (named >= 0) type = named;
        else
        {
            path += ExportExtensions[type];
            if (File.Exists(path))
            {
                work.Log.LogError($"Could not save {path}: it already exists. Type the extension to replace it.");
                return;
            }
        }

        if (type == 1)
        {
            _pictureTo = path;
            return;
        }

        var data = BuildExport(graph);
        if (type == 0)
        {
            var thumbs = _thumbnails?.Keys(data.Maps.Select(map => map.Id).Where(map => !IsHidden(graph.NodeOf(map))));
            string pictures = Path.Combine(Data.Explorer, (_thumbnails?.Whole ?? work.Settings.ExplorerWholeMaps) ? "whole.thumbs" : "arrival.thumbs");
            Write(path, () => GraphExport.Svg(data, thumbs == null ? null : ThumbnailFile.Small(pictures, thumbs)));
        }
        else if (type == 2) Write(path, () => GraphExport.Json(data));
        else Write(path, () => GraphExport.GraphMl(data));
    }

    private void SavePicture(ImDrawListPtr drawing, string path)
    {
        _pictureTo = null;
        ScreenGrab.Part(drawing, _canvasMin, _canvasSize, (pixels, width, height) =>
        {
            if (width == 0) work.Log.LogError($"Could not save {path}: the graph could not be drawn.");
            else Write(path, () => PngWriter.Encode(pixels, width, height));
        });
    }

    private void Write(string path, Func<byte[]> make) => work.SaveBeside(path, () =>
    {
        SafeWrite.Write(path, make(), keep: 0);
        work.Log.Log($"Saved {path}.");
    });

    private ExportGraph BuildExport(MapGraph graph)
    {
        var settings = work.Settings;
        int selected = graph.NodeOf(_selected);
        bool connections = ConnectionsAlone, alone = RoutesAlone || connections;
        bool? twoWay = WantedTwoWay;
        var named = _shownRoutes.SelectMany(route => route.Nodes).ToHashSet();
        var maps = new List<ExportMap>();
        for (int node = 0; node < graph.Count; node++)
        {
            if (!_shown[node]) continue;
            int world = BranchOf(graph, node);
            string caption = settings.ExplorerNames || alone || named.Contains(node) ? ShownCaption(graph, node) : "";
            maps.Add(new ExportMap(graph.Ids[node], IsHidden(node) ? "" : graph.Names[node], caption, _x[node], _y[node], graph.Distances[node], world >= 0 ? graph.Ids[world] : 0,
                                   graph.NoWayIn.Length == graph.Count && graph.NoWayIn[node], Rgb(_tint[node]), _faint[node] && node != selected)
                         { Bookmark = settings.ExplorerShowMarks && _bookmarked[node] });
        }
        var links = new List<ExportLink>();
        for (int p = 0; p < graph.Pairs.Length; p++)
        {
            var pair = _links.Pairs[p];
            if (!IsLinkShown(pair, twoWay)) continue;
            var (dash, dim, forth, back) = Look(p);
            float strength = 0.42f * (_linkStrength.Length == graph.Pairs.Length ? _linkStrength[p] : 1f) * (_faint[pair.A] || _faint[pair.B] ? 0.3f : 1f);
            links.Add(new ExportLink(graph.Ids[pair.A], graph.Ids[pair.B], ExportWay.Of(pair.Forth), ExportWay.Of(pair.Back), dash, dim, forth, back, strength));
        }
        var routes = new List<ExportRoute>();
        foreach (var route in connections ? NoRoutes : _shownRoutes)
        {
            var steps = new (ExportDash Dash, bool Dim)[Math.Max(0, route.Nodes.Length - 1)];
            for (int step = 0; step < steps.Length; step++) steps[step] = StepLook(route.Nodes[step], route.Nodes[step + 1]);
            routes.Add(new ExportRoute(Rgb(RouteColour(route.Number)), [.. route.Nodes.Select(node => graph.Ids[node])], [.. steps.Select(s => s.Dash)], [.. steps.Select(s => s.Dim)]));
        }
        var rings = new List<ExportRing>();
        if (settings.ExplorerArrangement == "distance" && !alone && ReferenceEquals(_ringsOf, graph))
            foreach (var ring in ShownRings) rings.Add(new ExportRing(ring.Distance, ring.Outer + RingEdge));
        ExportLine[] lines = connections
            ? [.. _connections.Select(line => new ExportLine(graph.Ids[line.From], graph.Ids[line.To], Rgb(line.Colour), line.Dash, line.Dim, line.Beside, line.Both, ConnectionWide))]
            : [];
        return new ExportGraph(graph.Center >= 0 ? graph.Ids[graph.Center] : 0, maps, links, routes, lines, rings, DrawLinks: !alone)
        {
            Changes = [.. ShownChanges(twoWay).Select(change => new ExportChange(graph.Ids[change.A], graph.Ids[change.B], Rgb(ChangeColours[change.Kind]), change.Dash, change.Forth, change.Back))],
        };
    }
}
