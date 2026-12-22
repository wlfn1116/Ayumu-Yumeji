using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal enum LineMark { None, Added, Removed, Changed }

internal sealed record AlignedRows(ListPair Pair, int[] Lines, LineMark[] Marks, string[] Unsaid)
{
    public Func<int, bool> Unused { get; init; } = _ => false;
    public Action<int, bool>? Beside { get; init; }
    public Action<Vector2, float>? Over { get; init; }
}

internal sealed class CommandPair
{
    private readonly CommandListView _hereList = new() { Tools = false }, _thereList = new() { Tools = false, Leads = false };
    private readonly ListPair _pair = new();
    private EventCommand[] _here = [], _there = [];
    private CommandText _ourText = null!, _theirText = null!;
    private IReadOnlyList<MergePlace> _places = [];
    private int[] _placeOf = [];
    private string[] _said = [];
    private (float Font, float Width) _saidWidth;
    private string _take = "";
    private Action<int, MergePick>? _choose;
    private int _at, _hereLine = -1, _thereLine = -1;

    public bool Any => _places.Count > 0;
    public bool Steps => _places.Count > 1;

    public void Show(EventCommand[] here, EventCommand[] there, CommandText ours, CommandText theirs)
    {
        Take(here, there, ours, theirs);
        var alike = here.Length != there.Length ? null : new AlignedRows(_pair, [.. Enumerable.Range(0, here.Length)], new LineMark[here.Length], [.. Enumerable.Repeat("", here.Length)]);
        _hereList.Align(alike);
        _thereList.Align(alike);
        _pair.Reveal(0);
    }

    public void Show(CommandMerge merge, CommandText ours, CommandText theirs, string whose, Action<int, MergePick>? choose)
    {
        Take(merge.Here, merge.Made, ours, theirs);
        (_places, _choose, _take) = (merge.Places, choose, $"Use {whose}'s");
        _placeOf = new int[merge.Rows.Count];
        Array.Fill(_placeOf, -1);
        foreach (var (at, place) in _places.Index()) Array.Fill(_placeOf, at, place.Row, place.RowEnd - place.Row);
        _said = [.. _places.Select((place, at) =>
        {
            string by = place.Part.Side switch { MergeSide.Here => "by this game", MergeSide.Delta => $"by {whose}", MergeSide.Both => "by both", _ => "" };
            return !Steps ? by.Length > 0 ? $"Changed {by}" : "" : $"Change {at + 1} of {_places.Count}{(by.Length > 0 ? $", {by}" : "")}";
        })];
        _saidWidth = default;
        _hereList.Align(Rows(merge, here: true));
        _thereList.Align(Rows(merge, here: false));
        GoToOpen();
    }

    private void Take(EventCommand[] here, EventCommand[] there, CommandText ours, CommandText theirs)
    {
        (_here, _there, _ourText, _theirText, _places, _choose, _at, _hereLine, _thereLine) = (here, there, ours, theirs, [], null, 0, -1, -1);
        _hereList.Deselect();
        _thereList.Deselect();
    }

    public void GoToOpen()
    {
        if (_places.Count > 0) Go(Math.Max(0, _places.Select(place => place.Part.Pick).ToList().IndexOf(MergePick.None)));
    }

    public void Step(int by)
    {
        if (_places.Count > 0) Go((_at + by + _places.Count) % _places.Count);
    }

    public void StepInto(int by)
    {
        if (_places.Count == 0) return;
        Step(by);
        var place = _places[_at];
        if (place.HereEnd > place.Here && (place.ThereEnd == place.There || !_thereList.Focused)) _hereList.Focus(place.Here);
        else _thereList.Focus(place.There);
    }

    private void Go(int at)
    {
        _at = at;
        _pair.Reveal(_places[at].Row);
    }

    private AlignedRows Rows(CommandMerge merge, bool here)
    {
        return new AlignedRows(_pair, [.. merge.Rows.Select(row => here ? row.Left : row.Right)], [.. merge.Rows.Select(Mark)], [.. merge.Rows.Select(Unsaid)])
        {
            Unused = row => _placeOf[row] is >= 0 and var at && _places[at].Part.Pick is not MergePick.None and var pick && !Uses(pick, here),
            Beside = _choose == null ? null : (row, space) => Beside(row, space, here),
            Over = (origin, tall) => Over(origin, tall, here),
        };

        LineMark Mark(DiffRow row, int at)
        {
            int line = here ? row.Left : row.Right;
            return line < 0 || row.Kind == DiffKind.Same ? LineMark.None
                : row.Kind == DiffKind.Changed ? LineMark.Changed
                : merge.Adds(_places[_placeOf[at]], line, here) ? LineMark.Added : LineMark.Removed;
        }

        string Unsaid(DiffRow row)
        {
            if (row.Kind != DiffKind.Changed) return "";
            var (mine, theirs) = (merge.Here[row.Left], merge.There[row.Right]);
            return here ? _ourText.Unsaid(mine, mine, theirs) : _theirText.Unsaid(merge.Made[row.Right], theirs, mine);
        }
    }

    private static bool Uses(MergePick pick, bool here) => pick == MergePick.Both || pick == (here ? MergePick.Here : MergePick.Delta);

