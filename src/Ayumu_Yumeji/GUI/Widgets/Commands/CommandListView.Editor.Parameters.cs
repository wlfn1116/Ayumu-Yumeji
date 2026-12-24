using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CommandListView
{
    private float _combo;
    private readonly Dictionary<int, string> _eventLabels = [];

    private List<string> Options()
    {
        int count = _leastChoices;
        for (int i = 0; i < _editChoices.Length; i++)
            if (_editChoices[i].Length > 0) count = Math.Max(count, i + 1);
        return [.. _editChoices.AsSpan(0, count)];
    }

    private bool DrawParam(Game game, Workspace work, CommandDef def, ParamDef param, ref int value, float width, bool alone, bool is2003)
    {
        int before = value;
        switch (param.Kind)
        {
            case ParamKind.Number:
                ImGui.SetNextItemWidth(width);
                if (NumberInput("##v", ref value, game.Runtime.Note(CommandRules.MeasureOf(_editCode, param, _editArgs), value)) && param.Bounded)
                    value = Math.Clamp(value, param.Min, param.Most);
                break;
            case ParamKind.Time:
                DrawTime(ref value);
                break;
            case ParamKind.Flag:
                bool on = param.Mask == 0 ? value != 0 : (value & param.Mask) != 0;
                if (ImGui.Checkbox(Id(param.Label, "##v"), ref on))
                    value = param.Mask == 0 ? (on ? 1 : 0) : on ? value | param.Mask : value & ~param.Mask;
                break;
            case ParamKind.Options:
                DrawOptions(param, ref value, alone, is2003);
                break;
            case ParamKind.Choice:
                DrawChoice(param, ref value, width, is2003);
                break;
            case ParamKind.Slider:
                DrawSlider(param, ref value, width);
                break;
            case ParamKind.Target or ParamKind.Event:
                DrawTarget(param.Kind == ParamKind.Target, ref value, width);
                break;
            case ParamKind.Place or ParamKind.Square:
                DrawPlace(game, work, def, param, ref value, width);
                break;
            case ParamKind.Tile:
                DrawTile(game, work, param, ref value);
                break;
            case ParamKind.Part:
                DrawPart(def, param, width);
                break;
            case ParamKind.Segment:
                DrawSegment(game, work, def, param, width, is2003);
                break;
            case ParamKind.TintSample:
                ColorSample.Tint(width, new(value, _editArgs[param.Index + 1], _editArgs[param.Index + 2], _editArgs[param.Index + 3]));
                break;
            case ParamKind.FlashSample:
                ColorSample.Flash(width, value, _editArgs[param.Index + 1], _editArgs[param.Index + 2], _editArgs[param.Index + 3]);
                break;
            default:
                DrawRecord(work, param, ref value, width);
                break;
        }
        return value != before;
    }

    private static void DrawTime(ref int value)
    {
        int minutes = value / 60, seconds = value % 60;
        ImGui.SetNextItemWidth(ShortNumberWidth);
        bool typed = ImGui.InputInt("##min", ref minutes, 0, 0);
        ImGui.SameLine(0, InnerGap);
        ImGui.TextUnformatted("min");
        ImGui.SameLine(0, InnerGap);
        ImGui.SetNextItemWidth(ShortNumberWidth);
        typed |= ImGui.InputInt("##sec", ref seconds, 0, 0);
        ImGui.SameLine(0, InnerGap);
        ImGui.TextUnformatted("sec");
        if (typed) value = PlayerLimits.Seconds(minutes, seconds);
    }

    private void DrawOptions(ParamDef param, ref int value, bool alone, bool is2003)
    {
        float rest = 0f;
        int shown = 0;
        foreach (int i in param.Listed)
        {
            if (!ChoiceShown(param, i, is2003)) continue;
            if (shown > 0) ImGui.SameLine(0, rest + Em(1.2f));
            if (ImGui.RadioButton(param.Choices[i], value == param.First + i)) value = param.First + i;
            rest = alone && shown < _radios.Count ? _radios[shown] - ImGui.GetItemRectSize().X : 0f;
            shown++;
        }
    }

    private void DrawChoice(ParamDef param, ref int value, float width, bool is2003)
    {
        int at = value - param.First;
        ImGui.SetNextItemWidth(width);
        if (!FittedCombo("##v", at >= 0 && at < param.Choices.Length ? param.Choices[at] : value.ToString())) return;
        foreach (int i in param.Listed)
            if (ChoiceShown(param, i, is2003) && ComboRow(param.Choices[i], i == at)) value = param.First + i;
        ImGui.EndCombo();
    }

    private static void DrawSlider(ParamDef param, ref int value, float width)
    {
        int shown = value / param.Scale;
        if (SliderBox("##v", ref shown, param.Min, param.Max, width)) value = Math.Clamp(shown, param.Min, param.Most) * param.Scale;
    }

    private static void DrawRecord(Workspace work, ParamDef param, ref int value, float width)
    {
        if (param.Kind == ParamKind.Terrain && value < 1) value = 1;
        if (CommandRules.NamesOf(param.Kind) is not { } table)
        {
            ImGui.SetNextItemWidth(NumberWidth);
            ImGui.InputInt("##v", ref value, 0, 0);
            return;
        }
        bool first = param.Zero.Length > 0 && param.ZeroIs != 0;
        int shown = first && value == param.ZeroIs ? 0 : value;
        if (NamePicker.Number("##v", ref shown, work.Records(table), width - NumberWidth - InnerGap, zero: param.Zero))
            value = first && shown == 0 ? param.ZeroIs : shown;
    }

    private void DrawPart(CommandDef def, ParamDef param, float width)
    {
        if (param.Reference >= 0) Pad(def, param.Reference + 1);
        ImGui.SetNextItemWidth(width);
        if (Input("##piece", ref _editPieces[param.Index]) && param.Reference >= 0) _editArgs[param.Reference] = TextPieces.Length(_editPieces[param.Index]);
    }

    private static readonly ParamDef StringChoice = new(0, "", ParamKind.StringVariable, [], []), VariableChoice = new(0, "", ParamKind.Variable, [], []);

    private static readonly ParamDef SwitchChoice = new(0, "", ParamKind.Switch, [], []), ResultNumber = new(0, "", ParamKind.Number, [], []);
    private static readonly ParamDef[] ResultPickers = [SwitchChoice, VariableChoice, VariableChoice, VariableChoice, StringChoice, VariableChoice];

    private void DrawSegment(Game game, Workspace work, CommandDef def, ParamDef param, float width, bool is2003)
    {
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X, combo = _combo;
        var (modes, texts) = TextPieces.Split(_editText);
        int part = param.Index, mode = modes[part];
        ImGui.SetNextItemWidth(combo);
        bool changed = false;
        if (Dropdown("##mode", ref mode, CommandForms.WordingNames))
        {
            modes[part] = mode;
            texts[part] = mode == 0 || param.Reference >= 0 ? "" : TextPieces.Reference(1);
            changed = true;
        }
        ImGui.SameLine(0, inner);
        float rest = width - combo - inner;
        if (mode == 0)
        {
            ImGui.SetNextItemWidth(rest);
            if (param.Folder.Length > 0) changed |= NamePicker.File("##text", ref texts[part], work, param.Folder, Words.None);
            else changed |= Input("##text", ref texts[part]);
        }
        else
        {
            Pad(def, param.Reference + 1);
            int id = param.Reference >= 0 ? _editArgs[param.Reference] : TextPieces.Referred(texts[part]) ?? 0;
            if (DrawParam(game, work, def, mode == 1 ? StringChoice : VariableChoice, ref id, rest, true, is2003))
            {
                if (param.Reference >= 0) _editArgs[param.Reference] = id;
                else texts[part] = TextPieces.Reference(id);
                changed = true;
            }
        }
        if (changed) _editText = TextPieces.Join(modes, texts);
    }

    private int OwnMap(Game game, Workspace work) =>
        _mapId != 0 ? _mapId : game.HasMap(work.Settings.MapId) ? work.Settings.MapId : game.Tree.StartMap;

    private void DrawPlace(Game game, Workspace work, CommandDef def, ParamDef param, ref int value, float width)
    {
        bool own = param.Kind == ParamKind.Square;
        int at = param.Index + (own ? 0 : 1), x = _editArgs[at], y = _editArgs[at + 1];
        bool mapOnly = _editCode == Cmd.TeleportTargets && _editArgs[0] != 0;
        var of = (own ? 0 : value, x, y, mapOnly, work.GameVersion);
        if (!_placeLines.TryGetValue(param.Index, out var kept) || kept.Of != of)
            _placeLines[param.Index] = kept = (of, own ? CommandText.Square(x, y) : mapOnly ? _text!.Node(value) : _text!.Place(value, x, y));
        uint field = ImGui.GetID("##place");
        if (AskField("##place", kept.Line, width))
        {
            string title = param.Label;
            for (int i = Array.IndexOf(def.Params, param); title.Length == 0 && i >= 0; i--) title = def.Params[i].Label;
            if (own) _places.Ask(field, title, OwnMap(game, work), x, y, tree: _mapId == 0);
            else _places.Ask(field, title, value, x, y, areas: _editCode is Cmd.TeleportTargets or Cmd.EscapeTarget);
        }
        if (!_places.Took(field, out int node, out int toX, out int toY)) return;
        if (!own) value = node;
        (_editArgs[at], _editArgs[at + 1]) = (toX, toY);
    }

    private Texture? Chipset(Game game, Workspace work)
    {
        if (_tilesetStale) (_tilesetStale, _tileset) = (false, TilesetFile(game, work));
        return work.Previews.Get(game, "ChipSet", _tileset, keyed: true);
    }

    private string TilesetFile(Game game, Workspace work)
    {
        int map = OwnMap(game, work), tileset = LcfIO.Readable(() => work.MapInMemory?.Invoke(map) ?? game.LoadMap(map))?.ChipsetId ?? 1;
        return game.Database.Chipsets.TryGetValue(tileset, out var found) ? found.File : "";
    }

    private static float TileSide => TileSet.Size * TilePicker.Zoom + 2f;

    private static float TileLift => MathF.Floor((TileSide - ImGui.GetFrameHeight()) * 0.5f);

    private void DrawTile(Game game, Workspace work, ParamDef param, ref int value)
    {
        if (Chipset(game, work) is not { } picture)
        {
            ImGui.SetNextItemWidth(NumberWidth);
            if (ImGui.InputInt("##v", ref value, 0, 0)) value = Math.Clamp(value, param.Min, param.Max);
            return;
        }
        bool upper = _editArgs[0] != 0;
        uint field = ImGui.GetID("##tile");
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() - TileLift);
        Vector2 at = GameArt.Box("##tile", new Vector2(TileSide));
        bool ask = DoubleClicked();
        var dl = ImGui.GetWindowDrawList();
        Sampling.Pixel(dl);
        TilePicker.Tile(dl, picture, upper, value, at + Vector2.One, TilePicker.Zoom);
        Sampling.Smooth(dl);
        ImGui.SameLine(0, InnerGap);
        ask |= ImGui.Button("Set...");
        if (ask) _tiles.Ask(field, _tileset, upper, value);
        if (_tiles.Took(field, out int picked)) value = picked;
    }

    private static readonly string[] Targets = ["Player", "Boat", "Ship", "Airship", "This event"];

    private static int RowOf(IReadOnlyList<(int Id, string Name)> events, int id)
    {
        for (int i = 0; i < events.Count; i++)
            if (events[i].Id == id) return i;
        return -1;
    }

    private string EventLabel(IReadOnlyList<(int Id, string Name)>? events, int id)
    {
        if (_eventLabels.TryGetValue(id, out string? label)) return label;
        string name = "";
        if (events != null)
            foreach (var (known, named) in events)
                if (known == id) name = named;
        return _eventLabels[id] = name.Length > 0 ? $"{id:0000}: {name}" : $"EV{id:0000}";
    }

    private void DrawTarget(bool vehicles, ref int value, float width)
    {
        var events = Events?.Invoke();
        float inner = InnerGap;
        int target = value - MapEvent.Player, first = vehicles ? 0 : 4;
        bool special = target >= 0 && target < Targets.Length, typed = events == null && !special;
        ImGui.SetNextItemWidth(typed ? width - NumberWidth - inner : width);
        if (events != null)
        {
            int targets = Targets.Length - first, at = RowOf(events, value), own = RowOf(events, Own);
            int current = special ? Math.Max(target - first, -1) : at < 0 ? -1 : targets + at;
            int picked = NamePicker.Pick("##v", special ? Targets[target] : EventLabel(events, value), targets + events.Count,
                                         i => i < targets ? Targets[first + i] : EventLabel(events, events[i - targets].Id), current,
                                         around: at < 0 && own >= 0 ? targets + own : -1);
            if (picked >= 0) value = picked < targets ? MapEvent.Player + first + picked : events[picked - targets].Id;
            return;
        }
        if (ImGui.BeginCombo("##v", special ? Targets[target] : "Event ID"))
        {
            for (int i = first; i < Targets.Length; i++)
                if (ComboRow(Targets[i], value == MapEvent.Player + i)) value = MapEvent.Player + i;
            if (ComboRow("Event ID", !special) && special) value = 1;
            ImGui.EndCombo();
        }
        if (!typed) return;
        ImGui.SameLine(0, inner);
        ImGui.SetNextItemWidth(NumberWidth);
        if (ImGui.InputInt("##event", ref value, 0, 0)) value = Math.Max(1, value);
    }
}
