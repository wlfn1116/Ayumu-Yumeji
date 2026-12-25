using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CommandListView
{
    private void DrawChoices(float label, ref bool focus)
    {
        for (int i = 0; i < _editChoices.Length; i++)
        {
            FormLabel(Id("Choice ", (i + 1).ToString()), label);
            if (focus && i == 0)
            {
                ImGui.SetKeyboardFocusHere();
                focus = false;
            }
            ImGui.SetNextItemWidth(_field);
            Input(Id("##choice", i.ToString()), ref _editChoices[i]);
        }
        _editText = string.Join("/", Options());
    }

    private void DrawShopItems(Workspace work, float label)
    {
        var items = work.Records(DbSections.Items);
        float inner = InnerGap, remove = ButtonWidth("Remove") + inner;
        int gone = -1;
        for (int i = 4; i < _editArgs.Count; i++)
        {
            FormLabel(i == 4 ? "Available items" : "", label);
            ImGui.PushID(i);
            int item = _editArgs[i];
            if (NamePicker.Number("##item", ref item, items, _field - NumberWidth - inner - remove)) _editArgs[i] = item;
            if (RemovedRow()) gone = i;
        }
        FormLabel(_editArgs.Count == 4 ? "Available items" : "", label);
        if (ImGui.Button("Add")) _editArgs.Add(1);
        ImGui.SameLine(0, 0);
        ImGui.Dummy(new Vector2(MathF.Max(0f, _field - ButtonWidth("Add")), 0f));
        if (gone >= 0) _editArgs.RemoveAt(gone);
    }

    private void DrawRoute(Game game, Workspace work)
    {
        ImGui.Spacing();
        bool repeats = _editArgs[2] != 0, skips = _editArgs[3] != 0;
        if (_route.Draw("##route", _editRoute, game, work, ref repeats, ref skips))
        {
            (_editArgs[2], _editArgs[3]) = (repeats ? 1 : 0, skips ? 1 : 0);
            _editArgs.RemoveRange(4, _editArgs.Count - 4);
            _editArgs.AddRange(MoveRoute.ArgsFromSteps(_editRoute, game.Encoding));
        }
    }

    private void DrawParameters(float label, int from)
    {
        float inner = InnerGap;
        int across = Math.Max(1, (int)((_field + inner) / (NumberWidth + inner)));
        for (int i = from; i < _editArgs.Count; i++)
        {
            if ((i - from) % across == 0) FormLabel(i == from ? "Parameters" : "", label);
            else ImGui.SameLine(0, inner);
            int value = _editArgs[i];
            ImGui.SetNextItemWidth(NumberWidth);
            if (WholeNumber(Id("##number", i.ToString()), ref value)) _editArgs[i] = value;
        }
        FormLabel(_editArgs.Count == from ? "Parameters" : "", label);
        if (ImGui.Button("Add")) _editArgs.Add(0);
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(_editArgs.Count == from);
        if (ImGui.Button("Remove")) _editArgs.RemoveAt(_editArgs.Count - 1);
        ImGui.EndDisabled();
    }

    private static bool RemovedRow()
    {
        ImGui.SameLine(0, InnerGap);
        bool removed = ImGui.Button("Remove");
        ImGui.PopID();
        return removed;
    }

    private void MoveList(ParamDef? from, ParamDef? to)
    {
        if (from == to) return;
        if (from != null)
        {
            int count = from.Length(_editArgs);
            _otherwise.List = [.. _editArgs.GetRange(from.Index, count)];
            _editArgs.RemoveRange(from.Index, count);
            _editArgs[from.Counted] = _otherwise.Variable;
        }
        if (to != null)
        {
            _otherwise.Variable = _editArgs[to.Counted];
            _editArgs.InsertRange(to.Index, _otherwise.List);
            _editArgs[to.Counted] = _otherwise.List.Length;
        }
    }

    private void DrawEvents(ParamDef param, float label)
    {
        float inner = InnerGap, remove = ButtonWidth("Remove") + inner;
        int first = param.At(_editArgs), count = param.Length(_editArgs), gone = -1;
        for (int i = 0; i < count; i++)
        {
            FormLabel("", label);
            ImGui.PushID(i);
            int value = _editArgs[first + i];
            DrawTarget(false, ref value, _field - remove);
            _editArgs[first + i] = value;
            if (RemovedRow()) gone = first + i;
        }
        FormLabel("", label);
        if (ImGui.Button("Add"))
        {
            _editArgs.Insert(first + count, 1);
            _editArgs[param.Counted]++;
        }
        if (gone < 0) return;
        _editArgs.RemoveAt(gone);
        _editArgs[param.Counted]--;
    }

    private void DrawResults(Game game, Workspace work, CommandDef def, ParamDef param, float label, bool is2003)
    {
        float inner = InnerGap, remove = ButtonWidth("Remove") + inner, kind = ComboWidth(CommandForms.ResultNames);
        int first = param.At(_editArgs), count = param.Length(_editArgs) / 2, gone = -1;
        for (int i = 0; i < count; i++)
        {
            FormLabel(i == 0 ? param.Label : "", label);
            ImGui.PushID(i);
            int type = _editArgs[first + i * 2], id = _editArgs[first + i * 2 + 1];
            ImGui.SetNextItemWidth(kind);
            if (Dropdown("##type", ref type, CommandForms.ResultNames)) (_editArgs[first + i * 2], _editArgs[first + i * 2 + 1]) = (type, id = 1);
            ImGui.SameLine(0, inner);
            if (DrawParam(game, work, def, ResultPickers.ElementAtOrDefault(type) ?? ResultNumber, ref id, _field - kind - remove - inner, true, is2003))
                _editArgs[first + i * 2 + 1] = id;
            if (RemovedRow()) gone = first + i * 2;
        }
        FormLabel(count == 0 ? param.Label : "", label);
        if (ImGui.Button("Add"))
        {
            _editArgs.InsertRange(first + count * 2, [2, 1]);
            _editArgs[param.Counted]++;
        }
        if (gone < 0) return;
        _editArgs.RemoveRange(gone, 2);
        _editArgs[param.Counted]--;
    }
}