    private void Beside(int row, bool space, bool here)
    {
        float x = ImGui.GetCursorPosX();
        int at = _placeOf[row];
        bool used = at >= 0 && Uses(_places[at].Part.Pick, here), clicked = false;
        if (at >= 0 && row == _places[at].Row)
        {
            ImGui.PushID(~row);
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, Vector2.Zero);
            ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
            ImGui.PushStyleColor(ImGuiCol.Border, PrefixGray);
            ImGui.PushItemFlag(ImGuiItemFlags.NoNav, true);
            clicked = ImGui.RadioButton("##take", used);
            ImGui.PopItemFlag();
            ImGui.PopStyleColor();
            ImGui.PopStyleVar(2);
            ImGui.PopID();
            if (HelpHovered()) WrappedTooltip($"{(here ? Keep : _take)}.{Tied(at)}");
            ImGui.SameLine(0, 0);
        }
        if (at >= 0 && (clicked || space)) Pick(at, here == (clicked || !used) ? MergePick.Here : MergePick.Delta);
        ImGui.SetCursorPosX(x + ImGui.GetTextLineHeight() + ImGui.GetStyle().ItemInnerSpacing.X);
    }

    private void Pick(int at, MergePick pick)
    {
        _at = at;
        _choose!(at, pick);
    }

    private string Tied(int at)
    {
        var with = _places.Index().Where(other => other.Item.Part == _places[at].Part && other.Index != at).Select(other => (other.Index + 1).ToString()).ToList();
        return with.Count == 0 ? "" : $" Goes together with change {Words.Listed(with)}, because it's one command.";
    }

    private void Over(Vector2 origin, float tall, bool here)
    {
        var dl = ImGui.GetWindowDrawList();
        var style = ImGui.GetStyle();
        float side = ImGui.GetTextLineHeight(), above = MathF.Floor(style.ItemSpacing.Y * 0.5f), left = ImGui.GetWindowPos().X, right = left + ImGui.GetWindowWidth();
        var list = here ? _hereList : _thereList;
        int line = here ? _hereLine : _thereLine;
        foreach (var (at, place) in _places.Index())
        {
            float top = origin.Y + place.Row * tall - above, bottom = origin.Y + place.RowEnd * tall - above;
            if (list.Line != line && list.Line >= (here ? place.Here : place.There) && list.Line < (here ? place.HereEnd : place.ThereEnd)) _at = at;
            if (!ImGui.IsRectVisible(new Vector2(left, top), new Vector2(right, bottom))) continue;
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) && ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) && Inside(ImGui.GetMousePos(), new Vector2(left, top), new Vector2(right, bottom)))
                _at = at;
            if (_choose != null && place.RowEnd - place.Row > 1)
                dl.AddVLine(origin.X + side * 0.5f, top + above + side + 1f, bottom - above, ImGui.GetColorU32(place.Part.Side == MergeSide.Both ? Theme.Conflict : PrefixGray));
            if (Steps && at == _at) dl.AddOutline(new Vector2(left, top), new Vector2(right, bottom), ImGui.GetColorU32(Theme.AccentActive));
        }
        if (here) _hereLine = list.Line;
        else _thereLine = list.Line;
    }

    private const string Keep = "Keep this game's", Both = "Keep both", Head = "Commands";

    private float SaidWidth
    {
        get
        {
            float font = ImGui.GetFontSize();
            if (_saidWidth.Font != font) _saidWidth = (font, _said.Max(TextWidth));
            return _saidWidth.Width;
        }
    }

    private float HeadWidth => TextWidth(Head) + ImGui.GetStyle().ItemInnerSpacing.X + (Steps ? (ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X) * 2f : 0f) + SaidWidth;

    public float BarWidth(bool chooses) => HeadWidth +
        (chooses ? OptionRow.ControlWidth(Keep, null) + OptionRow.ControlWidth(_take, null) + OptionRow.ControlWidth(Both, null) + OptionGap * 3f : 0f);

    public void DrawBar(bool chooses)
    {
        float square = ImGui.GetFrameHeight(), gap = ImGui.GetStyle().ItemInnerSpacing.X;
        ImGui.PushID("##places");
        var row = new OptionRow();
        row.Place(HeadWidth);
        ImGui.AlignTextToFramePadding();
        ColoredText(Gray, Head);
        ImGui.SameLine(0, gap);
        if (Steps)
        {
            if (Glyphs.Square("<##previous_place", Glyph.Back, "Previous change in the commands. Shift+F4", square)) Step(-1);
            ImGui.SameLine(0, gap);
            if (Glyphs.Square(">##next_place", Glyph.Forward, "Next change in the commands. Shift+F5", square)) Step(1);
            ImGui.SameLine(0, gap);
        }
        ImGui.AlignTextToFramePadding();
        TextSlot(ImGui.GetStyle().Colors[(int)ImGuiCol.Text], _said[_at], SaidWidth);
        if (chooses)
        {
            var part = _places[_at].Part;
            foreach (var (pick, label) in (ReadOnlySpan<(MergePick, string)>)[(MergePick.Here, Keep), (MergePick.Delta, _take), (MergePick.Both, Both)])
            {
                if (pick == MergePick.Both && !part.OffersBoth) continue;
                if (row.Radio(label, part.Pick == pick)) Pick(_at, pick);
                if (HelpHovered() && (pick == MergePick.Both ? "This game's commands come first." : Tied(_at).TrimStart()) is { Length: > 0 } help) WrappedTooltip(help);
            }
        }
        ImGui.PopID();
    }

    public void Draw(string id, bool here, Workspace work, int map, bool battle)
    {
        var list = here ? _hereList : _thereList;
        list.Battle = battle;
        list.Set(here ? _here : _there, here ? _ourText : _theirText, work, map);
        list.Draw(id, work, map);
        if (list.Focused && ImGui.IsKeyChordPressed((int)(here ? ImGuiKey.RightArrow : ImGuiKey.LeftArrow))) (here ? _thereList : _hereList).FocusBeside(list);
    }
}
