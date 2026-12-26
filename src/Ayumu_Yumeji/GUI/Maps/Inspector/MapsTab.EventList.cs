using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private void DrawEventList(Map map)
    {
        ImGui.SetNextItemWidth(-(ClearButtonSize + InnerGap));
        InputHint("##event_filter", FittingHint("Filter by name or number", "Filter"), ref _eventFilter);
        ImGui.SameLine(0, InnerGap);
        ClearButton("×##clear_event_filter", "Clear the filter", ref _eventFilter);

        string filter = _eventFilter.Trim();
        bool fresh = false;
        if (_eventRows == null || filter != _eventFilterApplied)
        {
            fresh = true;
            _eventFilterApplied = filter;
            _eventRows = [.. map.Events.Values.Where(e => ListFilter.Matches(filter, e.Id, e.Name))];
            _eventMost = map.Events.Count == 0 ? 0 : map.Events.Keys.Max();
        }
        DrawEventTable(map, _eventRows, fresh, NumberedTable("##event_table", _eventMost), _eventMost);
    }

    private void DrawChosen(Map map)
    {
        bool fresh = _chosenRows.Count != _chosen.Count ||
                     !_chosenRows.TrueForAll(ev => _chosen.ContainsKey(ev.Id) && map.Events.TryGetValue(ev.Id, out var now) && ReferenceEquals(now, ev));
        if (fresh)
        {
            _chosenRows.Clear();
            _chosenRows.AddRange(Chosen(map));
            _chosenMost = _chosenRows.Count == 0 ? 0 : _chosenRows.Max(ev => ev.Id);
        }
        WrappedText(Gray, $"{_chosen.Count} events selected");
        DrawEventTable(map, _chosenRows, fresh, NumberedTable("##chosen_table", _chosenMost), _chosenMost);
    }

    internal static float SquareWidth(params ReadOnlySpan<Map> maps)
    {
        int side = FileLimits.MapSide;
        foreach (var map in maps) side = Math.Max(side, Math.Max(map.Width, map.Height));
        string most = (side - 1).ToString();
        return TextWidth(Id(most, ", ", most));
    }

    private void DrawEventTable(Map map, List<MapEvent> rows, bool fresh, string id, int most)
    {
        if (!ImGui.BeginTable(id, 4, Grid | ImGuiTableFlags.ScrollY)) return;
        ImGui.TableSetupScrollFreeze(0, 1);
        NumberColumn(most);
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch);
        TextColumn("At", SquareWidth(map));
        TextColumn("Pages", TextWidth("00"));
        HeadersRow("map_events", rows, fresh, EventOrder);
        MapEvent? deleted = null;
        foreach (int i in VisibleRows(rows.Count))
        {
            var ev = rows[i];
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            string number = ev.Id.ToString("0000");
            bool chosen = _chosen.ContainsKey(ev.Id), picked = RowSelectable(Id("##ev", number), chosen), onto = ShiftedOnto(), enter = EnterOnItem();
            if (picked || onto) ClickRow(rows, i, onto);
            else if (enter && ev.Id != _selected)
            {
                if (chosen) SetSelected(ev.Id);
                else Choose(ev.Id);
                CenterOn(ev);
            }
            if (DoubleClicked() || enter) _tabAsked = EventTab;
            if (DeleteOnItem()) deleted = ev;
            ImGui.SameLine(0, 0);
            TextFitted(number);
            ImGui.TableNextColumn(); TextFitted(ev.Name);
            ImGui.TableNextColumn(); TextFitted(Id(ev.X.ToString(), ", ", ev.Y.ToString()));
            ImGui.TableNextColumn(); TextFitted(ev.Pages.Count.ToString());
        }
        EndGrid();
        var io = ImGui.GetIO();
        if (deleted != null && map.Events.ContainsKey(deleted.Id)) DeleteEvents(map, _chosen.ContainsKey(deleted.Id) ? Chosen(map) : [deleted]);
        else if (io.KeyCtrl && !io.WantTextInput && ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows) && !AnyPopup)
        {
            if (!ImGui.IsKeyPressed(ImGuiKey.A, false)) ClipKeys(map, null);
            else
            {
                _chosen.Clear();
                foreach (var ev in rows) _chosen[ev.Id] = null;
                KeepSelected();
            }
        }
    }

    private static Comparison<MapEvent>? EventOrder(string column) => column switch
    {
        "No." => (a, b) => a.Id.CompareTo(b.Id),
        "Name" => (a, b) => Natural.Compare(a.Name, b.Name),
        "At" => (a, b) => a.X.CompareTo(b.X) is var c and not 0 ? c : a.Y.CompareTo(b.Y),
        "Pages" => (a, b) => a.Pages.Count.CompareTo(b.Pages.Count),
        _ => null,
    };

    private void ClickRow(List<MapEvent> rows, int row, bool extend)
    {
        var ev = rows[row];
        var io = ImGui.GetIO();
        if (extend || io.KeyShift)
        {
            int from = rows.FindIndex(e => e.Id == _eventAnchor);
            if (from < 0) (from, _eventAnchor) = (row, ev.Id);
            _chosen.Clear();
            for (int i = Math.Min(from, row); i <= Math.Max(from, row); i++) _chosen[rows[i].Id] = null;
            SetSelected(ev.Id);
        }
        else if (!io.KeyCtrl) Choose(ev.Id);
        else if (!Toggle(ev.Id)) return;
        CenterOn(ev);
    }
}
