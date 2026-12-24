using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private void DrawAnimationCell(Bound animation, SortedDictionary<int, ChunkList> frames)
    {
        frames.TryGetValue(_animationFrame, out var frame);
        var cells = frame != null ? CellsShown(frame) : null;
        ChunkList? picked = cells != null && cells.TryGetValue(_animationCell, out var found) && GameArt.InUse(found) ? found : null;
        var cell = _form.On(AnimationCellDef, picked ?? AnimationNothing);
        bool was = _form.Touched;
        _form.Touched = false;
        DrawCellNumbers(cells);
        ImGui.BeginDisabled(picked == null || work.ReadOnly);
        ImGui.PushID(_animationFrame * 16 + _animationCell);
        DrawCellPlace(cell, deletes: picked != null);
        int move = DrawCellOrder();
        DrawCellColor(cell);
        ImGui.PopID();
        ImGui.EndDisabled();

        if (move != 0 && cells != null && MoveAnimationCell(cells, move)) _form.Touched = true;
        if (_form.Touched && picked != null && frame != null && cells != null) StoreAnimationCells(animation, frames, frame, cells);
        _form.Touched |= was;
    }

    private void DrawCellNumbers(SortedDictionary<int, ChunkList>? cells)
    {
        if (!PartLine("##cells", AnimationCells)) return;
        for (int place = 1; place <= AnimationCells; place++)
        {
            ImGui.TableNextColumn();
            bool used = cells != null && cells.TryGetValue(place, out var other) && GameArt.InUse(other);
            ImGui.BeginDisabled(!used);
            bool on = used && place == _animationCell;
            if (on ? Theme.PrimaryButton(AnimationNumbers[place], new Vector2(Fill, 0f)) : ImGui.Button(AnimationNumbers[place], new Vector2(Fill, 0f)))
                _animationCell = place;
            ImGui.EndDisabled();
        }
        EndPartLine();
    }

    private static void DrawCellPlace(Bound cell, bool deletes)
    {
        if (PartLine("##place", 3))
        {
            ImGui.TableNextColumn();
            PartName("Pattern");
            int pattern = cell.Int("cell_id") + 1;
            ImGui.SetNextItemWidth(Fill);
            if (ImGui.InputInt("##pattern", ref pattern, 0, 0)) cell.Set("cell_id", Math.Clamp(pattern, 1, 25) - 1);
            ImGui.TableNextColumn();
            PartName("X");
            cell.Number("x", -PlayerLimits.MostInt, PlayerLimits.MostInt, Fill);
            ImGui.TableNextColumn();
            PartName("Y");
            cell.Number("y", -PlayerLimits.MostInt, PlayerLimits.MostInt, Fill);
            EndPartLine();
        }
        if (PartLine("##size", 3))
        {
            ImGui.TableNextColumn();
            PartName("Zoom");
            UnitNumber(cell, "zoom", 0, PlayerLimits.MostInt, "%");
            ImGui.TableNextColumn();
            PartName("Transparency");
            UnitNumber(cell, "transparency", 0, 100, "%");
            ImGui.TableNextColumn();
            ImGui.Dummy(new Vector2(0f, ImGui.GetTextLineHeight()));
            if (ImGui.Button("Delete cell", new Vector2(Fill, 0f)) && deletes) cell.Set("valid", 0);
            EndPartLine();
        }
    }

    private int DrawCellOrder()
    {
        if (!PartLine("##order", 2)) return 0;
        int move = 0;
        ImGui.TableNextColumn();
        ImGui.BeginDisabled(_animationCell >= AnimationCells);
        if (ImGui.Button("Increase priority", new Vector2(Fill, 0f))) move = 1;
        Tip("Swaps the cell's number with the next one up. Cells with higher numbers are drawn in front.", disabled: true);
        ImGui.EndDisabled();
        ImGui.TableNextColumn();
        ImGui.BeginDisabled(_animationCell <= 1);
        if (ImGui.Button("Decrease priority", new Vector2(Fill, 0f))) move = -1;
        Tip("Swaps the cell's number with the next one down. Cells with lower numbers are drawn behind.", disabled: true);
        ImGui.EndDisabled();
        EndPartLine();
        return move;
    }

    private static void DrawCellColor(Bound cell)
    {
        if (!RecordForm.OpenRows("##color")) return;
        float second = LabelWidth("Green", "Saturation");
        AnimationPair(cell, ("Red", "tone_red"), ("Green", "tone_green"), second, 200, percent: true);
        AnimationPair(cell, ("Blue", "tone_blue"), ("Saturation", "tone_gray"), second, 200, percent: true);
        RecordForm.Row("Sample");
        ColorSample.Tint(ImGui.GetContentRegionAvail().X + BeforeUnit("%"), new(cell.Int("tone_red"), cell.Int("tone_green"), cell.Int("tone_blue"), cell.Int("tone_gray")));
        RecordForm.CloseRows();
    }

    private bool MoveAnimationCell(SortedDictionary<int, ChunkList> cells, int by)
    {
        int from = _animationCell, to = from + by;
        if (to < 1 || to > AnimationCells || !cells.TryGetValue(from, out var cell) || !GameArt.InUse(cell)) return false;
        if (!cells.TryGetValue(to, out var other))
        {
            other = [];
            other.SetInt(1, 0);
        }
        cells[from] = other;
        cells[to] = cell;
        _animationCell = to;
        return true;
    }
}
