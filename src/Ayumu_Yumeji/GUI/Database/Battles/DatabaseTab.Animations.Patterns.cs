using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private void DrawPatterns(Bound animation, SortedDictionary<int, ChunkList> frames, Texture? sheet, float side, float strip)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.One);
        bool open = ImGui.BeginChild("##patterns", new Vector2(0f, strip), ImGuiChildFlags.Borders, ImGuiWindowFlags.HorizontalScrollbar);
        ImGui.PopStyleVar();
        if (open && sheet != null) DrawPatternStrip(animation, frames, sheet, side);
        ImGui.EndChild();
    }

    private void DrawPatternStrip(Bound animation, SortedDictionary<int, ChunkList> frames, Texture sheet, float side)
    {
        int count = 5 * Math.Max(1, (int)(sheet.Height / side));
        Vector2 origin = ImGui.GetCursorScreenPos(), whole = new(sheet.Width, sheet.Height);
        ImGui.InvisibleButton("##strip", new Vector2(count * side, side), ImGuiButtonFlags.EnableNav);
        bool over = MouseOver(), clicked = MouseActivated(), onStrip = _patternCursor.Update(count, 1);
        var io = ImGui.GetIO();
        if (ImGui.IsWindowHovered() && io.MouseWheel != 0f) ImGui.SetScrollX(ImGui.GetScrollX() - io.MouseWheel * side);
        var dl = ImGui.GetWindowDrawList();
        float left = ImGui.GetScrollX(), right = left + ImGui.GetWindowWidth();
        dl.AddRectFilled(origin, origin + new Vector2(count * side, side), 0xFF000000);
        for (int pattern = 0; pattern < count; pattern++)
        {
            if ((pattern + 1) * side < left || pattern * side > right) continue;
            Vector2 min = origin + new Vector2(pattern * side, 0f), from = new(pattern % 5 * side, pattern / 5 * side);
            dl.AddImage(sheet.Ref, min, min + new Vector2(side), from / whole, (from + new Vector2(side)) / whole);
            if (pattern > 0) dl.AddVLine(min.X, min.Y, min.Y + side, GameArt.Edge);
        }
        int under = Math.Clamp((int)((io.MousePos.X - origin.X) / side), 0, count - 1);
        if (!AnimationPlays)
        {
            if (over && !onStrip)
            {
                Vector2 min = origin + new Vector2(under * side, 0f);
                dl.AddOutline(min, min + new Vector2(side), ImGui.GetColorU32(Theme.Mark.OnCanvas));
            }
            if (clicked) AddAnimationCell(animation, frames, under);
            if (_patternCursor.Space || _patternCursor.Enter) AddAnimationCell(animation, frames, _patternCursor.X);
        }
        if (onStrip) _patternCursor.Mark(dl, origin, new Vector2(side), inside: true);
        else if (over) _patternCursor.Place(under, 0);
    }

    private void AddAnimationCell(Bound animation, SortedDictionary<int, ChunkList> frames, int pattern)
    {
        if (work.ReadOnly) return;
        if (!frames.TryGetValue(_animationFrame, out var frame))
        {
            frames[_animationFrame] = frame = [];
            _animationLast = Math.Max(_animationLast, _animationFrame);
        }
        var cells = CellsOf(frame);
        for (int place = 1; place <= AnimationCells; place++)
        {
            if (cells.TryGetValue(place, out var taken) && GameArt.InUse(taken)) continue;
            ChunkList cell = [];
            if (pattern != 0) cell.SetInt(2, pattern);
            cells[place] = cell;
            _animationCell = place;
            StoreAnimationCells(animation, frames, frame, cells);
            return;
        }
    }
}
