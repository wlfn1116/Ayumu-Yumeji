using System.Numerics;
using System.Runtime.CompilerServices;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static partial class UI
{
    public static float LabelCol => LabelWidth("Game folder", "Times slept", "Steps taken", "First clear", "Dream bank", "Phone shortcut");

    public static float SettingsLabelCol =>
        LabelWidth("Help text and popups", "Rounded corners", "Text encoding", "Debug areas");

    public static float FieldPad => HelpMarkerWidth;

    public static float FillBeforeMarker => FieldPad > 0f ? -FieldPad : Fill;

    public const float Fill = -1.17549435e-38f;

    public static Vector2 Snap(Vector2 at) => new(Whole(at.X), Whole(at.Y));
    public static float Whole(float at) => MathF.Ceiling(at - 0.5f);
    private static int Pixels(float width) => Math.Max(1, (int)MathF.Round(width));

    public static void AddOutline(this ImDrawListPtr dl, Vector2 min, Vector2 max, uint color, float width = 1f, float rounding = 0f)
    {
        (min, max) = (Snap(min), Snap(max));
        int w = Pixels(width);
        if (rounding > 0f)
        {
            for (int i = 0; i < w; i++) dl.AddRect(min + new Vector2(i), max - new Vector2(i), color, MathF.Max(0f, rounding - i));
            return;
        }
        if (max.X - min.X <= 2 * w || max.Y - min.Y <= 2 * w)
        {
            if (max.X > min.X && max.Y > min.Y) dl.AddRectFilled(min, max, color);
            return;
        }
        dl.AddRectFilled(min, new Vector2(max.X, min.Y + w), color);
        dl.AddRectFilled(new Vector2(min.X, max.Y - w), max, color);
        dl.AddRectFilled(new Vector2(min.X, min.Y + w), new Vector2(min.X + w, max.Y - w), color);
        dl.AddRectFilled(new Vector2(max.X - w, min.Y + w), new Vector2(max.X, max.Y - w), color);
    }

    public static ImGuiWindowPtr ChildWindow(uint id)
    {
        var children = ImGuiP.GetCurrentWindow().DC.ChildWindows;
        for (int i = 0; i < children.Size; i++)
            if (children[i].ChildId == id) return children[i];
        return default;
    }

    public static void AddPicked(this ImDrawListPtr dl, Vector2 min, Vector2 max)
    {
        dl.AddOutline(min - Vector2.One, max + Vector2.One, 0xC8000000);
        dl.AddOutline(min, max, ImGui.GetColorU32(Theme.Mark.OnCanvas), 2f);
    }

    public static void AddHLine(this ImDrawListPtr dl, float y, float x0, float x1, uint color, float width = 1f) =>
        dl.AddRectFilled(new Vector2(Whole(x0), Whole(y)), new Vector2(Whole(x1), Whole(y) + Pixels(width)), color);

    public static void AddVLine(this ImDrawListPtr dl, float x, float y0, float y1, uint color, float width = 1f) =>
        dl.AddRectFilled(new Vector2(Whole(x), Whole(y0)), new Vector2(Whole(x) + Pixels(width), Whole(y1)), color);

    public const float OptionGap = 24f;

    public static float ChoiceGap => Whole(Em(1.2f));

    public static float InnerGap => ImGui.GetStyle().ItemInnerSpacing.X;

    public static float Em(float sizes) => ImGui.GetFontSize() * sizes;

    public static float PixelZoom(float zoom) => MathF.Max(zoom, MathF.Floor(zoom * ImGui.GetStyle().FontScaleDpi));

    public static float PixelFit(Vector2 room, Vector2 pixels, float most)
    {
        float fit = MathF.Min(room.X / pixels.X, room.Y / pixels.Y);
        return fit < 1f ? fit : MathF.Min(MathF.Floor(fit), most);
    }

    public static void EndNote(string? note)
    {
        if (note == null) return;
        ImGui.PopStyleColor();
        Tip(note, disabled: true);
    }

    public static bool Tab(string label, string name, string? asked) =>
        ImGui.BeginTabItem(label, ref Unsafe.NullRef<bool>(), asked == name ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None);

    private const string TabGapId = "##tab_gap";

    public static bool BeginGappedTabBar(string id)
    {
        if (!ImGui.BeginTabBar(id)) return false;
        var bar = ImGuiP.GetCurrentTabBar();
        var gap = ImGuiP.TabBarFindTabByID(bar, ImGui.GetID(TabGapId));
        if (!gap.IsNull) gap.RequestedWidth = MathF.Max(0f, gap.RequestedWidth + WidthOf(bar) - bar.BarRectPrevWidth);
        return true;
    }

    public static void TabGap(params string[] labels)
    {
        var style = ImGui.GetStyle();
        float gap = WidthOf(ImGuiP.GetCurrentTabBar());
        foreach (string label in labels)
            gap -= MathF.Max(ImGuiP.TabItemCalcSize(label, false).X, style.TabMinWidthBase) + style.ItemInnerSpacing.X;
        if (gap < 1f) return;
        ImGui.PushItemFlag(ImGuiItemFlags.NoNav, true);
        ImGuiP.TabItemSpacing(TabGapId, ImGuiTabItemFlags.None, gap);
        ImGui.PopItemFlag();
    }

    private static float WidthOf(ImGuiTabBarPtr bar) => bar.BarRect.Max.X - bar.BarRect.Min.X;

    public static float TextWidth(string label) => ImGui.CalcTextSize(label, true).X;

    public static float LabelWidth(params ReadOnlySpan<string> labels)
    {
        float widest = 0f;
        foreach (string label in labels)
            widest = MathF.Max(widest, ImGui.CalcTextSize(label).X);
        return widest + ImGui.GetStyle().ItemSpacing.X;
    }

    public static void FieldRow(string label, float labelWidth)
    {
        FormLabel(label, labelWidth);
        ImGui.SetNextItemWidth(FillBeforeMarker);
    }

    public static void FormLabel(string text, float labelWidth)
    {
        float x0 = ImGui.GetCursorPosX();
        InlineLabel(text, 0);
        ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX() + ImGui.GetStyle().ItemSpacing.X, x0 + labelWidth));
    }

    public static float ButtonWidth(string label) => TextWidth(label) + ImGui.GetStyle().FramePadding.X * 2f;

    public static void BeginScrolling(string id, float least)
    {
        float wide = MathF.Floor(Em(least));
        bool narrow = ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ScrollbarSize < wide;
        ImGui.BeginChild(id, narrow ? ImGuiWindowFlags.HorizontalScrollbar : ImGuiWindowFlags.None);
        if (narrow) KeepWide(wide);
    }

    public static void KeepWide(float least)
    {
        var window = ImGuiP.GetCurrentWindow();
        float right = MathF.Max(window.ContentRegionRect.Max.X, window.ContentRegionRect.Min.X + least);
        window.ContentRegionRect.Max.X = right;
        window.WorkRect.Max.X = right;
    }

    public static void BeginRowChild(string id, ImGuiWindowFlags flags = ImGuiWindowFlags.None, float width = 0f, float height = 0f,
                                     ImGuiChildFlags child = ImGuiChildFlags.None)
    {
        var spacing = ImGui.GetStyle().ItemSpacing;
        float margin = MathF.Ceiling(spacing.X * 0.5f);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() - margin);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(margin, height > 0f ? MathF.Floor(spacing.Y * 0.5f) : 0f));
        ImGui.BeginChild(id, new Vector2(width > 0f ? width + margin : ImGui.GetContentRegionAvail().X + margin, height), child | ImGuiChildFlags.AlwaysUseWindowPadding, flags);
        ImGui.PopStyleVar();
    }

    public static void EndRowChild()
    {
        var parent = ImGuiP.GetCurrentWindow().ParentWindow;
        float edge = MathF.Max(parent.DC.CursorMaxPos.X, parent.WorkRect.Max.X);
        ImGui.EndChild();
        if ((parent.Flags & ImGuiWindowFlags.AlwaysAutoResize) == 0) parent.DC.CursorMaxPos.X = MathF.Min(parent.DC.CursorMaxPos.X, edge);
    }

    public static float Splitter(string id, Vector2 size, bool sideBySide, bool wholeLine)
    {
        ImGui.PushItemFlag(ImGuiItemFlags.NoTabStop, true);
        ImGui.InvisibleButton(id, size, ImGuiButtonFlags.EnableNav);
        ImGui.PopItemFlag();
        bool hovered = ImGui.IsItemHovered(), active = ImGui.IsItemActive();
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var context = ImGui.GetCurrentContext();
        float moved = 0f;
        if (active && context.ActiveIdSource == ImGuiInputSource.Mouse)
        {
            Vector2 away = ImGui.GetIO().MousePos - context.ActiveIdClickOffset - min;
            moved = MathF.Round(sideBySide ? away.X : away.Y);
        }
        if (ImGui.IsItemFocused())
        {
            var dir = context.NavMoveDir;
            if (dir == (sideBySide ? ImGuiDir.Left : ImGuiDir.Up) || dir == (sideBySide ? ImGuiDir.Right : ImGuiDir.Down))
            {
                float step = ImGui.GetTextLineHeightWithSpacing();
                moved = dir is ImGuiDir.Left or ImGuiDir.Up ? -step : step;
                ImGuiP.NavMoveRequestCancel();
            }
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.NoNavOverride) || active)
            ImGui.SetMouseCursor(sideBySide ? ImGuiMouseCursor.ResizeEw : ImGuiMouseCursor.ResizeNs);
        uint color = ImGui.GetColorU32(active || hovered ? ImGuiCol.SeparatorActive : ImGuiCol.Separator);
        if (sideBySide)
        {
            float x = (min.X + max.X) * 0.5f;
            if (wholeLine) x = MathF.Round(x);
            ImGui.GetWindowDrawList().AddVLine(x - 1f, min.Y, max.Y, color, 2f);
        }
        else
        {
            float y = (min.Y + max.Y) * 0.5f;
            if (wholeLine) y = MathF.Round(y);
            ImGui.GetWindowDrawList().AddHLine(y - 1f, min.X, max.X, color, 2f);
        }
        return moved;
    }

    public static bool BeginPanel(string name)
    {
        bool open = ImGui.Begin(name, ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings |
            ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.AlwaysAutoResize);
        ImGuiP.BringWindowToDisplayFront(ImGuiP.GetCurrentWindow());
        return open;
    }

    public static bool MenuItem(string label, string keys, bool selected = false, bool enabled = true) =>
        ImGui.MenuItem(label, Platform.Keys(keys), selected, enabled);

    private static readonly Dictionary<(string, string, string), string> Ids = [];

    public static void Canvas(string id, Vector2 size, bool keys = true) =>
        ImGui.InvisibleButton(id, size, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle |
                                        (keys ? ImGuiButtonFlags.EnableNav : ImGuiButtonFlags.None));

    private const string HidesTheRest = "##", SpaceWithoutWidth = "\u200B";

    internal static string AsLabel(string text)
    {
        string line = OneLine(text);
        return line.Contains(HidesTheRest, StringComparison.Ordinal) ? line.Replace("#", "#" + SpaceWithoutWidth, StringComparison.Ordinal) : line;
    }

    internal static string Id(string head, string id, string tail = "")
    {
        if (!Ids.TryGetValue((head, id, tail), out string? joined))
        {
            if (Ids.Count > 20000) Ids.Clear();
            Ids[(head, id, tail)] = joined = head + id + tail;
        }
        return joined;
    }
}
