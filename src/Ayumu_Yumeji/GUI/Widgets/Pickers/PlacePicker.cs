using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class PlacePicker
{
    private uint _for, _doneFor;
    private bool _open, _dialog;
    private string _title = "";
    private const string NoMap = "Pick a map from the list.";
    private static int _made;
    private readonly string _id = "###place_picker" + ++_made;

    public int Node { get; private set; }
    public int X { get; private set; }
    public int Y { get; private set; }
    public int Direction { get; private set; } = -1;
    private string[] _directions = [];
    private bool _tree;
    private bool _areas;
    private bool? _onEvent;
    private bool _bounds, _dragging;
    private (int X, int Y) _from, _to;
    private readonly GridCursor _cursor = new();
    private string _filter = "", _applied = "\0";
    private readonly List<MapInfo> _filtered = [], _listed = [];
    private readonly RowKeys _keys = new();
    private readonly Dictionary<(int Id, bool Changed), (float Room, string Label, bool Cut)> _labels = [];
    private bool _reveal;
    private MapScene? _scene;
    private readonly SceneLoader _loader = new();
    private Game? _sceneGame;
    private int _sceneMap;
    private string? _problem;
    private readonly MapLens _lens = new();
    private (MapEvent Event, EventPage? Page)[] _shown = [];
    private bool _toSquare, _fitWhole;
    private bool _moved;
    private string _line = "", _boundsLine = "";
    private (int Node, int X, int Y, int Version, int Translation) _lineOf = (-1, 0, 0, 0, 0);
    private (int Left, int Top, int Right, int Bottom) _boundsLineOf = (-1, 0, 0, 0);

    public (int Left, int Top, int Right, int Bottom) Bounds =>
        (Math.Min(_from.X, _to.X), Math.Min(_from.Y, _to.Y), Math.Max(_from.X, _to.X), Math.Max(_from.Y, _to.Y));

    public bool TookEnter { get; private set; }

    public bool Field(Game game, Workspace work, uint field, string title, ref (int Map, int X, int Y) to, float width)
    {
        if (AskField("##place", to.Map == 0 ? Words.None : work.Text!.Place(to.Map, to.X, to.Y), width))
        {
            var (map, x, y) = to.Map == 0 ? game.Tree.StartOf(0) : to;
            Ask(field, title, map, x, y);
        }
        if (!Took(field, out int picked, out int column, out int line)) return false;
        to = (picked, column, line);
        return true;
    }

    private void Set(int node, int x, int y, bool tree, bool areas, string[]? directions, int direction)
    {
        (Node, X, Y, _tree, _areas) = (node, x, y, tree, areas);
        (_bounds, _dragging, _onEvent) = (false, false, null);
        _directions = directions ?? [];
        Direction = _directions.Length > 0 ? Math.Clamp(direction, 0, _directions.Length - 1) : -1;
        (_filter, _applied, _reveal, _moved, TookEnter) = ("", "\0", true, false, false);
        _labels.Clear();
        Release();
    }

    public void Ask(uint field, string title, int node, int x, int y, bool tree = true, bool areas = false,
                    string[]? directions = null, int direction = 0, bool? onEvent = null)
    {
        (_for, _title, _open, _dialog) = (field, title, true, true);
        Set(node, x, y, tree, areas, directions, direction);
        _onEvent = onEvent;
    }

    public void Start(int node, int x, int y, string[]? directions = null, int direction = 0)
    {
        _dialog = false;
        Set(node, x, y, tree: true, areas: false, directions, direction);
    }

    public void AskBounds(uint field, string title, int map, int left, int top, int right, int bottom)
    {
        (_for, _title, _open, _dialog) = (field, title, true, true);
        Set(map, left, top, tree: false, areas: false, null, 0);
        (_bounds, _from, _to) = (true, (left, top), (right, bottom));
    }

    public bool Took(uint field, out int node, out int x, out int y)
    {
        (node, x, y) = (Node, X, Y);
        if (field == 0 || _doneFor != field) return false;
        _doneFor = 0;
        return true;
    }

    public void Release()
    {
        _loader.Dispose();
        (_scene, _sceneGame, _sceneMap, _problem) = (null, null, 0, null);
    }

    public void Draw(Game game, Workspace work)
    {
        OpenAsked(_id, ref _open);
        var style = ImGui.GetStyle();
        float frame = ImGui.GetFrameHeight(), gap = style.ItemSpacing.Y, list = _tree ? Em(16f) + style.ItemSpacing.X : 0f;
        float under = Direction >= 0 ? frame * 3f + gap * 4f : frame * 2f + gap * 3f;
        Vector2 Around(Vector2 box) => DialogAround(new Vector2(list + box.X, box.Y + under));
        var least = new Vector2(Em(20f), Em(10f));
        if (!BeginResizable(Id(_title, _id), "place_picker", Around(Room(list, least)), Around(least), work.Settings.DialogSizes))
        {
            if (_dialog) Release();
            return;
        }
        var space = ImGui.GetContentRegionAvail();
        bool accept = Body(game, work, new Vector2(space.X - list, space.Y - under));
        ImGui.Spacing();
        var io = ImGui.GetIO();
        bool enter = EnterKey() && ImGui.IsWindowFocused() && (io.WantTextInput || !io.NavVisible) && !TookEnter;
        string? wrong = WrongSquare;
        ImGui.BeginDisabled(wrong != null);
        accept |= Theme.PrimaryButton("OK", DialogButton) || enter;
        ImGui.EndDisabled();
        if (wrong != null) Tip(wrong, disabled: true);
        else if (accept)
        {
            _doneFor = _for;
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        CancelButton();
        ImGui.EndPopup();
    }

    private string? WrongSquare => _onEvent is not { } wanted ? null
        : _scene is not { } scene ? _problem ?? NoMap
        : MapEdits.Free(scene.Map, X, Y) != wanted ? null
        : wanted ? "There's no event on this square." : "There's already an event on this square.";

    public bool Body(Game game, Workspace work, Vector2? room = null)
    {
        var style = ImGui.GetStyle();
        float list = _tree ? Em(16f) : 0f;
        Vector2 box = room ?? Room(list, new Vector2(Em(8f)));
        TookEnter = false;
        if (_tree)
        {
            ImGui.BeginGroup();
            DrawTree(game, work, new Vector2(list, box.Y));
            ImGui.EndGroup();
            ImGui.SameLine();
        }
        bool accept = DrawMap(game, work, box);

        var at = (Node, X, Y, work.GameVersion, work.TranslationVersion);
        if (_lineOf != at) (_lineOf, _line) = (at, Node > 0 ? work.Text?.Place(Node, X, Y) ?? "" : Words.None);
        var bounds = Bounds;
        if (_bounds && _boundsLineOf != bounds)
            (_boundsLineOf, _boundsLine) = (bounds, BoundsLine(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom));
        float left = ImGui.GetCursorPosX();
        InlineLabel(_bounds ? _boundsLine : _line);
        if (_tree) ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), left + list + style.ItemSpacing.X));
        var (zoomed, fitted) = MapLens.ZoomButtons("place_zoom", _lens.Zoom,
            "Fit the map to the view. Scroll to zoom; drag with the right or middle button, or press Ctrl+arrow keys, to move.");
        if (zoomed != 0) _lens.Step(zoomed);
        _fitWhole |= fitted;

        if (Direction >= 0)
        {
            FormLabel("Direction", LabelWidth("Direction"));
            int direction = Direction;
            if (OptionRow.Radios(_directions, ref direction, ChoiceGap, wraps: false)) Direction = direction;
        }
        return accept;
    }

    private static Vector2 Room(float list, Vector2 least)
    {
        var work = ImGui.GetMainViewport().WorkSize;
        return new(Math.Clamp(work.X - list - Em(6f), least.X, Em(38f)), Math.Clamp(work.Y - Em(16f), least.Y, Em(28f)));
    }

    internal static string BoundsLine(int left, int top, int right, int bottom) =>
        $"{CommandText.Square(left, top)} - {CommandText.Square(right, bottom)}";

    private void Pick(Game game, MapInfo info)
    {
        int node = _areas ? info.Id : game.Tree.MapOf(info.Id);
        if (node == Node) return;
        (Node, _moved) = (node, true);
    }

    private void DrawTree(Game game, Workspace work, Vector2 size)
    {
        ImGui.SetNextItemWidth(size.X);
        FilterBox("##place_filter", FittingHint("Filter by name or number", "Filter"), ref _filter);
        bool entered = EnterPressed();
        string filter = _filter.Trim();
        ImGui.BeginChild("##place_tree", new Vector2(size.X, size.Y - ImGui.GetFrameHeightWithSpacing()), ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        if (filter.Length > 0)
        {
            if (filter != _applied)
            {
                _applied = filter;
                MapsTab.FilterMaps(work, game, filter, _filtered);
            }
            if (_filtered.Count == 0) ColoredText(Gray, "No map matches.");
            if (entered)
            {
                TookEnter = true;
                if (_filtered.Count > 0) Pick(game, _filtered[0]);
            }
            _keys.Begin(_filtered.Count, row => MapsTab.NodeLabel(work, _filtered[row]));
            foreach (int i in VisibleRows(_filtered.Count, _keys.Shown))
            {
                DrawLeaf(game, work, _filtered[i], reveal: false);
                _keys.Row(i);
            }
            _reveal = true;
        }
        else
        {
            _applied = "\0";
            _keys.Begin(_listed.Count, row => MapsTab.NodeLabel(work, _listed[row]));
            _listed.Clear();
            if (game.Tree.Maps.TryGetValue(0, out var root)) foreach (int child in root.Children) DrawNode(game, work, child);
            else
                foreach (var info in game.Tree.Maps.Values)
                {
                    DrawLeaf(game, work, info, _reveal);
                    Listed(info);
                }
            _reveal = false;
        }
        ImGui.EndChild();
    }

    private void Listed(MapInfo info)
    {
        _keys.Row(_listed.Count);
        _listed.Add(info);
    }

    private void DrawNode(Game game, Workspace work, int id)
    {
        if (!game.Tree.Maps.TryGetValue(id, out var info)) return;
        if (info.Children.Count == 0)
        {
            DrawLeaf(game, work, info, _reveal);
            Listed(info);
            return;
        }
        var flags = ImGuiTreeNodeFlags.OpenOnArrow | ImGuiTreeNodeFlags.OpenOnDoubleClick | ImGuiTreeNodeFlags.SpanAvailWidth;
        if (Node == id) flags |= ImGuiTreeNodeFlags.Selected;
        if (_reveal && game.Tree.IsUnder(Node, id)) ImGui.SetNextItemOpen(true);
        string label = MapsTab.FittedNode(work, info, false, _labels, out bool cut);
        bool enter = EnterOn(label), gray = MapsTab.GrayIfNoFile(game, work, info);
        bool open = ImGui.TreeNodeEx(label, flags);
        if (gray) ImGui.PopStyleColor();
        MapsTab.WholeName(work, info, cut);
        if ((ImGui.IsItemClicked() && !ImGui.IsItemToggledOpen()) || enter) Pick(game, info);
        if (_reveal && Node == id) ImGui.SetScrollHereY(0.3f);
        Listed(info);
        if (!open) return;
        foreach (int child in info.Children) DrawNode(game, work, child);
        ImGui.TreePop();
    }

    private void DrawLeaf(Game game, Workspace work, MapInfo info, bool reveal)
    {
        var flags = ImGuiTreeNodeFlags.Leaf | ImGuiTreeNodeFlags.NoTreePushOnOpen | ImGuiTreeNodeFlags.SpanAvailWidth;
        if (Node == info.Id) flags |= ImGuiTreeNodeFlags.Selected;
        string label = MapsTab.FittedNode(work, info, false, _labels, out bool cut);
        bool enter = EnterOn(label), gray = MapsTab.GrayIfNoFile(game, work, info);
        ImGui.TreeNodeEx(label, flags);
        if (gray) ImGui.PopStyleColor();
        MapsTab.WholeName(work, info, cut);
        if (ImGui.IsItemClicked() || enter || ImGui.IsItemActivated()) Pick(game, info);
        if (reveal && Node == info.Id) ImGui.SetScrollHereY(0.3f);
    }

    private MapScene? Scene(Game game, Workspace work)
    {
        int id = game.Tree.MapOf(Node);
        if (!ReferenceEquals(_sceneGame, game) || _sceneMap != id)
        {
            Release();
            (_sceneGame, _sceneMap) = (game, id);
            _loader.Want(game, id, work.MapInMemory);
        }
        var scene = _loader.Scene();
        if (scene != null && !ReferenceEquals(scene, _scene)) (_toSquare, _shown) = (true, MapCanvas.Shown(scene.Map, work.Pages, editor: true, game.Database.Is2003));
        _scene = scene;
        _problem = _loader.Loading ? "Reading the map." : _loader.Problem;
        return _scene;
    }

    private unsafe bool DrawMap(Game game, Workspace work, Vector2 size)
    {
        Vector2 origin = ImGui.GetCursorScreenPos();
        Canvas("##place_map", size);
        if (_tree) ImGui.SetItemDefaultFocus();
        bool hovered = MouseOver(), active = ImGui.IsItemActive();
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(origin, origin + size, GameArt.Back);
        if (Scene(game, work) is not { } scene)
        {
            Vector2 pad = ImGui.GetStyle().WindowPadding;
            dl.PushClipRect(origin, origin + size, true);
            dl.AddText(ImGui.GetFont(), ImGui.GetFontSize(), origin + pad, ImGui.GetColorU32(Theme.Faint.OnCanvas), _problem ?? NoMap, MathF.Max(1f, size.X - pad.X * 2f));
            dl.PopClipRect();
            return false;
        }
        var map = scene.Map;
        bool keys = _cursor.Update(map.Width, map.Height, _bounds ? GridCursor.Shift.Stretches : GridCursor.Shift.Moves);
        AimLens(map, size);
        _lens.Move(origin, size, hovered, active);
        if (keys) _cursor.View(ref _lens.Center, size * 0.5f / _lens.Zoom);
        var view = _lens.View(origin, size, MapLens.Extent(map));

        dl.PushClipRect(origin, view.End, true);
        MapCanvas.WholeMap(dl, scene, work.Settings, _shown, editor: true, view);
        bool done = _bounds ? PickBounds(dl, map, view, hovered, keys) : PickSquare(dl, map, view, hovered, active, keys);
        if (scene.Problem != null) MapCanvas.ViewNote(dl, origin, scene.Problem);
        dl.PopClipRect();
        return done;
    }

    private static (int X, int Y) Nearest(Map map, int x, int y) => (Math.Clamp(x, 0, map.Width - 1), Math.Clamp(y, 0, map.Height - 1));

    private void AimLens(Map map, Vector2 size)
    {
        var extent = MapLens.Extent(map);
        if (_moved)
        {
            _moved = false;
            (X, Y) = Nearest(map, X, Y);
        }
        if (_toSquare && _bounds) (_toSquare, _fitWhole) = (false, true);
        if (_toSquare)
        {
            _toSquare = false;
            _cursor.Place(X, Y);
            float fit = MathF.Min(size.X / extent.X, size.Y / extent.Y);
            _lens.Zoom = fit >= 2f ? 2f : fit >= 1.5f ? 1.5f : 1f;
            _lens.Look(new Vector2(X * 16f + 8f, Y * 16f + 8f), size, extent);
        }
        if (_fitWhole)
        {
            _fitWhole = false;
            _lens.Fit(size, extent);
        }
    }

    private bool PickBounds(ImDrawListPtr dl, Map map, in MapOnScreen view, bool hovered, bool keys)
    {
        var (x, y) = view.Under(ImGui.GetIO().MousePos);
        var on = Nearest(map, x, y);
        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) (_dragging, _from, _to) = (true, on, on);
        else if (_dragging && ImGui.IsMouseDown(ImGuiMouseButton.Left)) _to = on;
        else _dragging = false;
        if (_cursor.Space)
        {
            (_from, _to) = ((_cursor.X, _cursor.Y), (_cursor.X, _cursor.Y));
            _cursor.Stretched = false;
        }
        else if (keys && _cursor.Stretched) (_from, _to) = ((_cursor.FromX, _cursor.FromY), (_cursor.X, _cursor.Y));
        var (left, top, right, bottom) = Bounds;
        MapCanvas.AreaFrame(dl, view.At(left, top), view.At(right + 1, bottom + 1));
        if (keys) _cursor.Mark(dl, view.TopLeft, new Vector2(view.Tile));
        else
        {
            _cursor.Place(_to.X, _to.Y);
            (_cursor.FromX, _cursor.FromY, _cursor.Stretched) = (_from.X, _from.Y, true);
        }
        return _cursor.Enter;
    }

    private bool PickSquare(ImDrawListPtr dl, Map map, in MapOnScreen view, bool hovered, bool active, bool keys)
    {
        var hover = hovered && !keys ? view.Under(ImGui.GetIO().MousePos, map) : null;
        if (hover is { } under)
        {
            if (active && ImGui.IsMouseDown(ImGuiMouseButton.Left)) (X, Y) = under;
            if (under != (X, Y)) dl.AddOutline(view.At(under.X, under.Y), view.At(under.X + 1, under.Y + 1), Rgba(255, 255, 255, 110));
        }
        if (_cursor.Space || _cursor.Enter && (_cursor.X, _cursor.Y) != Nearest(map, X, Y)) (X, Y) = (_cursor.X, _cursor.Y);
        if (map.Holds(X, Y))
        {
            uint accent = ImGui.GetColorU32(Theme.Mark.OnCanvas);
            var (min, max) = view.Box(X, Y);
            dl.AddOutline(min, max, accent);
            dl.AddOutline(min + Vector2.One, max - Vector2.One, accent);
            if (view.Tile >= 8f) dl.AddOutline(min + new Vector2(2f), max - new Vector2(2f), Rgba(0, 0, 0, 200));
        }
        if (keys) _cursor.Mark(dl, view.TopLeft, new Vector2(view.Tile));
        else _cursor.Place(X, Y);
        return (hover != null && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && !ImGui.IsWindowAppearing()) || _cursor.Enter;
    }
}
