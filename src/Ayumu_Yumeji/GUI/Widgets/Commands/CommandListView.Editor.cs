using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CommandListView
{
    private EventCommand[] _editList = [];
    private int _editHead = -1, _editCode, _editOriginal;
    private string _editText = "";
    private readonly List<int> _editArgs = [];
    private bool _openEdit;
    private int _editNext = -1;
    private (string Text, int[] Args) _stored;
    private (string Text, int[] Args)? _opened;
    private List<MoveStep> _editRoute = [];
    private readonly RouteEditor _route = new();
    private readonly string[] _editChoices = ["", "", "", ""];
    private int _leastChoices;
    private bool _editAdded;
    private readonly string[] _editPieces = new string[TextPieces.Segments];
    private bool _maniac;

    public bool Battle;

    public Func<IReadOnlyList<(int Id, string Name)>>? Events;

    public int Own;

    private readonly GraphicPicker _graphics = new();
    private readonly PlacePicker _places = new();
    private readonly TilePicker _tiles = new();
    private float _field, _joint;
    private readonly List<Row> _rows = [];
    private readonly List<float> _radios = [];
    private int _mapId;
    private string _tileset = "";
    private bool _tilesetStale;
    private readonly Dictionary<int, ((int Node, int X, int Y, bool MapOnly, int Version) Of, string Line)> _placeLines = [];

    private CommandDef? Form(int code, bool is2003) => CommandForms.Of(code, _editArgs, is2003);

    private static bool HasEditor(int code, bool is2003, bool maniac, IReadOnlyList<int> args) =>
        !CommandEdit.Known(code) ||
        CommandForms.Of(code, args, is2003) is { } def && (def.HasText || Array.Exists(def.Params, param => !param.Maniac || maniac || param.ManiacHeld(args)));

    private void BeginEdit(Workspace work, int line, EventCommand[]? adding = null)
    {
        var list = adding ?? _commands;
        if (work.Game is not { } game || !CommandEdit.Movable(list, line)) return;
        bool is2003 = game.Runtime.Commands2003;
        int head = CommandEdit.Head(list, line);
        Choose(head);
        var c = list[head];
        if (!HasEditor(c.Code, is2003, game.Runtime.Maniac, c.Args)) return;
        (_editList, _editHead, _editAdded) = (list, head, adding != null);
        _editCode = c.Code;
        _editText = CommandEdit.Text(list, head, game.Encoding);
        _editArgs.Clear();
        _editArgs.AddRange(c.Args);
        if (c.Code is Cmd.Branch or Cmd.BattleBranch && CommandEdit.HasElse(list, head) is var other && other != (c.Arg(5) != 0))
        {
            while (_editArgs.Count < 6) _editArgs.Add(0);
            _editArgs[5] = other ? 1 : 0;
        }
        (_stored, _opened) = ((_editText, [.. _editArgs]), null);
        // RPG Maker 2000 before 1.50 stores one value for all four direction keys.
        if (c.Code == Cmd.KeyInput && !is2003 && _editArgs.Count is > 2 and < 10)
        {
            int directions = _editArgs[2];
            while (_editArgs.Count < 6) _editArgs.Add(0);
            while (_editArgs.Count < 10) _editArgs.Add(directions);
        }
        var form = Form(c.Code, is2003);
        TakeExpressions(form, is2003);
        _editOriginal = _editArgs.Count;
        Array.Fill(_editPieces, "");
        if (form is { HasPieces: true })
        {
            string[] held = form.PieceTexts(_editText, _editArgs);
            int at = 0;
            foreach (var piece in form.Pieces(_editArgs)) _editPieces[piece.Index] = held[at++];
        }
        if (c.Code == Cmd.ShowChoice)
        {
            var held = CommandEdit.ChoiceOptions(list, head, game.Encoding);
            for (int i = 0; i < _editChoices.Length; i++) _editChoices[i] = held.ElementAtOrDefault(i) ?? "";
            _leastChoices = held is [.., ""] ? Math.Min(held.Count, _editChoices.Length) : 1;
            _editText = string.Join("/", Options());
        }
        if (c.Code == Cmd.MoveEvent)
        {
            _editRoute = MoveRoute.StepsFromArgs(c.Args, game.Encoding);
            _route.Reset();
        }
        _eventLabels.Clear();
        _placeLines.Clear();
        _tilesetStale = true;
        _openEdit = true;
    }

    private void Pad(CommandDef def, int count)
    {
        while (_editArgs.Count < count) _editArgs.Add(def.Absent(_editArgs, _editArgs.Count));
    }

    private (string Text, int[] Args) Edited(CommandDef? def)
    {
        var made = Assembled(def);
        return _opened is { } opened && made.Text == opened.Text && made.Args.AsSpan().SequenceEqual(opened.Args) ? _stored : made;
    }

    private (string Text, int[] Args) Assembled(CommandDef? def)
    {
        if (def == null) return (_editText, [.. _editArgs]);
        string text = def.HasPieces ? string.Concat(def.Pieces(_editArgs).Select(piece => _editPieces[piece.Index]))
            : def.TextWhen.Length > 0 && !def.TextUsed(_editArgs) ? "" : _editText;
        var args = _editArgs.GetRange(0, def.Kept(_editArgs, _editOriginal));
        AddExpressions(def, args);
        // Older engines read one value for all four direction keys. Set it if any of them is allowed.
        if (_editCode == Cmd.KeyInput && def == CommandForms.Of(Cmd.KeyInput) && args.Count >= 10) args[2] = args.GetRange(6, 4).Exists(key => key != 0) ? 1 : 0;
        return (text, [.. args]);
    }

    private bool Shown(ParamDef param, bool is2003) =>
        param.Used(_editArgs) && (!param.Only2003 || is2003 || param.Read(_editArgs) != 0) &&
        (!param.Maniac || _maniac || Form(_editCode, is2003)?.ManiacOnly(param, _editArgs) == true) && !(param.Plain && _maniac);

    private bool TextShown(CommandDef def, bool is2003) =>
        def.TextUsed(_editArgs) && !(def.TextAdded && def.TextWhen.All(when => when.Any(condition =>
            Array.Exists(def.Params, param => param.Maniac && param.Slot == condition.Slot && !Shown(param, is2003)))));

    private bool ChoiceShown(ParamDef param, int choice, bool is2003) =>
        param.Choices[choice].Length > 0 && (param.Offers(choice, is2003) || param.Read(_editArgs) == param.First + choice) &&
        (_maniac || choice >= param.ChoiceManiac.Length || !param.ChoiceManiac[choice] || param.Read(_editArgs) == param.First + choice);

    private void DrawEditor(Workspace work)
    {
        OpenAsked("###edit_command", ref _openEdit);
        if (!BeginDialog(Id(CommandEdit.Name(_editCode), "###edit_command")))
        {
            _places.Release();
            _picture.Release();
            return;
        }
        if (work.Game is not { } game || _text == null || _editHead < 0 || _editHead >= _editList.Length)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }
        bool is2003 = game.Runtime.Commands2003, lines = _editCode is Cmd.ShowMessage or Cmd.Comment or Cmd.Script, all = CtrlEnterInDialog();
        _maniac = game.Runtime.Maniac;
        var def = Form(_editCode, is2003);
        bool focus = ImGui.IsWindowAppearing();
        if (def != null) Pad(def, FieldsEnd(def, param => Shown(param, is2003)));
        _opened ??= Assembled(def);
        _field = Layout(def, is2003, Em(lines ? 34f : 26f));
        float label = EditorLabel(def, is2003);
        if (_editCode == Cmd.MoveEvent) _field = MathF.Max(_field, RouteEditor.Width - label);

        ImGui.BeginDisabled(_locked);
        if (_editCode == Cmd.ShowChoice) DrawChoices(label, ref focus);
        bool taken = false;
        if (def == null)
        {
            FormLabel("Text", label);
            ImGui.SetNextItemWidth(_field);
            Input("##text", ref _editText);
            DrawParameters(label, 0);
        }
        else if (_editCode == Cmd.Teleport) taken = DrawTeleport(game, work, def, is2003, focus);
        else
        {
            var rows = ImGui.GetCursorPos();
            DrawRows(game, work, def, label, is2003, focus);
            if (_editCode is Cmd.ShowPicture or Cmd.MovePicture) DrawPicture(game, def, is2003, rows, label);
        }
        if (_editCode == Cmd.OpenShop && _editArgs.Count >= 4) DrawShopItems(work, label);
        if (_editCode == Cmd.MoveEvent && _editArgs.Count >= 4) DrawRoute(game, work);
        ImGui.EndDisabled();

        ImGui.Spacing();
        bool enter = EnterInEditor(lines, all), refused = DrawFindings(game, work, def, is2003, label + _field);
        ImGui.BeginDisabled(refused || _locked);
        bool ok = Theme.PrimaryButton("OK", DialogButton);
        ImGui.EndDisabled();
        if (!refused && !_locked && (ok || enter || taken)) TakeEdit(def, game, work);
        ImGui.SameLine();
        if (CancelButton()) _takeKeys = true;
        _graphics.Draw(game, work);
        _places.Draw(game, work);
        _tiles.Draw(game, work);
        ImGui.EndPopup();
    }

    private int FieldsEnd(CommandDef def, Func<ParamDef, bool> counts) =>
        def.Params.Where(param => !param.IsExpression && counts(param)).Select(param => param.At(_editArgs) + param.Length(_editArgs)).Append(def.TextIndex + 1).Max();

    private float EditorLabel(CommandDef? def, bool is2003)
    {
        if (def == null) return LabelWidth("Text", "Parameters");
        float label = TextShown(def, is2003) ? LabelWidth(def.TextLabel) : 0f;
        foreach (var param in def.Params)
            if (!param.SameRow && Shown(param, is2003)) label = MathF.Max(label, LabelWidth(param.Kind == ParamKind.Flag ? param.Group : param.Label));
        if (_editCode == Cmd.ShowChoice) label = MathF.Max(label, LabelWidth("Choice 1"));
        if (_editCode == Cmd.OpenShop) label = MathF.Max(label, LabelWidth("Available items"));
        return label;
    }

    private bool DrawTeleport(Game game, Workspace work, CommandDef def, bool is2003, bool focus)
    {
        var facing = Array.Find(def.Params, static param => param.Kind != ParamKind.Place);
        bool faces = facing != null && Shown(facing, is2003);
        if (focus)
            _places.Start(_editArgs[0], _editArgs[1], _editArgs[2], faces ? facing!.Choices : null, faces ? _editArgs[facing!.Index] - facing.First : 0);
        bool taken = _places.Body(game, work);
        (_editArgs[0], _editArgs[1], _editArgs[2]) = (_places.Node, _places.X, _places.Y);
        if (faces && _places.Direction >= 0) _editArgs[facing!.Index] = facing.First + _places.Direction;
        return taken;
    }

    private bool EnterInEditor(bool lines, bool all)
    {
        if (_locked || !EnterKey() || ImGui.GetFrameCount() - NamePicker.PickedAt <= 1 || _editCode == Cmd.Teleport && _places.TookEnter) return false;
        var io = ImGui.GetIO();
        return all || !io.KeyCtrl && ImGui.IsWindowFocused() && !lines && (io.WantTextInput || !io.NavVisible);
    }

    private bool DrawFindings(Game game, Workspace work, CommandDef? def, bool is2003, float width)
    {
        var (text, args) = Edited(def);
        var edited = new EventCommand(_editCode, 0, game.Encoding.GetBytes(text), args);
        var problems = CommandRules.Check(edited, Rules(work, game, _mapId));
        foreach (var problem in problems) ColoredText(problem.Error ? Red : Yellow, problem.Text);
        bool unread = false;
        foreach (var box in UsedExpressions)
            if (box.Error.Length > 0)
            {
                ColoredText(Red, box.Error);
                unread = true;
            }
        if (CommandRules.Note(edited, game.Runtime, is2003) is { } note)
        {
            WrappedText(Theme.Beyond, note, width);
        }
        return unread || problems.Exists(p => p.Error);
    }

    private void TakeEdit(CommandDef? def, Game game, Workspace work)
    {
        var (text, args) = Edited(def);
        var replaced = CommandEdit.Replace(_editList, _editHead, _editCode, text, args, game.Encoding, _editCode == Cmd.ShowChoice ? Options() : null);
        var (head, last) = (_editHead, _editHead);
        if (_editCode == Cmd.Weather) (replaced, head, last) = GameWeather.Kept(work.EffectSystem, replaced, head);
        _picked = _editAdded ? Math.Min(CommandEdit.End(replaced, last), replaced.Length - 1) : head;
        _takeKeys = true;
        Changed?.Invoke(replaced);
        ImGui.CloseCurrentPopup();
    }
}
