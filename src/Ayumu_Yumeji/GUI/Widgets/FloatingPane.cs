using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class FloatingPane(string title, string content, SidePane pane, float leastEms, bool rows = false)
{
    private const ImGuiWindowFlags Flags = ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse |
                                           ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing;

    private static readonly Vector2[] Corners = [new(1f, 1f), new(-1f, 1f), new(-1f, -1f), new(1f, -1f)];

    private static readonly (ImGuiDir Side, Vector2 Pull)[] Borders =
        [(ImGuiDir.Left, new(-1f, 0f)), (ImGuiDir.Right, new(1f, 0f)), (ImGuiDir.Up, new(0f, -1f)), (ImGuiDir.Down, new(0f, 1f))];

    public const float SplitterWidth = 6f;

    private readonly string _split = content + "_split";
    private ImGuiWindowPtr _window;
    private FloatingPane? _beyond;
    private Vector2 _min, _max, _least, _at, _size, _shownAt, _grab;
    private bool _fits, _moving, _keyed;
    private float _most;
    private PaneSize _column;

    public (Vector2 Min, Vector2 Max) Rect => _fits ? (_at, _at + _size) : default;

    private float Width => MathF.Min(pane.Width, MathF.Max(_most, _least.X));

    private float Docked => MathF.Max(0f, MathF.Min(MathF.Max(MathF.Round(Width), MathF.Ceiling(_least.X)), DockRoom));

    private float DockRoom
    {
        get
        {
            float view = MathF.Floor(_max.X) - MathF.Ceiling(_min.X) - Taken(pane.OnRight), least = MathF.Ceiling(_least.X);
            return MathF.Min(MathF.Max(view - Facing, MathF.Min(view, least)), MathF.Max(MathF.Ceiling(_most), least));
        }
    }

    private float Facing =>
        _beyond is { Pane: { Stuck: true, Minimized: false } other } && other.OnRight != pane.OnRight
            ? (pane.Home == SidePane.Left ? MathF.Ceiling(_beyond._least.X) : _beyond.Docked) - ImGui.GetStyle().WindowBorderSize : 0f;

    private FloatingPane? Outer(bool right) =>
        _beyond is { Pane: { Stuck: true, Minimized: false } other } && other.OnRight == right && other.Home == other.Side ? _beyond : null;

    private float Taken(bool right) => Outer(right) is { } outer ? outer.Docked - ImGui.GetStyle().WindowBorderSize : 0f;

    private SidePane Pane => pane;

    public void Follow(Vector2 min, Vector2 max, Vector2 inside, float most = float.MaxValue)
    {
        float em = Em(1f);
        (_min, _max, _least, _most) = (min, max, inside + ImGui.GetStyle().WindowPadding * 2f + new Vector2(0f, ImGui.GetFrameHeight()), most);
        _window = ImGuiP.FindWindowByName(title);
        if (!pane.Float.Placed) pane.Float = First();
        if (_window.IsNull) return;
        var context = ImGui.GetCurrentContext();
        bool dragged = context.MovingWindow == _window;
        _keyed = context.NavWindowingTarget == _window && (_keyed || _window.Pos != _shownAt);
        bool moving = dragged || _keyed;
        Vector2 mouse = ImGui.GetIO().MousePos;
        if (dragged && !_moving) _grab = mouse;
        if (pane.Stuck && (_keyed || (dragged && Vector2.Distance(mouse, _grab) >= Em(2f))))
        {
            pane.Stuck = false;
            pane.Float = pane.Float.Moved(_window.Pos, pane.Float.In(min, max, em, _least).Size, min, max);
        }
        else if (!pane.Stuck && _window.Pos != _shownAt) pane.Float = pane.Float.Moved(_window.Pos, _window.SizeFull, min, max);
        if (!pane.Stuck && _moving && !moving && SideAt(_window.Pos, _window.SizeFull) is { } right) pane.Dock(right);
        _moving = moving;
    }

    private bool? SideAt(Vector2 at, Vector2 size)
    {
        bool left = at.X <= MathF.Ceiling(_min.X) + Taken(right: false) + Em(1f);
        bool right = at.X + size.X >= MathF.Floor(_max.X) - Taken(right: true) - Em(1f);
        return left && right ? ImGui.GetIO().MousePos.X * 2f >= _min.X + _max.X : left || right ? right : null;
    }

    public void Place(FloatingPane? beyond = null)
    {
        _beyond = beyond;
        if (pane.Minimized) return;
        var style = ImGui.GetStyle();
        if (pane.Stuck)
        {
            float taken = Taken(pane.OnRight), top = MathF.Ceiling(_min.Y);
            _size = new Vector2(Docked, MathF.Max(0f, MathF.Floor(_max.Y) - top));
            _at = new Vector2(pane.OnRight ? MathF.Floor(_max.X) - taken - _size.X : MathF.Ceiling(_min.X) + taken, top);
        }
        else (_at, _size) = pane.Float.In(_min, _max, Em(1f), _least);
        _fits = _size.X >= style.WindowMinSize.X && _size.Y >= LeastTall;
    }

    private static float LeastTall => MathF.Max(ImGui.GetStyle().WindowMinSize.Y, ImGui.GetFrameHeight() + MathF.Max(0f, ImGui.GetStyle().WindowRounding - 1f));

    private float Beside => _beyond is { Pane: { Stuck: true, Minimized: false } } other && other.Pane.OnRight == pane.OnRight ? other.Docked : 0f;

    private PanePlace First() => PanePlace.Freed(pane.OnRight, Beside, Width, _min, _max, Em(1f));

    public void PlaceHere(Vector2 inside, float most)
    {
        Vector2 min = ImGui.GetCursorScreenPos();
        Follow(min, min + ImGui.GetContentRegionAvail(), inside, most);
        Place();
        PlaceTab();
    }

    public bool Begin()
    {
        bool restored = _turned;
        _turned = false;
        if (!_fits) return false;
        if (pane.Minimized)
        {
            DrawTab();
            return false;
        }
        var outer = Outer(pane.OnRight);
        Vector2 pull = Pulled(_window);
        var (least, most) = !pane.Stuck ? PanePlace.Reach(_at, _size, _min, _max, _least, pull)
            : FacesMap(pull) ? (new Vector2(MathF.Min(MathF.Ceiling(_least.X), DockRoom), _size.Y), new Vector2(DockRoom, _size.Y))
            : outer != null ? (new Vector2(0f, _size.Y), new Vector2(float.MaxValue, _size.Y)) : (_size, _size);
        ImGui.SetNextWindowPos(_at);
        ImGui.SetNextWindowSize(_size);
        ImGui.SetNextWindowSizeConstraints(least, most);
        if (restored) ImGui.SetNextWindowFocus();
        PushEdges();
        PopEdges(ImGui.Begin(title, Flags));
        if (_window.IsNull) StayBehindFocus();
        if (restored) ImGuiP.NavInitWindow(ImGuiP.GetCurrentWindow(), true);
        DrawMenu();
        DrawMinimize();
        Vector2 at = ImGui.GetWindowPos(), size = ImGui.GetWindowSize(), pulled = Pulled(ImGuiP.GetCurrentWindow());
        if (pulled != Vector2.Zero && (at != _at || size != _size))
        {
            if (!pane.Stuck) pane.Float = pane.Float.Resized(at, size, _min, _max, Em(1f));
            else if (FacesMap(pulled)) pane.Width = size.X;
            else if (outer != null) outer.Pane.Width = outer.Docked - (size.X - _size.X);
        }
        _shownAt = at;
        BeginContent(0f, ImGuiWindowFlags.NoMove);
        return true;
    }

    private void BeginContent(float width, ImGuiWindowFlags flags = ImGuiWindowFlags.None)
    {
        float wide = MathF.Floor(Em(leastEms));
        bool narrow = (width > 0f ? width : ImGui.GetContentRegionAvail().X) < wide;
        if (narrow) flags |= ImGuiWindowFlags.HorizontalScrollbar;
        if (rows) BeginRowChild(content, flags, width);
        else ImGui.BeginChild(content, new Vector2(width, 0f), flags);
        if (narrow) KeepWide(wide);
    }

    private bool FacesMap(Vector2 pulled) => pulled.X == 0f || pulled.X > 0f != pane.OnRight || ImGui.GetCurrentContext().NavWindowingTarget == _window;

    private void DrawMenu()
    {
        if (!ImGui.BeginPopupContextItem("##pane_menu")) return;
        if (ImGui.MenuItem(pane.Minimized ? "Restore" : "Minimize")) Turn();
        ImGui.Separator();
        if (ImGui.MenuItem("Dock to the left", "", pane.Stuck && !pane.OnRight)) pane.Dock(right: false);
        if (ImGui.MenuItem("Dock to the right", "", pane.Stuck && pane.OnRight)) pane.Dock(right: true);
        if (ImGui.MenuItem("Undock", "", false, pane.Stuck)) (pane.Stuck, pane.Float) = (false, pane.Float with { Across = First().Across });
        ImGui.Separator();
        if (ImGui.MenuItem("Reset position", "", false, !pane.Stuck || pane.Side != pane.Home))
        {
            pane.Side = pane.Home;
            pane.Float = pane.Float with { Across = First().Across, Down = First().Down };
        }
        if (ImGui.MenuItem("Reset size"))
        {
            if (pane.Stuck) pane.Width = 0f;
            else pane.Float = pane.Float with { Width = First().Width, Height = First().Height };
        }
        ImGui.EndPopup();
    }

    public void End()
    {
        EndContent();
        ImGui.End();
    }

    private void EndContent()
    {
        if (rows) EndRowChild();
        else ImGui.EndChild();
    }

    public float FitColumn(float least, float most) => (_column = PaneSize.Of(pane.Width, least, most)).Shown;

    public ColumnScope Column(bool last)
    {
        if (pane.OnRight) Split();
        BeginContent(last ? 0f : _column.Shown);
        return new ColumnScope(this);
    }

    public readonly ref struct ColumnScope(FloatingPane of)
    {
        public void Dispose()
        {
            of.EndContent();
            if (!of.Pane.OnRight) of.Split();
        }
    }

    private void Split()
    {
        ImGui.SameLine();
        float moved = Splitter(_split, new Vector2(SplitterWidth, ImGui.GetContentRegionAvail().Y), sideBySide: true, wholeLine: true);
        if (moved != 0f) pane.Width = _column.Moved(pane.OnRight ? -moved : moved);
        ImGui.SameLine();
    }

    private static Vector2 Pulled(ImGuiWindowPtr window)
    {
        if (window.IsNull) return Vector2.Zero;
        if (ImGui.GetCurrentContext().NavWindowingTarget == window) return Vector2.One;
        uint active = ImGuiP.GetActiveID();
        if (active == 0) return Vector2.Zero;
        for (int corner = 0; corner < Corners.Length; corner++)
            if (active == ImGuiP.GetWindowResizeCornerID(window, corner)) return Corners[corner];
        foreach (var (side, pull) in Borders)
            if (active == ImGuiP.GetWindowResizeBorderID(window, side)) return pull;
        return Vector2.Zero;
    }
}
