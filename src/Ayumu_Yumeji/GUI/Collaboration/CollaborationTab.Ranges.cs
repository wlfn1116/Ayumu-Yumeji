using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CollaborationTab
{
    private List<NumberRange> _ranges = [], _rangesOf = [];
    private string _mine = "";
    private bool _renamesMine;

    private void ReadRanges() => (_ranges, _rangesOf, _mine, _outside) = ([.. work.Data.Ranges], work.Data.Ranges, work.Data.Collaborator, default);

    private void DrawRanges(Game game, float width)
    {
        if (!ReferenceEquals(_rangesOf, work.Data.Ranges)) ReadRanges();
        BeginCard("##number_ranges", width, "Number ranges");
        ImGui.BeginDisabled(work.Data.SharedLocked);
        string? mine = null;
        bool changed = DrawRangeRows(ref mine);
        if (Glyphs.Button("Add a range", Glyph.Add))
        {
            _ranges.Add(new NumberRange("", 0, 0, 0, 0));
            changed = true;
        }
        ImGui.EndDisabled();
        Tip("Sets aside switches and variables for each person, so their worlds don't use the same numbers.");
        for (int a = 0; a < _ranges.Count; a++)
            for (int b = a + 1; b < _ranges.Count; b++)
            {
                var (x, y) = (_ranges[a], _ranges[b]);
                DrawClash(x, y, "switch", (x.SwitchFrom, x.SwitchTo), (y.SwitchFrom, y.SwitchTo));
                DrawClash(x, y, "variable", (x.VariableFrom, x.VariableTo), (y.VariableFrom, y.VariableTo));
            }
        EndCard();
        if (changed || mine != null) SaveRanges(mine, changed);
    }

    private bool DrawRangeRows(ref string? mine)
    {
        if (_ranges.Count == 0 || !ImGui.BeginTable("##ranges", 5, Grid)) return false;
        float numbers = Math.Clamp(ImGui.GetContentRegionAvail().X * 0.25f, Em(8f), Em(11f));
        ControlColumn("Name", NumberWidth, stretch: true);
        ControlColumn("Switches", numbers);
        ControlColumn("Variables", numbers);
        ControlColumn("Yours", MathF.Max(ImGui.GetFrameHeight(), ImGui.CalcTextSize("Yours").X));
        ControlColumn("##remove", ImGui.GetFrameHeight());
        HeadersRow();
        bool changed = false;
        int gone = -1;
        for (int i = 0; i < _ranges.Count; i++)
        {
            var range = _ranges[i];
            ImGui.PushID(i);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            string name = range.Name;
            bool yours = _mine.Length > 0 && name == _mine;
            ImGui.SetNextItemWidth(-1f);
            bool renamed = InputHint("##name", "Name", ref name);
            if (ImGui.IsItemActivated()) _renamesMine = yours;
            if (renamed)
            {
                if (_renamesMine) mine = name;
                (range, changed) = (range with { Name = name }, true);
            }
            if (DeleteOnItem()) gone = i;
            if (NumbersBox("##switches", DbSections.Switches, range.SwitchFrom, range.SwitchTo) is var (switchFrom, switchTo))
                (range, changed) = (range with { SwitchFrom = switchFrom, SwitchTo = switchTo }, true);
            if (NumbersBox("##variables", DbSections.Variables, range.VariableFrom, range.VariableTo) is var (variableFrom, variableTo))
                (range, changed) = (range with { VariableFrom = variableFrom, VariableTo = variableTo }, true);
            _ranges[i] = range;
            ImGui.TableNextColumn();
            ImGui.BeginDisabled(range.Name.Length == 0);
            if (ImGui.RadioButton("##yours", yours)) mine = yours ? "" : range.Name;
            ImGui.EndDisabled();
            if (HelpHovered(disabled: true))
                WrappedTooltip($"New switches and variables you make come from this range, and your {Words.Delta} carries its name, so a merge keeps your numbers in it.");
            ImGui.TableNextColumn();
            if (Glyphs.Square("x##remove", Glyph.Delete, "Remove range", ImGui.GetFrameHeight())) gone = i;
            ImGui.PopID();
        }
        EndGrid();
        if (gone < 0) return changed;
        _ranges.RemoveAt(gone);
        return true;
    }

    private static (int From, int To)? NumbersBox(string id, DbSection section, int from, int to)
    {
        ImGui.TableNextColumn();
        ImGui.SetNextItemWidth(-1f);
        return TwoNumbers(id, ref from, ref to, 0, Math.Max(DbSections.Most(section), Math.Max(from, to))) ? (from, to) : null;
    }

    private static void DrawClash(NumberRange x, NumberRange y, string what, (int From, int To) here, (int From, int To) there)
    {
        if (x.Name.Length == 0 || y.Name.Length == 0 || here.From > there.To || there.From > here.To || here.To <= 0 || there.To <= 0) return;
        var (from, to) = (Math.Max(here.From, there.From), Math.Min(here.To, there.To));
        WrappedText(Yellow, $"{x.Name} and {y.Name} both use {(from == to ? $"{what} {from}" : $"{Words.Plural(what)} {from} to {to}")}.");
    }

    private void SaveRanges(string? mine, bool changed)
    {
        try
        {
            if (mine != null) work.Data.Collaborator = _mine = mine;
            if (changed) work.Data.SetRanges([.. _ranges]);
            _outside = default;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogWarning("Could not save the number ranges: " + ex.Message);
        }
    }

    private void DrawShared(Game game, float width)
    {
        BeginCard("##shared_project", width, "Share with others");
        var data = work.Data;
        bool shared = data.SharedAt != null;
        bool fromBase = shared && game.Delta is { } delta && !DeltaFolder.SameFolder(Path.GetDirectoryName(data.SharedAt)!, delta);
        ImGui.BeginDisabled(work.ReadOnly || fromBase);
        bool toggled = ImGui.Checkbox("Number ranges, debug rooms, map notes and what the game runs on", ref shared);
        ImGui.EndDisabled();
        if (HelpHovered(disabled: true))
            WrappedTooltip($"Saves them in {(game.Delta != null ? $"your {Words.Delta} folder" : "the game folder")}, so whoever gets it has them too. Otherwise only this computer has them.");
        if (data.SharedAt != null)
        {
            ImGui.PushTextWrapPos(0f);
            ColoredText(data.Shared == null ? Yellow : Gray,
                data.Shared == null ? $"Can't read {data.SharedAt}, so the ones on this computer are used." : $"Saved in {data.SharedAt}.");
            ImGui.PopTextWrapPos();
        }
        EndCard();
        if (!toggled) return;
        try
        {
            if (shared) data.Share();
            else data.Unshare(work.Settings.KeepDeleted);
            ReadRanges();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogWarning($"Could not change where the shared settings are saved: {ex.Message}");
        }
    }
}
