using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private (MapGraph Graph, int Center, string Colour, string Unreached, bool Unlinked, int Depth, int Found, int Selected, int Routes, (int Preview, int From) Marked, bool Only, int Connected, int Links)? _styled;
    private bool[] _shown = [], _faint = [], _onRoute = [];
    private uint[] _tint = [];
    private float[] _linkStrength = [];
    private readonly List<(int Folder, int Maps, uint Colour)> _folders = [];
    private int _otherFolders, _otherMaps;

    private void Style(MapGraph graph, bool only, bool links)
    {
        var settings = work.Settings;
        int depth = settings.ExplorerDepthLimit ? settings.ExplorerDepth : -1;
        if (links) Connect(graph, graph.NodeOf(_selected));
        var now = (graph, graph.Center + _paletteVersion * 100000, settings.ExplorerColour, settings.ExplorerUnreached, settings.ExplorerUnlinked, depth, _foundVersion, _selected, _routesVersion,
                   (_previewRoute?.Number ?? -1, _routeFrom), only, links ? _connectedVersion : -1, _linksVersion);
        if (_styled == now) return;
        bool another = _styled?.Graph != graph;
        _styled = now;
        int count = graph.Count;
        if (_shown.Length != count) (_shown, _faint, _tint, _onRoute) = (new bool[count], new bool[count], new uint[count], new bool[count]);
        Array.Clear(_onRoute);
        foreach (var route in _shownRoutes)
            foreach (int node in route.Nodes) _onRoute[node] = true;
        if (!only && _previewRoute != null)
            foreach (int node in _previewRoute.Nodes) _onRoute[node] = true;
        if (_routeFrom != 0 && graph.NodeOf(_routeFrom) is >= 0 and int start) _onRoute[start] = true;
        if (another)
        {
            var sizes = new Dictionary<int, int>();
            foreach (int folder in graph.Folders) sizes[folder] = sizes.GetValueOrDefault(folder) + 1;
            _folders.Clear();
            foreach (var (folder, maps) in sizes.Where(f => f.Key != 0 && f.Value > 1).OrderByDescending(f => f.Value).ThenBy(f => f.Key).Take(Hues.Length).OrderBy(f => f.Key))
                _folders.Add((folder, maps, Hues[_folders.Count]));
            _otherFolders = sizes.Count - _folders.Count;
            _otherMaps = count - _folders.Sum(f => f.Maps);
            _linkStrength = new float[graph.Pairs.Length];
            for (int p = 0; p < _linkStrength.Length; p++)
                _linkStrength[p] = Math.Clamp(MathF.Sqrt(12f / Math.Max(graph.Degree(graph.Pairs[p].A), graph.Degree(graph.Pairs[p].B))), 0.2f, 1f);
        }
        bool searching = _foundOf.Text.Length > 0;
        bool dim = settings.ExplorerUnreached == "dim", hide = settings.ExplorerUnreached == "hide";
        int selected = graph.NodeOf(_selected);
        for (int node = 0; node < count; node++)
        {
            bool reached = graph.Distances[node] >= 0, near = depth < 0 || (reached && graph.Distances[node] <= depth);
            _shown[node] = only ? _onRoute[node] : links ? _connected[node]
                : ((settings.ExplorerUnlinked || graph.Groups[node] >= 0) && (reached || !hide) && near && (_links == graph || _links.Linked(node))) || node == selected || (searching && _isFound[node]) || _onRoute[node];
            _faint[node] = !only && !links && !_onRoute[node] && ((!reached && dim) || (searching && !_isFound[node]));
            _tint[node] = settings.ExplorerColour switch
            {
                "distance" => reached ? Shade(graph.Distances[node] / (float)Math.Max(1, graph.Farthest)) : _unreached,
                "folder" => _folders.FindIndex(f => f.Folder == graph.Folders[node]) is >= 0 and int slot ? _folders[slot].Colour : Apart,
                _ => Plain,
            };
        }
    }

    private bool Faint(int node) => _faint[node] && node != _selectedNode && node != _hover;

    private uint Dimmed(int node, uint color) => Faint(node) ? Faded(color, 0.3f) : color;
}
