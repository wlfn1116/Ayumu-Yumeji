using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private readonly List<(DbSection Section, int Id, string Where, string What)> _references = [];
    private (DbSection? Section, int Id, int Version) _referencesFor;

    private string UseText(Use use)
    {
        if (use.Kind == UseKind.PageCondition) return "page condition";
        if (use.Kind == UseKind.Pointer) return "points at another";
        if (use.Kind == UseKind.Sale) return "sells";
        if (use.Kind == UseKind.Name) return "shows the name";
        if (_section == DbSections.Switches)
            return use.Kind == UseKind.Write ? use.Op switch { 0 => "turns ON", 1 => "turns OFF", 2 => "toggles", _ => "sets" }
                : use.Op switch { 0 => "if ON", 1 => "if OFF", _ => "reads" };
        if (_section == DbSections.Variables)
            return use.Kind == UseKind.Write
                ? (use.Op < 6 ? Writes[use.Op] : "writes") + (use.Value == int.MinValue ? " ..." : " " + use.Value)
                : use.Value == int.MinValue ? "reads" : "if " + (use.Op < 6 ? Compares[use.Op] : "?") + " " + use.Value;
        if (_section == DbSections.StringVariables) return use.Kind == UseKind.Write ? "writes" : "reads";
        if (_section == DbSections.Items) return use.Kind == UseKind.Write ? use.Op switch { 0 => "adds", 1 => "removes", _ => "equips" } : "checks";
        if (_section == DbSections.Skills) return use.Kind == UseKind.Write ? (use.Op == 0 ? "learns" : "forgets") : "checks";
        if (_section == DbSections.Actors) return use.Kind == UseKind.Write ? use.Op switch { 1 => "joins the party", 2 => "leaves the party", _ => "changes" } : "checks";
        if (_section == DbSections.States) return use.Kind == UseKind.Write ? (use.Op == 0 ? "adds" : "removes") : "checks";
        return "calls";
    }

    private static readonly string[] Writes = ["=", "+=", "-=", "*=", "/=", "%="], Compares = ["==", ">=", "<=", ">", "<", "!="];

    private void References(Database db, int id)
    {
        if (_referencesFor == (_section, id, ShownVersion(db))) return;
        _referencesFor = (_section, id, ShownVersion(db));
        _references.Clear();
        foreach (var (section, record, what) in RecordUses.Of(db, _section, id))
            _references.Add((section, record, section.IsTable ? $"{section.Struct} {work.Label(record, db.Name(section, record))}" : section.Label, what));
    }

    private void DrawUses(Game game, int id)
    {
        References(game.Database, id);
        var index = work.Index;
        bool events = _section != DbSections.Elements;
        if (events && index == null)
        {
            ColoredText(Gray, work.IndexBuilding ? "Reading the game's maps; uses show when it's done." : "Uses are not known.");
            if (_references.Count == 0) return;
        }
        ListUses(id, events ? index : null, index != null);
        int count = _references.Count + _uses.Count;
        if (count == 0)
        {
            ColoredText(Gray, $"Nothing {(index?.Failed.Count > 0 || game.Database.ReadInPart ? "that could be read" : "in the game")} uses it.");
            return;
        }
        ImGui.SetNextItemWidth(-(ClearButtonSize + InnerGap));
        InputHint("##uses_filter", FittingHint("Filter by name or number", "Filter"), ref _usesFilter);
        ImGui.SameLine(0, InnerGap);
        ClearButton("×##clear_uses_filter", "Clear the filter", ref _usesFilter);
        var shown = ShownUses(out bool fresh);
        if (shown.Count == 0)
        {
            ColoredText(Gray, "No row matches.");
            return;
        }
        if (ImGui.BeginTable("##uses", 2, Grid | ImGuiTableFlags.ScrollY)) DrawUseRows(shown, fresh);
    }

    private void ListUses(int id, GameIndex? index, bool known)
    {
        if (_usesFor == (_section, id, work.GameVersion, known)) return;
        _usesFor = (_section, id, work.GameVersion, known);
        _uses.Clear();
        if (index != null) _uses.AddRange(index.Uses(_section, id));
    }

    private void DrawUseRows(List<int> shown, bool fresh)
    {
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Where", ImGuiTableColumnFlags.WidthFixed, MathF.Min(Em(26f), ImGui.GetContentRegionAvail().X - Em(9f)));
        ControlColumn("What", Em(7f), stretch: true);
        HeadersRow("used_in", shown, fresh, UseOrder);
        (DbSection Section, int Id)? open = null;
        foreach (int row in VisibleRows(shown.Count))
        {
            int i = shown[row];
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.PushID(i);
            if (i < _references.Count)
            {
                var reference = _references[i];
                RowSelectable("##where");
                if (ItemOpened()) open = (reference.Section, reference.Id);
                ImGui.SameLine(0, 0);
                TextFitted(reference.Where);
                ImGui.PopID();
                ImGui.TableNextColumn();
                TextFitted(reference.What.StartsWith("turns", StringComparison.Ordinal) ? CommandListView.Color(CommandKind.Data) : Gray, reference.What);
                continue;
            }
            var use = _uses[i - _references.Count];
            RowSelectable("##where");
            if (ItemOpened()) work.Open(use.At);
            ImGui.SameLine(0, 0);
            TextFitted(work.Place(use.At));
            ImGui.PopID();
            ImGui.TableNextColumn();
            TextFitted(use.Kind is UseKind.Write or UseKind.Sale ? CommandListView.Color(CommandKind.Data) : Gray, UseText(use));
        }
        EndGrid();
        if (open is { } to) Ask(to.Section, to.Id);
    }

    private List<int> ShownUses(out bool fresh)
    {
        string filter = _usesFilter.Trim();
        var key = (_usesFor, _referencesFor, filter);
        fresh = key != _usesShownFor;
        if (!fresh) return _usesShown;
        _usesShownFor = key;
        _usesShown.Clear();
        for (int row = 0; row < _references.Count + _uses.Count; row++)
            if (filter.Length == 0 || ListFilter.Matches(filter, UseWhere(row), UseWhat(row))) _usesShown.Add(row);
        return _usesShown;
    }

    private string UseWhere(int row) => row < _references.Count ? _references[row].Where : work.Place(_uses[row - _references.Count].At);

    private string UseWhat(int row) => row < _references.Count ? _references[row].What : UseText(_uses[row - _references.Count]);

    private Comparison<int>? UseOrder(string column) => column switch
    {
        "Where" => ByText(_references.Count + _uses.Count, UseWhere),
        "What" => ByText(_references.Count + _uses.Count, UseWhat),
        _ => null,
    };
}
