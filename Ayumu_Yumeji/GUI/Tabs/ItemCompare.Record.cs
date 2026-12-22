using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ItemCompare
{
    private const string BothColumn = "Both", KeepBoth = "Keep both";

    private readonly Dictionary<MergeChange, (Cell Name, Cell Here, Cell There)> _cells = [];
    private readonly Dictionary<MergeChange, float> _talls = [];
    private (Widths Name, Widths Here, Widths There) _widths;
    private float _counted, _measured;
    private string _widestBoth = "";

    private void SayRecord()
    {
        _cells.Clear();
        _talls.Clear();
        (_counted, _measured) = (0f, 0f);
        if (_record is not { } record) return;
        var game = _of!.Here;
        var text = new RecordText(NameIn, game.Database.Encoding, game.Database.Is2003);
        foreach (var change in record.Changes.OfType<RecordChange>()) _cells[change] = (NameCell(change, text.Name(change)), Value(change, here: true), Value(change, here: false));

        Cell Value(RecordChange change, bool here) => ValueCell(change, text.Value(record, change, here).Replace("##", "# #"), here);

        string NameIn(string table, int id) => table == "Map" ? work.MapName(game.Tree.Name(id)) : work.Term(record.NameOf(table, id));
    }

    private void Measure()
    {
        if (_measured == ImGui.GetFontSize()) return;
        _measured = ImGui.GetFontSize();
        foreach (var (change, (name, here, there)) in _cells) _talls[change] = MathF.Max(name.Tall, MathF.Max(here.Tall, there.Tall));
        var cells = _cells.Values.ToList();
        _widths = (Widths.Of(cells.ConvertAll(cell => cell.Name)), Widths.Of(cells.ConvertAll(cell => cell.Here)), Widths.Of(cells.ConvertAll(cell => cell.There)));
    }

    private float Tall(RecordChange change)
    {
        Measure();
        return _talls[change];
    }

    private void DrawRecord()
    {
        if (Chooses) DrawResult(null);
        if (_merge!.Changes.Count > 1) DrawListTools();
        DrawNotes();
        var style = ImGui.GetStyle();
        Vector2 room = ImGui.GetContentRegionAvail();
        bool listed = _merge.Changes.Count > 1 || _listed == null;
        float problems = ProblemsHeight(room), under = problems > 0f ? problems + style.ItemSpacing.Y : 0f;
        float table = !listed || _rows.Count == 0 ? 0f : ImGui.GetTextLineHeight() + style.CellPadding.Y * 2f + _rows.Sum(RowHeight) + 2f;
        float sides = _listed == null ? 0f : listed ? Below(room.Y, table + under) : room.Y - under, top = _listed == null ? room.Y : room.Y - sides - SplitHeight;
        _listUsed = table > 0f && DrawValues(new Vector2(0f, MathF.Min(table, MathF.Max(Em(5f), top - under))));
        if (problems > 0f) DrawProblems(problems);
        if (_listed == null) return;
        if (listed) DrawBelow(_of!, sides);
        else DrawSides(_of!, _listed);
    }

    private void DrawListTools()
    {
        float gap = ImGui.GetStyle().ItemSpacing.X, filter = Em(16f), bulk = BulkWidth;
        string counted = Counted;
        _counted = MathF.Max(_counted, TextWidth(counted));
        var row = new OptionRow();
        row.Place(_counted + gap + ArrowsWidth);
        ImGui.AlignTextToFramePadding();
        TextSlot(ImGui.GetStyle().Colors[(int)ImGuiCol.Text], counted, _counted);
        ImGui.SameLine();
        DrawArrows();
        if (!Filters) return;
        row.Place(TextWidth("Show") + gap + filter);
        DrawFilter(filter);
        row.Place(bulk * 2f + gap);
        DrawBulk(accept: true, bulk);
        ImGui.SameLine();
        DrawBulk(accept: false, bulk);
    }

    private static string? BothLabel(RecordChange change) =>
        change.Parts is [{ OffersBoth: true }] ? KeepBoth : change.Mixed ? MixedAs : change.Offers(MergePick.Parts) ? CombinedAs : null;

    private static bool TakesBoth(RecordChange change) => change.Parts is [{ OffersBoth: true } part] ? part.Pick == MergePick.Both : change.Pick == MergePick.Parts;

    private string ByWhom(MergeChange change) => change.Side == MergeSide.Both ? "Both" : By(change.Side == MergeSide.Here);

    private bool DrawValues(Vector2 size)
    {
        bool by = _merge!.Known, both = _widestBoth.Length > 0, chooses = Chooses, waits = _of!.Waits;
        if (_scrollTo is { } to) ImGui.SetNextWindowScroll(new Vector2(-1f, to));
        _scrollTo = null;
        var style = ImGui.GetStyle();
        float radio = chooses ? ImGui.GetFrameHeight() + style.ItemInnerSpacing.X : 0f, avail = ImGui.GetContentRegionAvail().X;
        Measure();
        var (names, ours, theirs) = _widths;
        if (!ImGui.BeginTable(Id("##record_changes ", _of.Title), 3 + (both ? 1 : 0) + (by ? 1 : 0), Grid | ImGuiTableFlags.ScrollY, size)) return false;
        ImGui.TableSetupScrollFreeze(0, 1);
        float name = MathF.Min(names.Whole, Em(22f));
        float bothWide = both ? OptionRow.ControlWidth(_widestBoth, null) : 0f, byWide = by ? new[] { "Both", By(true), By(false) }.Max(TextWidth) : 0f;
        float rest = avail - name - bothWide - byWide - (style.CellPadding.X * 2f + 1f) * 5f - style.ScrollbarSize;
        float value = MathF.Min(radio + MathF.Max(ours.Whole, theirs.Whole), MathF.Max(Em(10f), rest * 0.5f)), least = radio + Em(3f) + MathF.Min(Em(6f), MathF.Max(ours.Beside[1], theirs.Beside[1]));
        TextColumn("Name", name, least: Em(8f));
        TextColumn(Ours, value, least: MathF.Max(Em(8f), least));
        if (by || both) TextColumn(Theirs, value, least: MathF.Max(Em(8f), least));
        else ControlColumn(Theirs, MathF.Max(Em(8f), least), stretch: true);
        if (both && by) TextColumn(BothColumn, bothWide, least: Em(8f));
        else if (both) ControlColumn(BothColumn, Em(8f), stretch: true);
        if (by) ControlColumn("By", Em(4f), stretch: true);
        HeadersRow(SortedAs, _rows, _rowsStale, RowOrder);
        _rowsStale = false;
        float view = ImGui.GetWindowHeight();
        foreach (var row in _rows)
        {
            var change = (RecordChange)row.Change;
            float tall = Tall(change);
            ImGui.TableNextRow(ImGuiTableRowFlags.None, RowHeight(row));
            ImGui.TableNextColumn();
            Vector2 at = ImGui.GetCursorScreenPos();
            if (!(_reveal && change == _selected) && !ImGui.IsRectVisible(at - new Vector2(0f, view), at + new Vector2(1f, tall + view))) continue;
            ImGui.PushID(_shown[change]);
            bool flip = SelectableRow(row, framed: true, tall);
            Middle(tall);
            var cell = _cells[change].Name;
            float room = ImGui.GetContentRegionAvail().X;
            var (text, most) = names.Within(room);
            TextFitted(change.Open && waits ? Yellow : ImGui.GetStyle().Colors[(int)ImGuiCol.Text], cell.Text, cell.Plain ? 0f : room - text);
            Beside(cell, at, text, room, most, tall, change);
            Value(change, here: true, tall);
            Value(change, here: false, tall);
            if (both)
            {
                ImGui.TableNextColumn();
                if (BothLabel(change) is { } label)
                {
                    Middle(tall);
                    if (ImGui.RadioButton(Id(Fit(label, ImGui.GetContentRegionAvail().X - radio), "##both"), TakesBoth(change)))
                    {
                        Select(change);
                        if (!TakesBoth(change)) TakeBoth(change);
                    }
                }
            }
            if (by)
            {
                ImGui.TableNextColumn();
                Middle(tall);
                TextFitted(ByWhom(change));
            }
            ImGui.PopID();
            if (flip) Choose(change, change.Pick == MergePick.Delta ? MergePick.Here : MergePick.Delta);
        }
        bool used = ListUsed();
        EndGrid();
        return used;

        void Value(RecordChange change, bool here, float tall)
        {
            ImGui.TableNextColumn();
            Vector2 at = ImGui.GetCursorScreenPos();
            var (pick, cell, widths) = here ? (MergePick.Here, _cells[change].Here, ours) : (MergePick.Delta, _cells[change].There, theirs);
            float room = ImGui.GetContentRegionAvail().X - radio;
            var (text, most) = widths.Within(room);
            ImGui.PushID(here ? "##here" : "##there");
            Middle(tall);
            bool on = change.Pick == pick, unused = !on && !change.Open && !TakesBoth(change), pressed = false;
            if (!chooses) TextFitted(cell.Text, cell.Plain ? 0f : room - text);
            else pressed = Take(cell.Text, on, unused, cell.Plain ? room : text, change.LeftBefore ? "You left it out when you merged before." : change.Why);
            Beside(cell, at + new Vector2(radio, 0f), text, room, most, tall, change);
            ImGui.PopID();
            if (!pressed) return;
            Select(change);
            Choose(change, pick);
        }

        void Beside(Cell cell, Vector2 at, float text, float room, int most, float tall, MergeChange change)
        {
            float lead = text + style.ItemInnerSpacing.X;
            if (DrawBeside(cell, at + new Vector2(lead, 0f), tall, room - lead, most)) Select(change);
        }

        static void Middle(float tall)
        {
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + MathF.Floor((tall - ImGui.GetFrameHeight()) * 0.5f));
            ImGui.AlignTextToFramePadding();
        }
    }

    private static bool Take(string text, bool on, bool unused, float room, string why)
    {
        string shown = Fit(text, room);
        if (unused) ImGui.PushStyleColor(ImGuiCol.Text, Gray);
        bool pressed = ImGui.RadioButton(Id(shown, "##take"), on);
        if (unused) ImGui.PopStyleColor();
        if (!ReferenceEquals(shown, text) && ImGui.IsItemHovered()) WrappedTooltip(text);
        else if (why.Length > 0 && HelpHovered()) WrappedTooltip(why);
        return pressed;
    }

    private void TakeBoth(RecordChange change)
    {
        if (change.Offers(MergePick.Parts))
        {
            Choose(change, MergePick.Parts);
            _commands.GoToOpen();
        }
        else Choose($"{NameOf(change)}, keep both", change, () => _merge!.Choose(change, change.Parts, MergePick.Both));
    }

    private Comparison<Row>? RecordOrder(string column) => column switch
    {
        BothColumn => ByText(change => BothLabel((RecordChange)change) ?? ""),
        "By" => ByText(ByWhom),
        _ when column == Ours => ByText(change => _cells[change].Here.Text),
        _ when column == Theirs => ByText(change => _cells[change].There.Text),
        _ => null,
    };

    private static Comparison<Row> ByText(Func<MergeChange, string> text) => (a, b) => Natural.Compare(text(a.Change), text(b.Change));
}
