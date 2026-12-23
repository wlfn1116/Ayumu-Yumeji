using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private (int Node, int Line) _encounterPicked = (0, -1);

    private static EncounterClip? CopiedEncounter => Clips.Held(EncounterClip.Kind, EncounterClip.Of);

    private void CopyEncounter(int troop)
    {
        if (work.Game is { } game) Clips.Put(EncounterClip.Copy(game, troop));
    }

    private void CutEncounter(IReadOnlyList<int> met, int line, out List<int> to)
    {
        CopyEncounter(met[line]);
        to = [.. met];
        to.RemoveAt(line);
    }

    private List<int>? PastedEncounter(IReadOnlyList<int> met, int line)
    {
        if (work.Game is not { } game || CopiedEncounter is not { } clip) return null;
        var lacks = new List<string>();
        List<int> to = [.. met];
        to.Insert(line, clip.For(game, lacks));
        work.LogPasted("encounter", [], lacks);
        return to;
    }

    private void DrawEncounters(Game game, MapInfo info)
    {
        var troops = work.Records(DbSections.Troops);
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X, cross = ImGui.GetFrameHeight();
        var met = info.Encounters;
        List<int>? to = null;
        for (int i = 0; i < met.Count; i++)
        {
            int troop = met[i];
            ImGui.PushID(i);
            ImGui.SetNextItemWidth(-(cross + inner));
            if (NamePicker.Record("##troop", ref troop, troops))
            {
                to = [.. met];
                to[i] = troop;
            }
            Vector2 lineMin = ImGui.GetItemRectMin(), lineMax = ImGui.GetItemRectMax();
            if (ImGui.IsItemClicked(ImGuiMouseButton.Left) || ImGui.IsItemClicked(ImGuiMouseButton.Right) || ImGui.IsItemFocused()) _encounterPicked = (info.Id, i);
            if (_encounterPicked == (info.Id, i))
                ImGui.GetWindowDrawList().AddOutline(lineMin, lineMax, ImGui.GetColorU32(Theme.AccentActive), 2f, style.FrameRounding);
            bool delete = DeleteOnItem();
            if (ImGui.BeginPopupContextItem("##encounter_menu"))
            {
                if (MenuItem("Cut", "Ctrl+X")) CutEncounter(met, i, out to);
                if (MenuItem("Copy", "Ctrl+C")) CopyEncounter(troop);
                if (MenuItem("Paste", "Ctrl+V", false, CopiedEncounter != null)) to = PastedEncounter(met, i);
                ImGui.EndPopup();
            }
            ImGui.SameLine(0, inner);
            if (GlyphButton("×##delete", cross) || (delete && to == null))
            {
                to = [.. met];
                to.RemoveAt(i);
            }
            if (HelpHovered()) ImGui.SetTooltip("Delete");
            ImGui.PopID();
        }
        ImGui.BeginDisabled(troops.Count == 0);
        if (Glyphs.Button("Add troop...", Glyph.Add)) ImGui.OpenPopup("##add_troop");
        ImGui.EndDisabled();
        Tip("Each line is equally likely, so a troop listed twice is met twice as often.", disabled: true);
        if (ImGui.BeginPopupContextItem("##encounter_end_menu"))
        {
            _encounterPicked = (info.Id, -1);
            if (MenuItem("Paste", "Ctrl+V", false, CopiedEncounter != null)) to = PastedEncounter(met, met.Count);
            ImGui.EndPopup();
        }
        var io = ImGui.GetIO();
        if (to == null && _encounterPicked.Node == info.Id && io.KeyCtrl && ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows) && !io.WantTextInput &&
            !AnyPopup)
        {
            int line = _encounterPicked.Line;
            bool onLine = line >= 0 && line < met.Count;
            if (onLine && ImGui.IsKeyPressed(ImGuiKey.X, false)) CutEncounter(met, line, out to);
            else if (onLine && ImGui.IsKeyPressed(ImGuiKey.C, false)) CopyEncounter(met[line]);
            else if (ImGui.IsKeyPressed(ImGuiKey.V, false) && CopiedEncounter != null) to = PastedEncounter(met, onLine ? line : met.Count);
        }
        if (ImGui.BeginPopup("##add_troop"))
        {
            int picked = NamePicker.Inside(troops);
            if (picked > 0) to = [.. met, picked];
            ImGui.EndPopup();
        }
        if (to != null && !Locked) game.Tree.SetEncounters(info.Id, to);
    }
}
