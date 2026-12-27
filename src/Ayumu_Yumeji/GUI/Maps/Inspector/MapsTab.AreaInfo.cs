using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private int _areaFactsOf;
    private string _areaName = "", _boundsText = "";
    private (int Left, int Top, int Right, int Bottom) _boundsOf = (-1, 0, 0, 0);
    private readonly PlacePicker _boundsPicker = new();
    private const uint BoundsField = 2;

    private void DrawAreaInfo(Game game, Map map, MapInfo area)
    {
        TypeInto(ref _typedInto, (map.Id, area.Id, 0));
        ImGui.BeginChild("##area_info_scroll");
        var tree = game.Tree;
        if (_areaFactsOf != area.Id) (_areaFactsOf, _areaName) = (area.Id, area.Name);
        if (BeginFacts("##area_form"))
        {
            ImGui.BeginDisabled(Locked);
            FactName("Name", framed: true);
            ImGui.SetNextItemWidth(Fill);
            if (Input("##area_name", ref _areaName) && work.Stored(_areaName) is var name && name != area.Name)
            {
                tree.Rename(area.Id, name);
                TreeChanged();
            }
            if (!ImGui.IsItemActive()) _areaName = area.Name;

            FactName("Boundaries", framed: true);
            var (left, top, right, bottom) = area.Area;
            if (_boundsOf != area.Area) (_boundsOf, _boundsText) = (area.Area, PlacePicker.BoundsLine(left, top, right - 1, bottom - 1));
            if (AskField("##boundaries", _boundsText, Fill))
            {
                int first = Math.Clamp(left, 0, map.Width - 1), firstRow = Math.Clamp(top, 0, map.Height - 1);
                _boundsPicker.AskBounds(BoundsField, "Set boundaries", map.Id, first, firstRow,
                                        Math.Clamp(right - 1, first, map.Width - 1), Math.Clamp(bottom - 1, firstRow, map.Height - 1));
            }

            FactName("Enemy encounters", framed: true);
            DrawEncounters(game, area);
            ImGui.EndDisabled();
            EndFacts();
        }
        _boundsPicker.Draw(game, work);
        if (_boundsPicker.Took(BoundsField, out _, out _, out _) && !Locked)
        {
            var picked = _boundsPicker.Bounds;
            tree.SetArea(area.Id, picked.Left, picked.Top, picked.Right + 1, picked.Bottom + 1);
        }

        ImGui.Spacing();
        ImGui.BeginDisabled(Locked);
        if (Glyphs.Button("Delete area...", Glyph.Delete)) (_deleteNode, _openDelete) = (area.Id, true);
        ImGui.EndDisabled();
        ImGui.EndChild();
    }
}
