using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class ExperienceEditor
{
    private const int Columns = 5;
    private static readonly string[] LevelNames = [.. Enumerable.Range(0, 100).Select(level => "Lv" + level)];

    private int _start, _extra, _correction;
    private uint _for;
    private bool _open, _is2003, _next;
    private readonly string[] _shown = new string[LevelNames.Length];
    private (int Start, int Extra, int Correction, bool Is2003, bool Next)? _shownFor;

    public void Ask(uint record, int start, int extra, int correction, bool is2003) =>
        (_for, _open, _start, _extra, _correction, _is2003) = (record, true, start, extra, correction, is2003);

    public (int Start, int Extra, int Correction)? Draw(uint record, bool locked = false)
    {
        if (_for != record) return null;
        OpenAsked("Experience curve", ref _open);
        if (!BeginDialog("Experience curve")) return null;
        var style = ImGui.GetStyle();
        float width = (TextWidth("Lv00") + Em(1f) + TextWidth("0000000") + style.CellPadding.X * 2f) * Columns;
        float label = LabelWidth("Base value", "Extra value", "Acceleration");
        int least = _is2003 ? 0 : 10, most = _is2003 ? 9999 : 50;
        ImGui.BeginDisabled(locked);
        Number("Base value", "##start", ref _start, least, most, label, width);
        Number("Extra value", "##extra", ref _extra, least, most, label, width);
        Number("Acceleration", "##correction", ref _correction, 0, _is2003 ? 9999 : 40, label, width);
        ImGui.EndDisabled();

        if (ImGui.BeginTabBar("##experience"))
        {
            if (ImGui.BeginTabItem("Total experience"))
            {
                _next = false;
                ImGui.EndTabItem();
            }
            if (ImGui.BeginTabItem("Next level"))
            {
                _next = true;
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
        }
        int levels = Experience.Levels(_is2003), lines = (levels + Columns - 1) / Columns;
        MakeList(levels);
        if (ImGui.BeginTable("##levels", Columns, ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.SizingStretchSame,
                             new Vector2(width, 0f)))
        {
            for (int line = 0; line < lines; line++)
            {
                ImGui.TableNextRow();
                for (int column = 0; column < Columns; column++)
                {
                    ImGui.TableNextColumn();
                    int level = column * lines + line + 1;
                    if (level > levels) continue;
                    ColoredText(Gray, LevelNames[level]);
                    ImGui.SameLine(0, 0);
                    ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(_shown[level]).X);
                    ImGui.TextUnformatted(_shown[level]);
                }
            }
            EndGrid();
        }

        ImGui.Spacing();
        (int, int, int)? result = null;
        ImGui.BeginDisabled(locked);
        bool accepted = Theme.PrimaryButton("OK", DialogButton);
        ImGui.EndDisabled();
        if (accepted || !locked && EnterInBox())
        {
            result = (_start, _extra, _correction);
            _for = 0;
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (CancelButton()) _for = 0;
        ImGui.EndPopup();
        return result;
    }

    private static void Number(string text, string id, ref int value, int least, int most, float label, float width)
    {
        FormLabel(text, label);
        if (SliderBox(id, ref value, least, most, width - label)) value = Math.Clamp(value, 0, PlayerLimits.MostInt);
    }

    private void MakeList(int levels)
    {
        var made = (_start, _extra, _correction, _is2003, _next);
        if (_shownFor == made) return;
        _shownFor = made;
        int total = 0;
        for (int level = 1; level <= levels; level++)
        {
            int after = level < levels ? Experience.Total(level + 1, _start, _extra, _correction, _is2003) : total;
            _shown[level] = !_next ? total.ToString() : level < levels ? (after - total).ToString() : "-----";
            total = after;
        }
    }
}
