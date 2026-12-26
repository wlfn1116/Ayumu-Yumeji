using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class PlanPreview(Workspace work, Map map)
{
    private const string Title = "Changes", ByHand = "Changed by hand";
    private const float MostListed = 0.45f;
    private static readonly string[] Steps = ["Unchanged", "New", "Changed", "Deleted"];
    private static readonly PageFact[] Shown = [PageFact.Graphic, PageFact.Trigger, PageFact.Layer, PageFact.MoveType];

    private readonly CommandPair _pair = new();
    private readonly CommandListView _alone = new() { Tools = false };
    private readonly List<(string Name, string Before, string After)> _facts = [];
    private readonly List<Planned> _rows = [];
    private PlanPlace[] _order = [];
    private Planned? _selected;
    private EventPlan _plan = null!;
    private CommandText _after = null!;
    private EventCommand[]? _single;
    private bool _open, _paired, _hands;

    public void Ask() => _open = true;

    public bool Draw(Game game, Func<EventPlan> plan, HashSet<PlanPlace> dropped)
    {
        bool fresh = OpenAsked(Title, ref _open);
        if (fresh) (_selected, _hands, _order) = (null, false, []);
        if (fresh) Take(game, plan());
        if (!BeginResizable(Title, "plan_preview", DialogAround(new Vector2(Em(72f), Em(42f))), DialogAround(new Vector2(Em(44f), Em(22f))))) return false;
        float foot = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.Y * 2f;
        ImGui.BeginChild("##plan", new Vector2(0f, ImGui.GetContentRegionAvail().Y - foot), ImGuiChildFlags.NavFlattened);
        if (_rows.Count == 0) ColoredText(Gray, "Nothing changes.");
        else if (DrawList(fresh, dropped)) Take(game, plan());
        bool opened = _selected != null && DrawSelected();
        ImGui.EndChild();
        ImGui.Spacing();
        if (opened || ImGui.Button("Close", DialogButton) || EscapePressed()) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
        return opened;
    }

    private void Take(Game game, EventPlan plan)
    {
        plan.After.Refresh();
        (_plan, _after) = (plan, new CommandText(plan.After, game.Tree, game.Encoding, work.Translation));
        if (_order.Length == 0) _order = [.. plan.Places.Select(row => row.Place)];
        _rows.Clear();
        _rows.AddRange(plan.Places.OrderBy(row => Array.IndexOf(_order, row.Place)));
        var place = _selected?.Place;
        if ((_rows.Find(row => place != null && row.Place == place) ?? _rows.Find(row => row.Clashes) ?? _rows.Find(row => row.Step != PlanStep.None) ?? _rows.FirstOrDefault()) is { } next) Select(next);
    }

    private string NameOf(Planned row)
    {
        var (section, on, id, _) = row.Place;
        return row is PlannedPage page ? $"{MapsTab.EventLabel(id, page.Event)}, page {page.Page}{(on == map.Id ? "" : $", {work.Text!.MapName(on)}")}"
            : $"{Words.Capital(row.Label)} {work.Translated(section!.Struct, (row.Step == PlanStep.Removed ? work.Game!.Database : _plan.After).Name(section, id))}".TrimEnd();
    }

    private bool DrawList(bool fresh, HashSet<PlanPlace> dropped)
    {
        bool hands = _rows.Exists(row => row.ByHand), changed = false;
        int most = (int)(ImGui.GetContentRegionAvail().Y * MostListed / GridRow);
        if (!ImGui.BeginTable("##places", hands ? 3 : 2, Grid | ImGuiTableFlags.ScrollY, new Vector2(0f, GridTall(Math.Clamp(_rows.Count, 1, Math.Max(1, most)))))) return false;
        ImGui.TableSetupScrollFreeze(0, 1);
        ControlColumn("Name", 1f, stretch: true, weight: 1f);
        TextColumn("Change", Steps.Max(TextWidth));
        if (hands) TextColumn(ByHand, ImGui.GetFrameHeight() + InnerGap + TextWidth("Keep"));
        HeadersRow("plan", _rows, fresh, Order);
        if (fresh) ImGui.SetScrollY(MathF.Max(0f, _rows.IndexOf(_selected!) * GridRow - ImGui.GetWindowHeight() * 0.3f));
        foreach (int at in VisibleRows(_rows.Count))
        {
            var row = _rows[at];
            ImGui.PushID(HashCode.Combine(row.Place.Section?.Chunk, row.Place.Map, row.Place.Id, row.Place.Page));
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            if (RowSelectable("##place", row == _selected, framed: true, overlap: true) || row != _selected && ImGui.IsItemFocused() && ImGui.GetCurrentContext().NavCursorVisible) Select(row);
            ImGui.SameLine(0, 0);
            ImGui.AlignTextToFramePadding();
            TextFitted(row.Step == PlanStep.None ? Gray : TextColor, NameOf(row));
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            TextFitted(row.Step switch { PlanStep.Added => Theme.Added, PlanStep.Changed => Theme.Changed, PlanStep.Removed => Theme.Removed, _ => Gray }, Steps[(int)row.Step]);
            if (hands)
            {
                ImGui.TableNextColumn();
                if (row.ByHand && Keep(row, dropped)) (_selected, changed) = (row, true);
            }
            ImGui.PopID();
        }
        EndGrid();
        return changed;
    }

    private Comparison<Planned>? Order(string column) => column switch
    {
        "Name" => (a, b) => Natural.Compare(NameOf(a), NameOf(b)),
        "Change" => (a, b) => ((int)(a.Step + 3) % 4).CompareTo((int)(b.Step + 3) % 4),
        ByHand => (a, b) => b.ByHand.CompareTo(a.ByHand),
        _ => null,
    };

    private static bool Keep(Planned row, HashSet<PlanPlace> dropped)
    {
        bool gone = row.Step == PlanStep.Removed, keeps = !gone && !dropped.Contains(row.Place);
        ImGui.BeginDisabled(gone);
        bool clicked = ImGui.Checkbox("Keep", ref keeps);
        ImGui.EndDisabled();
        Tip(gone ? "The new settings don't need it anymore."
            : !keeps ? "Tick this to keep what was changed by hand."
            : row.Clashes ? "The new settings would change the same commands, so these stay as they are. Untick this to use the new ones instead."
            : "Untick this to undo what was changed by hand.", disabled: true);
        if (clicked && !keeps) dropped.Add(row.Place);
        else if (clicked) dropped.Remove(row.Place);
        return clicked;
    }

    private void Select(Planned row)
    {
        if (row != _selected) (_hands, _alone.Place) = (row is { ByHand: true, Step: PlanStep.None }, ListPlace.Top);
        _selected = row;
        _facts.Clear();
        (_single, _paired) = (null, false);
        var (before, after) = (work.Text!, _hands ? work.Text! : _after);
        if (row is PlannedPage page)
        {
            var (was, now) = _hands ? (page.Made, page.Now) : row.Step == PlanStep.None ? (null, page.Now) : (page.Now, page.After);
            if (was != null && now != null)
            {
                foreach (var fact in PageFacts.Between(was, now)) _facts.Add((CommandText.Name(fact), fact == PageFact.Other ? "" : before.Value(fact, was), after.Value(fact, now)));
                Pair(was.Commands, now.Commands);
            }
            else if ((was ?? now) is { } only)
            {
                var text = was != null ? before : after;
                _facts.Add(("Conditions", text.PageCondition(only.Condition), ""));
                foreach (var fact in Shown) _facts.Add((CommandText.Name(fact), text.Value(fact, only), ""));
                _single = only.Commands;
            }
        }
        else if (row is PlannedRecord record)
        {
            var db = _plan.After;
            var merge = record.Compared(db, _hands);
            var names = new RecordText((table, id) => work.Translated(table, merge.NameOf(table, id)), db.Encoding, db.Is2003);
            bool both = _hands || row.Step == PlanStep.Changed;
            foreach (var change in merge.Changes.OfType<RecordChange>())
                if (change.Commands is { } commands && both) Pair(commands.Here, commands.There);
                else if (change.Commands != null) _single = row.Step == PlanStep.Removed ? change.Commands.Here : change.Commands.There;
                else _facts.Add(both ? (names.Name(change), names.Value(merge, change, here: true), names.Value(merge, change, here: false)) : (names.Name(change), names.Value(merge, change, here: row.Step == PlanStep.Removed), ""));
            _paired |= both;
        }

        void Pair(EventCommand[] was, EventCommand[] now)
        {
            _paired = true;
            _pair.Show(CommandMerge.Between(was, now), before, after, "", null);
        }
    }

    private bool DrawSelected()
    {
        var row = _selected!;
        ImGui.Spacing();
        string label = row is PlannedPage ? "Open in the Editor" : "Open in the Database";
        float button = ButtonWidth(label), room = ImGui.GetContentRegionAvail().X, start = ImGui.GetCursorPosX();
        ImGui.AlignTextToFramePadding();
        TextFitted(NameOf(row), button + OptionGap);
        ImGui.SameLine(start + room - button);
        ImGui.BeginDisabled(row.Step == PlanStep.Added);
        bool opened = ImGui.Button(label);
        ImGui.EndDisabled();
        Tip("Closes this window without making the changes.");
        if (opened)
            if (row.Place.Section is { } section) work.OpenRecord(section, row.Place.Id);
            else work.Open(new CommandPlace(row.Place.Map, row.Place.Id, row.Place.Page, -1));
        DrawOptions(row);
        const ImGuiWindowFlags still = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
        float half = _paired ? MathF.Floor((ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X) * 0.5f) : 0f;
        ImGui.BeginChild("##before", new Vector2(half, 0f), ImGuiChildFlags.NavFlattened, still);
        DrawSide(before: true);
        ImGui.EndChild();
        if (!_paired) return opened;
        ImGui.SameLine();
        ImGui.BeginChild("##after", Vector2.Zero, ImGuiChildFlags.NavFlattened, still);
        DrawSide(before: false);
        ImGui.EndChild();
        return opened;
    }

    private void DrawOptions(Planned row)
    {
        var options = new OptionRow();
        if (row is { ByHand: true, Step: PlanStep.Changed })
            foreach (var (hands, label) in (ReadOnlySpan<(bool, string)>)[(false, "What OK changes"), (true, "What was changed by hand")])
                if (options.Radio(label, _hands == hands))
                {
                    _hands = hands;
                    Select(row);
                }
        if (!_paired || !_pair.Steps) return;
        options.Place(MathF.Min(_pair.BarWidth(chooses: false), ImGui.GetContentRegionAvail().X));
        _pair.DrawBar(chooses: false);
    }

    private void DrawSide(bool before)
    {
        if (_paired) TextFitted(_hands ? before ? "Without the changes by hand" : "With the changes by hand" : before ? "Before" : "After");
        if (_facts.Count > 0 && BeginFacts("##facts", LabelWidth([.. _facts.Select(fact => fact.Name)])))
        {
            foreach (var (name, was, now) in _facts)
            {
                FactName(name);
                TextFitted(before ? was : now);
            }
            EndFacts();
        }
        if (_paired && _pair.Any) _pair.Draw(before ? "##before_commands" : "##after_commands", before, work, _selected!.Place.Map, battle: false);
        else if (_single != null)
        {
            _alone.Set(_single, _selected!.Step == PlanStep.Removed ? work.Text! : _after, work, _selected.Place.Map);
            _alone.Draw("##commands", work, _selected.Place.Map);
        }
    }
}
