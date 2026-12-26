using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CommandListView
{
    private EventCommand[] _commands = [];
    private string[] _lines = [], _numbers = [];
    private string?[] _unrun = [], _warnings = [];
    private CommandKind[] _kinds = [];
    private CommandText? _text;
    private int _menuLine = -1;
    private int _mark = -1;
    private bool _scrollToMark;
    private Vector2 _scroll;
    private float _textFrom, _widest, _widestAt;
    private bool _placed;
    private int _picked = -1;
    private readonly HashSet<int> _chosen = [];
    private int _anchor = -1;
    private bool[] _lit = [];
    private bool _litStale = true;
    private bool _openMenu;
    private bool _takeKeys;
    private int _cursorLine = -1;
    private int _focusedFrame = -2;
    private bool _locked;
    private (int Game, int Translation) _versions = (-1, -1);
    private RuntimeLimits? _runtime;
    private AlignedRows? _aligned;

    public Action<EventCommand[]>? Changed;

    private bool Editable => Changed != null;

    public bool Tools { get; init; } = true;

    public bool Leads { get; init; } = true;

    public void Align(AlignedRows? rows) => (_aligned, _widestAt) = (rows, 0f);

    public int Line => _cursorLine;

    public bool Focused => _focusedFrame >= ImGui.GetFrameCount() - 1;

    public void Focus(int line)
    {
        Choose(line);
        _takeKeys = true;
    }

    public void FocusBeside(CommandListView other)
    {
        if (_aligned == null || other._aligned == null || Array.IndexOf(other._aligned.Lines, other.Line) is not (>= 0 and var row)) return;
        int line = _aligned.Lines.Index().Where(near => near.Item >= 0).OrderBy(near => Math.Abs(near.Index - row)).Select(near => near.Item).DefaultIfEmpty(-1).First();
        if (line >= 0) Focus(line);
    }

    public void Deselect()
    {
        _picked = _anchor = _cursorLine = -1;
        _chosen.Clear();
        _litStale = true;
    }

    public ListPlace Place
    {
        get => new(_picked, _scroll, _box.Scroll);
        set
        {
            Deselect();
            (_commands, _picked, _scroll, _placed, _box.Scroll) = ([], value.Line, value.Scroll, true, value.Script);
        }
    }

    public void ForgetGame() => (_text, _preview) = (null, null);

    private static Vector4 MarkColor(LineMark mark) => mark switch { LineMark.Added => Theme.Added, LineMark.Removed => Theme.Removed, _ => Theme.Changed };

    private static CommandContext Rules(Workspace work, Game game, int mapId)
    {
        (int, int)? Size(int id) =>
            work.MapInMemory?.Invoke(id) is { } open ? (open.Width, open.Height)
            : work.Index?.MapSizes.TryGetValue(id, out var size) == true ? (size.Width, size.Height)
            : game.HasMap(id) ? (int.MaxValue, int.MaxValue) : null;
        var events = mapId > 0 && work.MapInMemory?.Invoke(mapId) is { } map ? new HashSet<int>(map.Events.Keys) : null;
        return new CommandContext(game.Database, Size, game.Runtime.Commands2003, mapId, events, (folder, name) => game.FilePath(folder, name) != null,
                                  game.Runtime.ManiacLoops, game.Runtime.Maniac);
    }

    public void Set(EventCommand[] commands, CommandText text, Workspace work, int mapId)
    {
        var runtime = work.Game?.Runtime;
        var versions = (work.GameVersion, work.TranslationVersion);
        if (ReferenceEquals(commands, _commands) && ReferenceEquals(text, _text) && _versions == versions && ReferenceEquals(runtime, _runtime)) return;
        bool same = ReferenceEquals(commands, _commands) || ReferenceEquals(commands, _replacedWith);
        _replacedWith = null;
        int up = _takeKeys ? 0 : MovedUp(_commands, commands);
        (_commands, _text, _versions, _runtime) = (commands, text, versions, runtime);
        (_lines, _widestAt) = (text.Describe(commands, mapId, Battle), 0f);
        _kinds = new CommandKind[commands.Length];
        if (_numbers.Length != commands.Length) _numbers = [.. Enumerable.Range(1, commands.Length).Select(n => n.ToString())];
        (_unrun, _warnings) = (new string?[commands.Length], new string?[commands.Length]);
        bool maniac = runtime?.ManiacLoops ?? false;
        for (int i = 0; i < commands.Length; i++)
        {
            (_kinds[i], _unrun[i]) = (CommandText.Kind(commands[i].Code), runtime?.Runs(RuntimeSupport.Of(commands[i], runtime.Commands2003)));
            if (commands[i].Code == Cmd.BreakLoop && CommandRules.BreakExit(commands, i) is var exit && exit.Misses(maniac)) _warnings[i] = CommandRules.BreakText(exit, maniac);
        }
        if (same) return;
        _mark = -1;
        if (up > 0) (_picked, _takeKeys) = (_picked - up, Focused);
        Choose(_picked < commands.Length ? _picked : -1);
    }

    private int MovedUp(EventCommand[] before, EventCommand[] now)
    {
        int gone = before.Length - now.Length;
        return gone > 0 && _picked >= gone && _picked < before.Length && CommandEdit.Same(before[_picked..], now[(_picked - gone)..]) ? gone : 0;
    }

    private void Choose(int line)
    {
        _picked = _anchor = line;
        _chosen.Clear();
        if (CommandEdit.Movable(_commands, line)) _chosen.Add(CommandEdit.Head(_commands, line));
        _litStale = true;
    }

    private void Toggle(int line)
    {
        _picked = _anchor = line;
        if (CommandEdit.Movable(_commands, line))
        {
            int head = CommandEdit.Head(_commands, line);
            if (!_chosen.Remove(head)) _chosen.Add(head);
        }
        _litStale = true;
    }

    private void Extend(int line)
    {
        if (_anchor < 0 || _anchor >= _commands.Length) _anchor = line;
        _picked = line;
        ChooseLines(Math.Min(_anchor, line), Math.Max(_anchor, line));
        if (_chosen.Count == 0 && CommandEdit.Movable(_commands, line)) _chosen.Add(CommandEdit.Head(_commands, line));
    }

    private void ChooseAll()
    {
        ChooseLines(0, _commands.Length - 1);
        _anchor = 0;
    }

    private void ChooseLines(int first, int last)
    {
        _chosen.Clear();
        for (int k = first; k <= last; k++)
            if (!CommandEdit.Continues(_commands[k].Code) && CommandEdit.Movable(_commands, k)) _chosen.Add(k);
        _litStale = true;
    }

    private void Light()
    {
        if (!_litStale && _lit.Length == _commands.Length) return;
        _litStale = false;
        if (_lit.Length != _commands.Length) _lit = new bool[_commands.Length];
        else Array.Clear(_lit);
        foreach (int head in _chosen)
        {
            if (head < 0 || head >= _commands.Length) continue;
            int end = CommandEdit.End(_commands, head);
            for (int k = head; k < end; k++) _lit[k] = true;
        }
    }

    private List<int> Tops()
    {
        var tops = new List<int>();
        int covered = 0;
        foreach (int head in _chosen.Order())
        {
            if (head < covered || head >= _commands.Length || !CommandEdit.Movable(_commands, head)) continue;
            tops.Add(head);
            covered = CommandEdit.End(_commands, head);
        }
        return tops;
    }

    public void Edit(int line) => _editNext = line;

    public void Mark(int line)
    {
        Focus(line);
        (_mark, _scrollToMark) = (line, true);
    }

    private static readonly Dictionary<CommandKind, ThemeColor> KindColors = new()
    {
        [CommandKind.Comment] = ThemeColor.Hue(118, 158, 118),
        [CommandKind.Message] = ThemeColor.Hue(232, 222, 170),
        [CommandKind.Flow] = ThemeColor.Hue(120, 176, 255),
        [CommandKind.Data] = ThemeColor.Hue(255, 178, 102),
        [CommandKind.Travel] = ThemeColor.Hue(240, 132, 214),
        [CommandKind.Picture] = ThemeColor.Hue(110, 204, 204),
        [CommandKind.Sound] = ThemeColor.Hue(184, 156, 242),
        [CommandKind.Screen] = ThemeColor.Hue(150, 196, 150),
        [CommandKind.Call] = ThemeColor.Hue(255, 232, 110),
        [CommandKind.Character] = ThemeColor.Hue(196, 200, 255),
        [CommandKind.System] = Gray,
    };

    public static ThemeColor Color(CommandKind kind) => KindColors.GetValueOrDefault(kind, TextColor);

    private static readonly ThemeColor WarnedText = ThemeColor.Hue(250, 226, 110), WarnedTextNext = ThemeColor.Hue(246, 150, 140),
                                       WarnedRow = ThemeColor.Hue(255, 226, 60), WarnedRowNext = ThemeColor.Hue(255, 105, 90);

    private const double WarnedSeconds = 4;
    private const float WarnedRowAlpha = 0.14f, MarkedRowAlpha = 0.16f, UnusedRowAlpha = 0.07f;

    private static Vector4 Warned(Vector4 color, Vector4 next) =>
        Vector4.Lerp(color, next, 0.5f - 0.5f * MathF.Cos((float)(ImGui.GetTime() % WarnedSeconds / WarnedSeconds * Math.Tau)));

    private bool Follows(EventCommand c) => Leads && (c.PartyTarget != null || c.Code == Cmd.CallEvent);

    public void Draw(string id, Workspace work, int mapId, float height = 0f)
    {
        _mapId = mapId;
        _locked = work.ReadOnly;
        bool textual = Tools && work.Settings.Experiment("commands_as_text");
        DrawBar(textual);
        if (textual && _asText && work.Game is { } game)
        {
            DrawAsText(id, work, game, mapId, Editable && !_locked, height);
            return;
        }
        const ImGuiWindowFlags paired = ImGuiWindowFlags.AlwaysHorizontalScrollbar | ImGuiWindowFlags.AlwaysVerticalScrollbar;
        ImGui.BeginChild(id, new Vector2(0, height), ImGuiChildFlags.Borders, ImGuiWindowFlags.HorizontalScrollbar | (_aligned != null ? paired : ImGuiWindowFlags.None));
        if (_commands.Length == 0) ColoredText(Gray, "No commands.");
        float rowHeight = ImGui.GetTextLineHeightWithSpacing();
        if (_placed)
        {
            ImGui.SetScrollX(_scroll.X);
            ImGui.SetScrollY(_scroll.Y);
            _placed = false;
        }
        else _scroll = new Vector2(ImGui.GetScrollX(), ImGui.GetScrollY());
        if (_scrollToMark && _mark >= 0)
        {
            ImGui.SetScrollY(MathF.Max(0f, _mark * rowHeight - ImGui.GetWindowHeight() * 0.35f));
            _scrollToMark = false;
        }
        bool take = _takeKeys && !PopupAbove;
        if (take)
        {
            _takeKeys = false;
            if (_picked < 0 || _picked >= _commands.Length) ImGui.SetWindowFocus();
        }
        if (_editNext >= 0)
        {
            if (_editNext < _commands.Length) BeginEdit(work, _editNext);
            _editNext = -1;
        }

        Light();
        var look = Look();
        Vector2 origin = ImGui.GetCursorScreenPos();
        int shown = !take || _picked < 0 || _picked >= _commands.Length ? -1 : _aligned == null ? _picked : Array.IndexOf(_aligned.Lines, _picked);
        foreach (int row in VisibleRows(_aligned?.Lines.Length ?? _commands.Length, rowHeight, shown))
        {
            int i = _aligned?.Lines[row] ?? row;
            if (i < 0) NoLine(row);
            else DrawLine(work, mapId, row, i, take, look);
        }
        if (_commands.Length > 0) KeepWidth(look);
        _aligned?.Over?.Invoke(origin, rowHeight);
        _aligned?.Pair.Scroll(this, rowHeight);
        if (ImGui.IsWindowFocused() && !ImGui.GetIO().WantTextInput)
        {
            Keys(work, mapId, stepped: !Focused);
            _focusedFrame = ImGui.GetFrameCount();
        }
        DrawMenu(work, mapId);
        if (_openReplace && work.Game != null)
        {
            _openReplace = false;
            AskReplace(ReplaceTarget.Commands);
        }
        if (work.Game is { } open) DrawReplace(work.Settings, open);
        DrawEditor(work);
        DrawAdd(work);
        DrawGenerator(work);
        ImGui.EndChild();
    }

    private void DrawBar(bool textual)
    {
        if (Editable)
        {
            ImGui.BeginDisabled(_asText || _locked);
            int line = _picked >= 0 && _picked < _commands.Length ? _picked : _commands.Length - 1;
            if (Glyphs.Button("Add command...", Glyph.Add)) AskAdd(line);
            if (textual)
            {
                ImGui.SameLine();
                if (Glyphs.Button("Add from TKcode...", Glyph.Code)) AskGenerate(line);
                Tip("Writes commands as TKcode, with TkoolBridge's repeats, sums and messages, and adds them at the chosen line.", disabled: true);
            }
            ImGui.EndDisabled();
            ImGui.SameLine(0, OptionGap);
            ImGui.AlignTextToFramePadding();
        }
        if (textual)
        {
            ImGui.Checkbox("As TKcode", ref _asText);
            Tip("Shows the commands as TKcode, the text TkoolBridge reads and writes, like MovePlace(5, 10, 7). Apply replaces the list with what the text says. F1 on a line shows what its numbers mean.");
        }
        else if (Editable) ImGui.NewLine();
    }

    private readonly record struct LineLook(float Numbers, float Indent, float Text, float Comment, float Script, uint Frame, uint WarnedRow, Vector4 WarnedText);

    private LineLook Look() => new(
        ImGui.CalcTextSize("0").X * (Math.Max(3, _commands.Length.ToString().Length) + 0.5f), ImGui.CalcTextSize("  ").X,
        ImGui.CalcTextSize("Text").X, ImGui.CalcTextSize("Comment").X, ImGui.CalcTextSize("Script").X, ImGui.GetColorU32(ImGuiCol.HeaderActive),
        ImGui.GetColorU32(Warned(WarnedRow, WarnedRowNext) with { W = WarnedRowAlpha }), Warned(WarnedText, WarnedTextNext));

    private void DrawLine(Workspace work, int mapId, int row, int i, bool take, in LineLook look)
    {
        bool unused = _aligned?.Unused(row) == true;
        ImGui.PushID(i);
        bool pressed = DrawLineRow(i, _aligned?.Marks[row] ?? LineMark.None, unused, look);
        UseLine(work, mapId, i, pressed, take);
        if (ImGui.IsItemHovered()) PointAtLine(i);
        ImGui.SameLine(0, 0);
        _aligned?.Beside?.Invoke(row, pressed && !ImGui.GetIO().KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.Space, false));
        DrawLineText(i, _aligned?.Unsaid[row], unused, look);
        ImGui.PopID();
    }

    private bool DrawLineRow(int i, LineMark mark, bool unused, in LineLook look)
    {
        bool lit = _lit[i], selected = lit || (i == _picked && _chosen.Count == 0), warned = _warnings[i] != null && !selected;
        bool pressed = ImGui.Selectable("##line", selected, ImGuiSelectableFlags.AllowOverlap | ImGuiSelectableFlags.AllowDoubleClick);
        if ((warned || i == _mark || mark != LineMark.None && !selected) && !ImGui.IsItemHovered())
            ImGui.GetWindowDrawList().AddRectFilled(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(),
                warned ? look.WarnedRow : i == _mark ? look.Frame : ImGui.GetColorU32(MarkColor(mark) with { W = unused ? UnusedRowAlpha : MarkedRowAlpha }));
        if (i == _picked && !lit && _chosen.Count > 0) ImGui.GetWindowDrawList().AddOutline(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), look.Frame);
        return pressed;
    }

    private void UseLine(Workspace work, int mapId, int i, bool pressed, bool take)
    {
        var io = ImGui.GetIO();
        if (ImGui.IsItemClicked(ImGuiMouseButton.Left))
        {
            if (io.KeyShift) Extend(i);
            else if (io.KeyCtrl) Toggle(i);
            else Choose(i);
            _cursorLine = i;
        }
        if (pressed && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
        {
            if (!Editable)
            {
                if (Follows(_commands[i])) Follow(_commands[i], work, mapId);
            }
            else if (CommandEdit.Movable(_commands, i)) BeginEdit(work, i);
            else AskAdd(i);
        }
        else if (pressed && io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.Space, false)) Toggle(i);
        if (take && i == _picked)
        {
            _cursorLine = i;
            if (_aligned != null) FocusRow();
            else ImGuiP.FocusItem();
        }
        else if (ImGui.IsItemFocused() && _cursorLine != i)
        {
            _cursorLine = i;
            if (take) return;
            if (io.KeyShift) Extend(i);
            else if (io.KeyCtrl) _picked = i;
            else Choose(i);
        }
    }

    private void PointAtLine(int i)
    {
        if (ImGui.IsMouseReleased(ImGuiMouseButton.Right))
        {
            if (_lit[i]) _picked = i;
            else Choose(i);
            (_menuLine, _openMenu) = (i, true);
        }
        if ((_warnings[i] ?? _unrun[i]) is { } note)
        {
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip)) WrappedTooltip(note);
        }
        else if (!Editable && Follows(_commands[i])) Tip("Double-click or press Enter to follow.");
    }

    private void DrawLineText(int i, string? unsaid, bool unused, in LineLook look)
    {
        var c = _commands[i];
        _textFrom = ImGui.GetCursorPosX();
        ImGui.SetCursorPosX(_textFrom + look.Numbers - ImGui.CalcTextSize(_numbers[i]).X);
        ColoredText(PrefixGray, _numbers[i]);
        ImGui.SameLine(0, 0);
        ImGui.SetCursorPosX(_textFrom + TextAt(i, look));
        if (Editable && c.Code is Cmd.EmptyLine or Cmd.End)
        {
            ColoredText(PrefixGray, "@>");
            return;
        }
        var color = unused ? PrefixGray : _warnings[i] != null ? look.WarnedText : _unrun[i] != null ? Theme.Beyond : Color(_kinds[i]);
        ColoredText(color, _lines[i]);
        if (string.IsNullOrEmpty(unsaid)) return;
        ImGui.SameLine(0, 0);
        ColoredText(color, unsaid);
    }

    private float TextAt(int i, in LineLook look) => look.Numbers + ImGui.GetStyle().ItemSpacing.X + _commands[i].DepthAt(i) * look.Indent + _commands[i].Code switch
    {
        Cmd.MessageLine => look.Text,
        Cmd.CommentLine => look.Comment,
        Cmd.ScriptLine => look.Script,
        _ => 0f
    };

    private void KeepWidth(in LineLook look)
    {
        if (_widestAt != ImGui.GetFontSize())
        {
            (_widest, _widestAt) = (0f, ImGui.GetFontSize());
            for (int row = 0; row < (_aligned?.Lines.Length ?? _commands.Length); row++)
            {
                int i = _aligned?.Lines[row] ?? row;
                if (i >= 0) _widest = MathF.Max(_widest, TextAt(i, look) + ImGui.CalcTextSize(_lines[i] + _aligned?.Unsaid[row]).X);
            }
        }
        ImGui.SetCursorPos(new Vector2(_textFrom + _widest, ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y));
        ImGui.Dummy(Vector2.Zero);
    }

    private void NoLine(int row)
    {
        Vector2 at = ImGui.GetCursorScreenPos();
        float left = ImGui.GetWindowPos().X, gap = ImGui.GetStyle().ItemSpacing.Y;
        ImGui.GetWindowDrawList().AddRectFilled(new Vector2(left, at.Y - MathF.Floor(gap * 0.5f)),
            new Vector2(left + ImGui.GetWindowWidth(), at.Y + ImGui.GetTextLineHeight() + MathF.Ceiling(gap * 0.5f)), Rgba(0, 0, 0, Theme.Palette.Light ? 24 : 70));
        _aligned!.Beside?.Invoke(row, false);
        ImGui.Dummy(new Vector2(0f, ImGui.GetTextLineHeight()));
    }
}
