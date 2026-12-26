using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class FloatingPane
{
    private readonly string _tab = title + "_tab";
    private bool _turned;

    public bool GivesKeys => _turned && pane.Minimized;

    private bool TabOnRight => pane.Stuck ? pane.OnRight : pane.Float.Across >= 0.5f;

    private (float Away, bool Moved) FromSide =>
        (pane.Stuck ? 0f : TabOnRight ? 1f - pane.Float.Across : pane.Float.Across, TabOnRight != (pane.Home == SidePane.Right));

    private void Turn() => (pane.Minimized, _turned) = (!pane.Minimized, true);

    public static void PlaceTabs(FloatingPane first, FloatingPane second)
    {
        if (first.FromSide.CompareTo(second.FromSide) > 0) (first, second) = (second, first);
        first.PlaceTab(second.Pane.Minimized ? null : second);
        second.PlaceTab(first);
    }

    private void PlaceTab(FloatingPane? beside = null)
    {
        if (!pane.Minimized) return;
        var style = ImGui.GetStyle();
        float left = MathF.Ceiling(_min.X), right = MathF.Floor(_max.X), top = MathF.Ceiling(_min.Y), gap = style.ItemInnerSpacing.X;
        _size = new Vector2(TextWidth(title) + style.FramePadding.X * 2f, ImGui.GetFrameHeight());
        float bottom = top + _size.Y;
        var (low, high) = beside?.Rect ?? default;
        float at = TabOnRight
            ? -PanePlace.Uncovered(-right - gap, gap, top, bottom, [(new(-high.X, low.Y), new(-low.X, high.Y))], _size.X) - _size.X
            : PanePlace.Uncovered(left - gap, gap, top, bottom, [(low, high)], _size.X);
        if (at < left || at + _size.X > right)
        {
            at = TabOnRight ? right - _size.X : left;
            beside?.StartBelow(bottom - style.WindowBorderSize);
        }
        _at = new Vector2(at, top);
        _fits = right - left >= _size.X && bottom <= _max.Y;
    }

    private void StartBelow(float top)
    {
        if (pane.Minimized || _at.Y >= top) return;
        (_at.Y, _size.Y) = (top, MathF.Min(_size.Y, MathF.Floor(_max.Y) - top));
        _fits &= _size.Y >= LeastTall;
    }

    private void DrawTab()
    {
        var style = ImGui.GetStyle();
        bool fresh = ImGuiP.FindWindowByName(_tab).IsNull;
        ImGui.SetNextWindowPos(_at);
        ImGui.SetNextWindowSize(_size);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, _size);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.Begin(_tab, Flags | ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBackground);
        ImGui.PopStyleVar(3);
        if (fresh) StayBehindFocus();
        if (ImGui.InvisibleButton("##restore", _size, ImGuiButtonFlags.EnableNav)) Turn();
        uint back = ImGui.GetColorU32(ImGui.IsItemHovered() || ImGui.IsItemActive() ? ImGuiCol.TabHovered : ImGuiCol.Tab);
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(_at, _at + _size, back, style.WindowRounding, ImDrawFlags.RoundCornersBottom);
        dl.AddRect(_at, _at + _size, ImGui.GetColorU32(ImGuiCol.Border), style.WindowRounding, ImDrawFlags.RoundCornersBottom);
        ImGuiP.RenderText(_at + style.FramePadding, title);
        DrawMenu();
        ImGui.End();
    }

    private void DrawMinimize()
    {
        var style = ImGui.GetStyle();
        float side = ImGui.GetFontSize(), from = ImGui.GetWindowWidth() - style.FramePadding.X - side;
        if (from < TextWidth(title) + style.FramePadding.X + style.ItemInnerSpacing.X) return;
        Vector2 at = ImGui.GetWindowPos() + new Vector2(from, style.FramePadding.Y);
        ImRect box = new(at, at + new Vector2(side));
        uint id = ImGui.GetID("##minimize");
        bool hovered = false, held = false;
        ImGui.PushClipRect(box.Min, box.Max, false);
        ImGuiP.ItemAdd(box, id, ImGuiItemFlags.NoNavDefaultFocus);
        if (ImGuiP.ButtonBehavior(box, id, ref hovered, ref held, (ImGuiButtonFlags)ImGuiButtonFlagsPrivate.NoNavFocus)) Turn();
        var dl = ImGui.GetWindowDrawList();
        if (hovered) dl.AddRectFilled(box.Min, box.Max, ImGui.GetColorU32(held ? ImGuiCol.ButtonActive : ImGuiCol.ButtonHovered));
        float rest = MathF.Floor(side * 0.5f - MathF.Round(side * 0.35f - 1f)), thick = MathF.Max(1f, MathF.Round(Em(0.07f)));
        dl.AddHLine(at.Y + MathF.Floor((side - thick) * 0.5f), at.X + rest, at.X + side - rest, ImGui.GetColorU32(ImGuiCol.Text), thick);
        ImGui.PopClipRect();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip)) WrappedTooltip("Minimize");
        if (MenuKeyOnItem()) ImGui.OpenPopup("##pane_menu");
    }

    // ImGui lists a new window first for Ctrl+Tab, even when it doesn't get the focus.
    private static void StayBehindFocus()
    {
        var focused = ImGui.GetCurrentContext().NavWindow;
        if (!focused.IsNull) ImGuiP.BringWindowToFocusFront(focused.RootWindow);
    }
}
