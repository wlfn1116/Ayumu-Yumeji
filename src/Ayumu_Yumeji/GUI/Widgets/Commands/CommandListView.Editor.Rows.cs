using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CommandListView
{
    private void DrawRows(Game game, Workspace work, CommandDef def, float label, bool is2003, bool focus)
    {
        string? group = null;
        bool text = TextShown(def, is2003);
        foreach (var row in _rows)
        {
            if (text && row.First >= def.TextAfter)
            {
                DrawText(game, work, def, label, ref focus);
                (group, text) = (null, false);
            }
            if (Shown(def.Params[row.First], is2003)) DrawRow(game, work, def, row, label, is2003, ref group, ref focus);
        }
        if (text) DrawText(game, work, def, label, ref focus);
    }

    private void DrawRow(Game game, Workspace work, CommandDef def, Row row, float label, bool is2003, ref string? group, ref bool focus)
    {
        var (first, last, alone) = row;
        var lead = def.Params[first];
        foreach (var (param, _) in Placed(def, row, is2003)) Pad(def, param.At(_editArgs) + param.Length(_editArgs));
        if (DrawWhole(game, work, def, first, label, is2003)) return;
        DrawLead(lead, label, lifted: lead.Kind == ParamKind.Tile && Chipset(game, work) != null, ref group);

        var (taken, open) = Measure(def, row, is2003);
        float share = open > 0 ? MathF.Max(Em(8f), (_field - taken) / open) : 0f;
        float start = ImGui.GetCursorPosX();

        for (int k = first; k <= last; k++)
        {
            var param = def.Params[k];
            if (k > first)
            {
                if (!Shown(param, is2003)) continue;
                NextTo(param, start, is2003);
            }
            ImGui.PushID(HashCode.Combine(param.Index, param.Kind, param.Nibble, param.Shift));
            if (focus && TakesFocus(param.Kind))
            {
                ImGui.SetKeyboardFocusHere();
                focus = false;
            }
            int value = param.Read(_editArgs);
            float natural = Natural(param, alone, is2003);
            if (DrawParam(game, work, def, param, ref value, natural < 0f ? share : natural, alone, is2003)) Take(def, param, value, is2003);
            ImGui.PopID();
            if (param.After.Length > 0)
            {
                ImGui.SameLine(0, InnerGap);
                ImGui.TextUnformatted(param.After);
            }
        }
    }

    private bool DrawWhole(Game game, Workspace work, CommandDef def, int row, float label, bool is2003)
    {
        var lead = def.Params[row];
        switch (lead.Kind)
        {
            case ParamKind.Events:
                DrawEvents(lead, label);
                return true;
            case ParamKind.Results:
                DrawResults(game, work, def, lead, label, is2003);
                return true;
            case ParamKind.Rest:
                DrawParameters(label, lead.Index);
                return true;
            case ParamKind.Expression or ParamKind.ExpressionTail or ParamKind.ExpressionList:
                DrawExpression(lead, row, label);
                return true;
            default:
                return false;
        }
    }

    private static void DrawLead(ParamDef lead, float label, bool lifted, ref string? group)
    {
        if (lead.Kind == ParamKind.Flag)
        {
            FormLabel(lead.Group == group ? "" : lead.Group, label);
            group = lead.Group;
            return;
        }
        if (lead.Group.Length > 0 && lead.Group != group)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(lead.Group);
        }
        if (lifted) ImGui.SetCursorPosY(ImGui.GetCursorPosY() + TileLift);
        FormLabel(lead.Label, label);
        group = lead.Group.Length > 0 ? lead.Group : null;
    }

    private void NextTo(ParamDef param, float start, bool is2003)
    {
        float pad = param.Label.Length > 0 ? _joint - TextWidth(param.Label) : 0f, before = MathF.Floor(pad * 0.5f);
        ImGui.SameLine(0, InnerGap + before);
        if (param.Kind == ParamKind.Options && param.Label.Length == 0) ImGui.SetCursorPosX(MathF.Round(start + _field - Natural(param, false, is2003)));
        if (param.Label.Length > 0)
        {
            ImGui.TextUnformatted(param.Label);
            ImGui.SameLine(0, InnerGap + pad - before);
        }
    }

    private static bool TakesFocus(ParamKind kind) =>
        kind is not (ParamKind.Choice or ParamKind.Options or ParamKind.Flag or ParamKind.Target or ParamKind.Event or ParamKind.Slider or ParamKind.Place or
                     ParamKind.Square or ParamKind.Tile or ParamKind.TintSample or ParamKind.FlashSample or ParamKind.Segment);

    private void Take(CommandDef def, ParamDef param, int value, bool is2003)
    {
        int at = param.At(_editArgs), before = param.Read(_editArgs);
        var waiting = Array.FindAll(def.Params, other => !other.Used(_editArgs));
        var list = def.List(_editArgs);
        _editArgs[at] = param.Slot.Written(_editArgs[at], value);
        MoveList(list, def.List(_editArgs));
        for (int i = _started.Count - 1; i >= 0; i--)
            if (!_started[i].Param.Used(_editArgs))
            {
                PutBack(_started[i]);
                _started.RemoveAt(i);
            }
        foreach (var other in waiting.OrderBy(other => other.When.Length)) Start(def, other, is2003);
        if (param.Kind == ParamKind.Number) Follow(def, param.Index, before, value);
    }

    private void Start(CommandDef def, ParamDef param, bool is2003)
    {
        if (!param.Used(_editArgs)) return;
        int at = param.At(_editArgs);
        if (Shown(param, is2003)) Pad(def, at + param.Length(_editArgs));
        if (at >= _editArgs.Count) return;
        int was = _editArgs[at], held = param.Read(_editArgs);
        if (!_maniac && def.ManiacOnly(param, _editArgs) || param.Kind == ParamKind.Flag && param.Mask == 0 && held is not (0 or 1)) _editArgs[at] &= ~param.Bits;
        else if (param.Kind is ParamKind.Choice or ParamKind.Options)
        {
            if (Array.Exists(def.Params, other => other.Slot == param.Slot && Shown(other, is2003) && Offered(other, held - other.First, is2003))) return;
            int first = param.Listed.FirstOrDefault(choice => Offered(param, choice, is2003), -1);
            if (first >= 0) _editArgs[at] = param.Slot.Written(was, param.First + first);
        }
        else if (param.Kind is ParamKind.Number or ParamKind.Terrain && param.Absent != 0 && held == 0) _editArgs[at] = param.Absent;
        if (_editArgs[at] != was) _started.Add((param, was, _editArgs[at]));
    }

    private void PutBack((ParamDef Param, int Was, int Now) started)
    {
        int at = started.Param.At(_editArgs), bits = started.Param.Bits;
        if (at < _editArgs.Count && ((_editArgs[at] ^ started.Now) & bits) == 0) _editArgs[at] = _editArgs[at] & ~bits | started.Was & bits;
    }

    private void Follow(CommandDef def, int source, int before, int after)
    {
        foreach (int echo in def.Echoing(source))
        {
            if (echo >= _editArgs.Count) continue;
            int held = _editArgs[echo];
            if (held == before) _editArgs[echo] = after;
            else if ((held & 0xFF) == CommandDef.Echoed(before)) _editArgs[echo] = held & ~0xFF | after;
        }
    }

    private readonly record struct Row(int First, int Last, bool Alone);

    private float Layout(CommandDef? def, bool is2003, float wide)
    {
        _rows.Clear();
        _radios.Clear();
        _joint = 0f;
        if (def == null) return wide;
        float inner = InnerGap, frame = ImGui.GetFrameHeight(), least = 0f;
        for (int i = 0; i < def.Params.Length; i++)
        {
            if (!Shown(def.Params[i], is2003)) continue;
            int last = i;
            bool alone = true;
            while (last + 1 < def.Params.Length && def.Params[last + 1].SameRow)
            {
                var next = def.Params[++last];
                if (!Shown(next, is2003)) continue;
                alone = false;
                if (next.Label.Length > 0) _joint = MathF.Max(_joint, TextWidth(next.Label));
            }
            _rows.Add(new Row(i, last, alone));
            var lead = def.Params[i];
            if (lead.Kind == ParamKind.Options && alone)
            {
                int shown = 0;
                foreach (int c in lead.Listed)
                {
                    if (!ChoiceShown(lead, c, is2003)) continue;
                    float radio = frame + inner + TextWidth(lead.Choices[c]);
                    if (shown == _radios.Count) _radios.Add(radio);
                    else _radios[shown] = MathF.Max(_radios[shown], radio);
                    shown++;
                }
            }
            i = last;
        }
        _combo = 0f;
        foreach (var row in _rows)
            foreach (var (param, _) in Placed(def, row, is2003))
                if (param.Kind == ParamKind.Choice && !row.Alone) _combo = MathF.Max(_combo, ComboWidth(param.Choices));
                else if (param.Kind == ParamKind.Segment) _combo = MathF.Max(_combo, ComboWidth(CommandForms.WordingNames));
        foreach (var row in _rows)
        {
            var (taken, open) = Measure(def, row, is2003);
            least = MathF.Max(least, taken + open * Em(8f));
        }
        return MathF.Max(wide - Tail(def, is2003), least);
    }

    private IEnumerable<(ParamDef Param, bool First)> Placed(CommandDef def, Row row, bool is2003)
    {
        for (int k = row.First; k <= row.Last; k++)
            if (k == row.First || Shown(def.Params[k], is2003)) yield return (def.Params[k], k == row.First);
    }

    private (float Taken, int Open) Measure(CommandDef def, Row row, bool is2003)
    {
        float inner = InnerGap, taken = 0f;
        int open = 0;
        foreach (var (param, first) in Placed(def, row, is2003))
        {
            if (!first) taken += inner + (param.Label.Length > 0 ? _joint + inner : 0f);
            float natural = Natural(param, row.Alone, is2003);
            if (natural < 0f) open++;
            else taken += natural;
            if (param.After.Length > 0 && !InTail(param, is2003)) taken += inner + TextWidth(param.After);
        }
        return (taken, open);
    }

    private float Tail(CommandDef def, bool is2003)
    {
        float widest = def.TextUsed(_editArgs) && def.FolderFor(_editArgs) is "Music" or "Sound" ? ImGui.GetFrameHeight() : 0f;
        foreach (var param in def.Params)
            if (InTail(param, is2003) && Shown(param, is2003)) widest = MathF.Max(widest, TextWidth(param.After));
        return widest > 0f ? InnerGap + widest : 0f;
    }

    private bool InTail(ParamDef param, bool is2003) => param.After.Length > 0 && Natural(param, false, is2003) < 0f;

    private float Natural(ParamDef param, bool alone, bool is2003)
    {
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X, frame = ImGui.GetFrameHeight();
        switch (param.Kind)
        {
            case ParamKind.Number:
                return NumberWidth;
            case ParamKind.Time:
                return ShortNumberWidth * 2f + TextWidth("min") + TextWidth("sec") + inner * 3f;
            case ParamKind.Flag:
                return frame + inner + TextWidth(param.Label);
            case ParamKind.Options:
            {
                float width = 0f, rest = 0f;
                int shown = 0;
                foreach (int i in param.Listed)
                {
                    if (!ChoiceShown(param, i, is2003)) continue;
                    float radio = frame + inner + TextWidth(param.Choices[i]);
                    width += (shown > 0 ? rest + ChoiceGap : 0f) + radio;
                    rest = alone && shown < _radios.Count ? _radios[shown] - radio : 0f;
                    shown++;
                }
                return width;
            }
            case ParamKind.Choice when !alone:
                return MathF.Max(ComboWidth(param.Choices), _combo);
            default:
                return -1f;
        }
    }
}
