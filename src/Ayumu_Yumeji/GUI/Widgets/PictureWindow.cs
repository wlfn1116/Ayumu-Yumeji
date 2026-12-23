using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal sealed class PictureWindow(string name)
{
    private bool _asked, _open;

    public bool IsOpen => _asked || _open;

    public void Open() => _asked = true;

    public bool Begin(string title, bool shows, Vector2 first, Vector2 least, Workspace work)
    {
        string popup = Id("###", name);
        bool opening = _asked;
        if (opening)
        {
            ImGui.OpenPopup(popup);
            (_asked, _open) = (false, true);
        }
        if (!BeginResizable(Id(title, popup), name, first, least, work.Settings.DialogSizes, ref _open)) return false;
        bool outside = !opening && ImGui.GetMouseClickedCount(ImGuiMouseButton.Left) == 1 && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId) &&
                       !ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows) && !ImGui.IsAnyItemActive();
        if (shows && !EscapePressed() && !outside) return true;
        _open = false;
        ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
        return false;
    }

    public static void Picture(string id, Vector2 min, Vector2 max, Vector2 pixels, Action<ImDrawListPtr> draw, bool only, Logger log)
    {
        ImGui.PushID(id);
        uint item = ImGui.GetID("##picture");
        ImRect rect = new(min, max);
        ImGuiP.ItemAdd(rect, item);
        ImGuiP.RenderNavCursor(rect, item);
        bool copy = (ImGui.IsItemHovered() || only && ImGui.IsWindowFocused()) && ImGui.GetIO().KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.C, false);
        bool clicked = MouseOver() && ImGui.IsMouseReleased(ImGuiMouseButton.Right) && ImGui.GetMouseDragDelta(ImGuiMouseButton.Right, 3f) == Vector2.Zero;
        if (clicked || MenuKeyOnItem()) ImGui.OpenPopup("##picture_menu");
        if (ImGui.BeginPopup("##picture_menu"))
        {
            copy |= MenuItem("Copy picture", "Ctrl+C");
            ImGui.EndPopup();
        }
        ImGui.PopID();
        if (copy) ScreenGrab.Draw(pixels, draw, (drawn, width, height) =>
        {
            if (width == 0 || !Clips.PutPicture(drawn, width, height)) log.LogError("Could not copy the picture.");
        });
    }

    public static float StepsWidth => Glyphs.Width("Previous", Glyph.Back, name: false) + ImGui.GetStyle().ItemSpacing.X + Glyphs.Width("Next", Glyph.Forward, name: false);

    public static int Steps(bool back, bool next)
    {
        int step = 0;
        if (ImGui.IsWindowFocused(InDialog))
        {
            uint keys = ImGui.GetID("##picture_keys");
            ImGuiP.SetKeyOwner(ImGuiKey.LeftArrow, keys);
            ImGuiP.SetKeyOwner(ImGuiKey.RightArrow, keys);
            if (!ImGui.GetIO().KeyCtrl) step = GridCursor.Arrows().X;
        }
        ImGui.BeginDisabled(!back);
        if (Glyphs.Button("Previous", Glyph.Back, name: false)) step = -1;
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(!next);
        if (Glyphs.Button("Next", Glyph.Forward, name: false)) step = 1;
        ImGui.EndDisabled();
        return step < 0 && back || step > 0 && next ? step : 0;
    }
}
