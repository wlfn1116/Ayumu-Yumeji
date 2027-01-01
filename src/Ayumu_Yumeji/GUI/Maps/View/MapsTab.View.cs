using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private Vector2 _center;
    private (int X, int Y) Middle => ((int)MathF.Floor(_center.X / 16f), (int)MathF.Floor(_center.Y / 16f));
    private bool _fitOnDraw;
    private int _fitFrames;
    private Vector2 _canvasSize;
    private bool _panned;
    private int _selected;
    private (MapEvent Event, EventPage? Page)[] _shown = [];
    private (PageOverlay? Pages, bool Editor) _shownFor;
    private readonly List<MapLink> _links = [];
    private readonly Dictionary<int, Destination[]> _ways = [];
    private readonly Dictionary<(int X, int Y), Lead[]> _arrivals = [];
    private MapLeads _leads = MapLeads.None;
    private Guard[] _guards = [Guard.None];
    private readonly List<(int X, int Y)> _marks = [];
    private readonly HashSet<(int X, int Y)> _marked = [];
    private readonly List<((int X, int Y) From, (int X, int Y) To, Vector2 Way)> _lines = [];
    private readonly Dictionary<(int X, int Y), List<Vector2>> _joined = [];
    private readonly Dictionary<(int Guard, bool Several), string> _waits = [];
    private int _linksVersion = -1, _linksMap = -1, _linksStamp;
    private MapGraph? _linksGraph;

    private void RefreshShown(Game game, Map map)
    {
        bool editor = work.Settings.EditorView;
        var pages = work.Pages;
        if (_shownFor == (pages, editor)) return;
        _shownFor = (pages, editor);
        _shown = MapCanvas.Shown(map, pages, editor, game.Database.Is2003);
    }

    private void RefreshLinks(Map map)
    {
        var graph = work.Graph;
        if (_linksVersion == work.GameVersion && _linksMap == map.Id && ReferenceEquals(_linksGraph, graph)) return;
        (_linksVersion, _linksMap, _linksGraph) = (work.GameVersion, map.Id, graph);
        _linksStamp++;
        _links.Clear();
        _ways.Clear();
        _arrivals.Clear();
        _marks.Clear();
        _marked.Clear();
        _lines.Clear();
        _joined.Clear();
        _waits.Clear();
        (_leads, _guards) = (MapLeads.None, [Guard.None]);
        if (work.Index is not { } index) return;
        foreach (var link in index.Links)
            if (link.At.Map == map.Id && Source(map, new Lead(link.At, link.ToMap, link.ToX, link.ToY, link.Guard, false, link.X, link.Y)) is { } from &&
                map.Holds(from.X, from.Y))
            {
                _links.Add(link with { X = from.X, Y = from.Y });
                if (_marked.Add((from.X, from.Y))) _marks.Add((from.X, from.Y));
            }
        (_leads, _guards) = graph != null ? (graph.LeadsOf(map.Id), graph.Guards) : (MapLeads.FromIndex(index, map.Id), index.Guards);
        foreach (var ev in map.Events.Values)
        {
            if (_leads.Of(ev.Id) is not { Length: > 0 } known) continue;
            _ways[ev.Id] = Array.FindAll(known, to => Has(ev, to.Lead));
            if ((_ways[ev.Id].Length > 0 || Has(ev, c => c.PartyTarget != null || c.PartyMapVariable > 0)) && map.Holds(ev.X, ev.Y) && _marked.Add((ev.X, ev.Y)))
                _marks.Add((ev.X, ev.Y));
        }
        foreach (var (square, leads) in _leads.Arrivals)
            if (leads.Select(lead => Present(map, lead)).OfType<Lead>().ToArray() is { Length: > 0 } arriving) _arrivals[square] = arriving;
        JoinSquares(map);
    }

    private void JoinSquares(Map map)
    {
        var known = new HashSet<((int, int), (int, int))>();
        foreach (var link in _links)
        {
            (int X, int Y) from = (link.X, link.Y), to = (link.ToX, link.ToY);
            if (link.ToMap != map.Id || from == to || !map.Holds(to.X, to.Y) || known.Contains((to, from)) || !known.Add((from, to))) continue;
            Vector2 way = Vector2.Normalize(new Vector2(to.X - from.X, to.Y - from.Y));
            _lines.Add((from, to, way));
            Join(from, way);
            Join(to, -way);
        }
    }

    private void Join((int X, int Y) square, Vector2 way)
    {
        if (!_joined.TryGetValue(square, out var ways)) _joined[square] = ways = [];
        ways.Add(way);
    }

    private static bool Has(MapEvent ev, Predicate<EventCommand> command) => ev.Pages.Exists(page => Array.Exists(page.Commands, command));

    private static bool Has(MapEvent ev, Lead lead) =>
        lead.FromX >= 0 ? Has(ev, c => c.PartyTarget == (lead.ToMap, lead.ToX, lead.ToY)) : Has(ev, c => c.PartyMapVariable > 0 || c.Code == Cmd.CallEvent);

    private MapEvent? Source(Map map, Lead lead) =>
        map.Events.TryGetValue(lead.At.Event, out var ev) && Has(ev, lead) ? ev
        : lead.FromX < 0 ? null : EventsAt(map, (lead.FromX, lead.FromY)).FirstOrDefault(other => Has(other, lead));

    private Lead? Present(Map map, Lead lead) =>
        lead.At.Map != map.Id ? lead
        : Source(map, lead) is not { } ev ? null
        : lead.FromX < 0 ? lead : lead with { At = lead.At with { Event = ev.Id }, FromX = ev.X, FromY = ev.Y };

    private string Waits(Lead lead)
    {
        if (!_waits.TryGetValue((lead.Guard, lead.Several), out string? text))
            _waits[(lead.Guard, lead.Several)] = text = string.Join(" ", WayWords.Conditions(_guards[lead.Guard], lead.Several, work.Game!.Database, work.Translation));
        return text;
    }

    private void DrawCanvas(Game game, ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers)
    {
        Vector2 size = ImGui.GetContentRegionAvail();
        if (size.X < 16f || size.Y < 16f) return;
        Vector2 origin = ImGui.GetCursorScreenPos();
        Canvas("##map_canvas", size);
        bool active = ImGui.IsItemActive(), pointer = MouseOver(), jumped = _focusView;
        if (_focusView || _takeKeys)
        {
            _focusView = false;
            FocusOnItem();
        }
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(origin, origin + size, GameArt.Back);
        if (_scene is not { } scene)
        {
            var padding = ImGui.GetStyle().WindowPadding;
            float high = ImGui.GetTextLineHeight(), y = PanePlace.BesideTabs(origin.Y + padding.Y, high, covers);
            dl.AddText(new Vector2(PanePlace.Uncovered(origin.X, padding.X, y, y + high, covers), y),
                       ImGui.GetColorU32(Theme.Faint.OnCanvas), "Pick a map from the list.");
            return;
        }
        var map = scene.Map;
        if (Locked) SetTool(Tool.Select);
        var reach = Reach(map);
        bool keys = CursorKeys(map, reach, jumped);
        var view = MoveView(map, origin, size, pointer, active, keys);
        FindCopies(scene, view);

        dl.PushClipRect(origin, view.End, true);
        DrawPicture(dl, game, scene, view);
        DrawMarks(dl, game, scene, view);
        var io = ImGui.GetIO();
        var under = view.Under(io.MousePos);
        bool spans = _stroking && Spans || _bending != null && pointer;
        (int X, int Y)? hover = keys ? null : spans ? reach.Nearest(under.X, under.Y) : pointer && reach.Holds(under.X, under.Y) ? under : null,
                        cursor = keys ? (_cursor.X, _cursor.Y) : null;
        bool onTiles = _layer != EditLayer.Events;
        if (onTiles) UseTileTool(dl, map, view, hover, cursor, pointer);
        else DragOnEvents(dl, map, view, hover);
        if (cursor is { } on)
        {
            var (min, max) = view.Box(on.X, on.Y);
            GridCursor.Draw(dl, min, max, inside: true);
        }
        if (scene.Problem != null) MapCanvas.ViewNote(dl, origin, scene.Problem, covers);
        DrawStatus(dl, scene, view, cursor ?? hover, covers);
        dl.PopClipRect();

        if (!onTiles) ClickOnEvents(map, view, hover, pointer && !keys);
        if (ImGui.IsWindowFocused() && !io.WantTextInput && !AnyPopup)
        {
            if (onTiles) TileKeys(map, cursor);
            else EventKeys(map, cursor ?? hover);
        }
        if (_cursor.Keyboard) CursorActions(map, view, hover);
        if (hover is { } over) _cursor.Place(over.X, over.Y);
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Right) && !ImGui.IsMouseDown(ImGuiMouseButton.Middle)) _panned = false;
        DrawSquareMenu(game, map);
        DrawSquareDialogs(game, map);
        DrawTileMenu(map);
        if ((_menuAt != null || _tileMenuAt != null) && !ImGui.IsPopupOpen("##square_menu") && !ImGui.IsPopupOpen("##tile_menu"))
            (_menuAt, _tileMenuAt) = (null, null);
    }

    private MapOnScreen MoveView(Map map, Vector2 origin, Vector2 size, bool pointer, bool active, bool keys)
    {
        var settings = work.Settings;
        var io = ImGui.GetIO();
        Vector2 extent = MapLens.Extent(map);
        if (_fitFrames > 0) _fitFrames--;
        if (_fitOnDraw || (_fitFrames > 0 && size != _canvasSize))
        {
            _fitOnDraw = false;
            settings.MapZoom = MapLens.Fitting(size, extent);
            _center = extent * 0.5f;
        }
        _canvasSize = size;
        if (pointer && io.MouseWheel != 0f) Zoom(io.MouseWheel > 0f ? 1 : -1, io.MousePos - (origin + size * 0.5f));
        if (active && MapLens.Dragging && !(_selecting && _selectsWith == ImGuiMouseButton.Right))
        {
            _center -= io.MouseDelta / settings.MapZoom;
            _panned = true;
        }
        if (keys)
        {
            _cursor.View(ref _center, size * 0.5f / settings.MapZoom);
            if (_cursor.Moved || _cursor.Appeared) _cursorMovedAt = ImGui.GetTime();
        }
        var (across, down) = LoopCopies(map);
        Vector2 reach = new Vector2(across, down) * extent;
        _center = Vector2.Clamp(_center, -reach, extent + reach);
        return MapOnScreen.Around(_center, settings.MapZoom, origin, size) with { Loops = Around };
    }
}
