using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CommandListView
{
    private int _addAt = -1, _addLast = -1;
    private bool _openAdd;
    private readonly ListFilter _addFilter = new();
    private readonly RowKeys _addKeys = new();
    private IReadOnlyList<(int Code, string Name, string Group)> _addable = [];

    private void AskAdd(int line)
    {
        if (Changed == null || _locked || _commands.Length == 0) return;
        (_addAt, _openAdd, _addFilter.Text) = (Math.Clamp(line, 0, _commands.Length - 1), true, "");
    }

    private void DrawAdd(Workspace work)
    {
        bool is2003 = work.Game?.Runtime.Commands2003 ?? false;
        if (_openAdd)
        {
            _openAdd = false;
            _addFilter.Refresh();
            _addable = CommandEdit.Addable(Battle, is2003);
            ImGui.OpenPopup("Add command");
        }
        if (!BeginDialog("Add command")) return;
        var all = _addable;
        float width = Em(24f);
        ImGui.SetNextItemWidth(width);
        FilterBox("##add_filter", "Filter by name", ref _addFilter.Text);
        bool entered = EnterPressed();
        _addFilter.Apply(all.Count, i => $"{all[i].Name} {all[i].Group}");
        var rows = _addFilter.Rows;
        int picked = entered && rows.Count > 0 ? rows[0] : -1;
        ImGui.BeginChild("##add_rows", new Vector2(width, ImGui.GetTextLineHeightWithSpacing() * 16f), ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        if (rows.Count == 0) ColoredText(Gray, "No command by that name.");
        _addKeys.Begin(rows.Count, row => all[rows[row]].Name, () => Math.Max(0, rows.FindIndex(i => all[i].Code == _addLast)));
        string group = "";
        for (int row = 0; row < rows.Count; row++)
        {
            int i = rows[row];
            if (all[i].Group != group && (group = all[i].Group).Length > 0) ImGui.SeparatorText(group);
            ImGui.PushStyleColor(ImGuiCol.Text, Color(CommandText.Kind(all[i].Code)));
            if (ImGui.Selectable(Id(all[i].Name, "##add", all[i].Code.ToString())) || EnterOnItem()) picked = i;
            ImGui.PopStyleColor();
            _addKeys.Row(row);
        }
        ImGui.EndChild();
        if (picked >= 0 && _addAt >= 0 && _addAt < _commands.Length && Changed != null && !_locked)
        {
            _addLast = all[picked].Code;
            var added = CommandEdit.NewCommand(_addLast, is2003);
            if (_mapId != 0 && CommandForms.Of(added[0].Code, added[0].Args, is2003) is { } form)
                foreach (var param in form.Params)
                    if (param.Kind == ParamKind.Place && param.Index < added[0].Args.Length) added[0].Args[param.Index] = _mapId;
            int at = CommandEdit.InsertPoint(_commands, _addAt);
            var list = CommandEdit.Insert(_commands, _addAt, added);
            if (HasEditor(added[0].Code, is2003, work.Game?.Runtime.Maniac ?? false, added[0].Args)) BeginEdit(work, at, list);
            else
            {
                (_picked, _takeKeys) = (at + added.Length, true);
                Changed(list);
            }
            ImGui.CloseCurrentPopup();
        }
        if (CancelButton()) _takeKeys = true;
        ImGui.EndPopup();
    }
}
