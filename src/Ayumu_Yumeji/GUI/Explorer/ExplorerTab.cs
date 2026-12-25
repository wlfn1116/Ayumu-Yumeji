using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab(Workspace work) : ITab
{
    public string Title => "Explorer";

    private Game? _game;
    private GameIndex? _index;
    private MapGraph? _graph;
    private (int Center, int DebugRooms) _markedAs;

    private GameData Data => work.Data;
    private ExplorerMarks Marks => work.Data.Marks;

    private ExplorerThumbnails? _thumbnails;

    private readonly FloatingPane _floatingPane = new("Properties###explorer_pane_float", "##explorer_pane", work.Settings.ExplorerPane, rows: true);

    private int _selected, _routeFrom;

    private readonly List<int> _history = [];
    private int _historyAt = -1, _stepped;
    private const int MostHistory = 200;
    private bool _focusPane;

    public void ForgetGame() => Forget();

    public void Dispose() => Forget();

    private void Forget()
    {
        ForgetCompare();
        _arranging?.Cancel();
        _arranging = null;
        _thumbnails?.Dispose();
        _thumbnails = null;
        (_game, _index, _graph, _ringsOf, _saved, _arranged, _taken) = (null, null, null, null, null, null, null);
        (_placed, _progress, _selected, _routeFrom, _hover) = (false, -1f, 0, 0, -1);
        _history.Clear();
        (_historyAt, _stepped, _previewRoute, _pictureTo) = (-1, 0, null, null);
        (_menuSearch, _menuSearchOf, _namesOf, _labelsOf, _hiddenOf, _blocks, _paneOf) = (null, default, default, default, default, default, default);
        (_overviewOf, _unsureOf, _linkKeyOf, _conditionsOf, _bookmarksOf, _markedOf) = (default, default, default, default, default, default);
        (_fit, _follow, _move, _glide) = (true, false, null, null);
        (_styled, _open, _openOf, _links, _linksOf, _connectedOf, _nearFor) = (null, null, default, null!, default, default, default);
        ForgetRoutes();
        (_wasAlone, _viewBefore) = (false, null);
        _foundOf = (null, "");
        _found.Clear();
        _find = "";
    }

    public void Draw()
    {
        if (work.Game is not { } game)
        {
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        if (work.Index is null)
        {
            ColoredText(Gray, work.MapsUnread);
            return;
        }
        UseGame(game);
        if (work.Graph is { } made && !ReferenceEquals(made, _graph)) Rebuild(work.GraphIndex!, made);
        else if (_graph == null)
        {
            ColoredText(Gray, work.GraphFailed ? "The map graph could not be made. The log says why." : "The game's maps are still being read.");
            return;
        }
        var graph = _graph!;
        FollowMarks(graph);
        Relink(graph);
        ReadPalette();
        MakeHidden(graph);
        MakeLabels(graph);
        TakeArranged(graph);
        Find(graph);
        TakeAsked(graph);

        var settings = work.Settings;
        if (_thumbnails != null && (!settings.ExplorerThumbnails || _thumbnails.Whole != settings.ExplorerWholeMaps))
        {
            _thumbnails.Dispose();
            _thumbnails = null;
        }
        if (_thumbnails == null && settings.ExplorerThumbnails && graph.Count > 0)
            _thumbnails = new ExplorerThumbnails(game, settings.ExplorerWholeMaps, Data.Explorer, work.Log);
        _thumbnails?.Follow(graph);
        _thumbnails?.Frame(settings.LargePictures);

        var style = ImGui.GetStyle();
        float avail = ImGui.GetContentRegionAvail().X;
        float least = Em(15f), leastPane = Em(22f), mostPane = avail * 0.5f, room = avail - least - FloatingPane.SplitterWidth - style.ItemSpacing.X * 2f;
        var pane = settings.ExplorerPane;
        bool floating = settings.SidePanes == "floating";
        if (pane.Width <= 0f) pane.Width = Math.Clamp(avail * 0.27f, leastPane, Em(25f));
        room -= _floatingPane.FitColumn(leastPane, MathF.Min(mostPane, room));
        float wide = floating || !pane.OnRight ? 0f : least + MathF.Max(0f, room);

        DrawToolbar(graph);
        if (!floating && !pane.OnRight)
            using (_floatingPane.Column(last: false)) DrawTabs(game, graph);
        ImGui.BeginChild("##explorer_graph", new Vector2(wide, 0), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (floating) _floatingPane.PlaceHere(new Vector2(leastPane, Em(8f)), mostPane);
        DrawCanvas(graph, floating ? [_floatingPane.Rect] : []);
        ImGui.EndChild();
        if (!floating && pane.OnRight)
            using (_floatingPane.Column(last: true)) DrawTabs(game, graph);
        else if (floating && _floatingPane.Begin())
        {
            DrawTabs(game, graph);
            _floatingPane.End();
        }
        Keys(graph);
        Remember();
        FollowMarks(graph);
    }

    private void UseGame(Game game)
    {
        if (ReferenceEquals(game, _game)) return;
        (_game, _saved) = (game, Data.TakeArrangement());
    }

    private void Remember()
    {
        if (_selected == 0 || _selected == _stepped || (_historyAt >= 0 && _history[_historyAt] == _selected)) return;
        _stepped = 0;
        _history.RemoveRange(_historyAt + 1, _history.Count - _historyAt - 1);
        _history.Add(_selected);
        if (_history.Count > MostHistory) _history.RemoveAt(0);
        _historyAt = _history.Count - 1;
    }

    private bool CanStep(int by) => by < 0 ? (_selected == 0 && _historyAt >= 0) || _historyAt > 0 : _historyAt < _history.Count - 1;

    private void Step(MapGraph graph, int by)
    {
        if (!CanStep(by)) return;
        bool moving = by > 0 || _selected != 0;
        while (true)
        {
            if (moving)
            {
                if (by < 0 ? _historyAt <= 0 : _historyAt >= _history.Count - 1) return;
                _historyAt += by;
            }
            moving = true;
            int map = _history[_historyAt];
            if (graph.NodeOf(map) is not (>= 0 and int node)) continue;
            (_selected, _stepped) = (map, map);
            Reveal(node);
            return;
        }
    }

    private void TakeAsked(MapGraph graph)
    {
        if (!work.Asks.Take(out ExplorerAsk asked)) return;
        if (asked.From != 0 && graph.NodeOf(asked.From) is >= 0 and int from) _routeFrom = from == graph.Center ? 0 : graph.Ids[from];
        if (asked.Select != 0 && graph.NodeOf(asked.Select) is >= 0 and int node)
        {
            Select(graph, node);
            _focusPane = true;
        }
        if (asked.OnlyRoutes) (_onlyRoutes, _onlyConnections) = (true, false);
    }

    private const string DebugRoomHelp = "Only reachable in a test play, so routes and distances from the Start/Center don't go through it. D";
    private const string CenterHelp = "Routes start from it and distances are counted from it. Only one map can be the Start/Center; turning it off moves it back to the map a new game starts on. S";
    private const string BookmarkHelp = "Marks the map on the graph and adds it to the Bookmarks list. B";

    private void ApplyMarks(MapGraph graph)
    {
        _markedAs = (Data.Center, Marks.DebugRoomsVersion);
        graph.SetMarks(Marks.DebugRooms, Data.Center != 0 && graph.NodeOf(Data.Center) is >= 0 and int node ? node : graph.Start);
    }

    private void FollowMarks(MapGraph graph)
    {
        if (_markedAs == (Data.Center, Marks.DebugRoomsVersion)) return;
        ApplyMarks(graph);
        (_routesOf, _paneOf, _overviewOf, _hiddenOf, _styled, _ringsOf, _blocks, _linksOf) = (default, default, default, default, null, null, default, default);
        if (work.Settings.ExplorerArrangement is "distance" or "levels" or "branches" && _x.Length == graph.Count)
        {
            GlideFromHere();
            (_fit, _fitGlides) = (true, true);
        }
    }
}
