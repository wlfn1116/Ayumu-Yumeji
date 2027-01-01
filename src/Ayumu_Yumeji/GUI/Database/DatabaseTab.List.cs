using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private int _newCount;

    private long Value(SaveFile save, int id) =>
        _section == DbSections.Switches ? save.Switch(id) ? 1 : 0 : _section == DbSections.Variables ? save.Variable(id) : save.ItemCount(id);

    private Comparison<int>? RecordOrder(string column, RecordNames names, SaveFile? save, NeedKind? kind, PageOverlay pages) => column switch
    {
        "No." => (a, b) => a.CompareTo(b),
        "Name" => (a, b) => Natural.Compare(names.Name(a), names.Name(b)),
        "In save" when save != null => (a, b) => Value(save, a).CompareTo(Value(save, b)),
        "Conditions" when kind != null => (a, b) => pages.Value(kind.Value, a).CompareTo(pages.Value(kind.Value, b)),
        _ => null,
    };

    private const float WidestPage = 58f, Split = 6f;

    private void DrawList(Database db)
    {
        var save = HasValues(_section) ? work.Save : null;
        var kind = ConditionValue.Kind(_section);
        DrawListFilter(save != null);
        var names = work.Records(_section);
        bool fresh = RefreshRows(db, names, save, kind);
        string key = _section.Key;
        int picked = _picked.GetValueOrDefault(key);
        if ((picked < 1 || !db.Table(_section).ContainsKey(picked)) && _rows.Count > 0)
        {
            int gone = picked;
            _picked[key] = picked = _rows.Where(id => id < gone).DefaultIfEmpty(_rows[0]).Max();
            _scrollToPicked = true;
        }
        StepRecord(ref picked);
        if (_chosenIn != _section || !_chosen.All(db.Table(_section).ContainsKey))
        {
            _chosen.Clear();
            (_chosenIn, _anchor) = (_section, picked);
        }
        if (fresh) _chosen.IntersectWith(_rows);
        picked = Chosen(picked);
        bool free = !ImGui.GetIO().WantTextInput && !AnyPopup;
        bool keys = ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows) && ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows) && free;
        keys |= DrawRecords(names, save, kind, fresh, ref picked) && free;
        DrawRecordTools(db, picked, keys);
        DrawMaximum(db);
    }

    private void DrawListFilter(bool values)
    {
        var style = ImGui.GetStyle();
        string key = _section.Key, filter = _filters.GetValueOrDefault(key, "");
        float clear = ClearButtonSize + style.ItemInnerSpacing.X, only = values ? OptionRow.ControlWidth("Only set", null) + style.ItemSpacing.X : 0f;
        ImGui.SetNextItemWidth(-(clear + only));
        if (InputHint("##db_filter", FittingHint("Filter by name or number", "Filter"), ref filter)) _filters[key] = filter;
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        if (ClearButton("×##clear_db_filter", "Clear the filter", ref filter)) _filters[key] = filter;
        if (values)
        {
            ImGui.SameLine();
            ImGui.Checkbox("Only set", ref _onlySet);
            Tip("Lists only switches that are on, variables that aren't 0, and items held in the open save.");
        }
    }

    private bool RefreshRows(Database db, RecordNames names, SaveFile? save, NeedKind? kind)
    {
        string text = _filters.GetValueOrDefault(_section.Key, "").Trim();
        bool editing = ImGui.IsAnyItemActive(), only = _onlySet && save != null;
        var listed = (_section, text, only, ShownVersion(db),
                      editing ? _rowsFor.Save : save != null ? work.SaveVersion : 0, editing ? _rowsFor.Pages : kind != null ? work.Pages : null);
        if (listed == _rowsFor) return false;
        if (_section == _rowsFor.Section && (text, only) != (_rowsFor.Filter, _rowsFor.OnlySet))
            (_scrollToTop, _scrollToPicked) = (text.Length > 0 || only, text.Length == 0 && !only);
        _rowsFor = listed;
        _rows.Clear();
        foreach (int id in db.Table(_section).Keys)
        {
            if (id < 1 || id > names.Count) continue;
            if (text.Length > 0 && !ListFilter.Matches(text, id, names.Name(id), db.Name(_section, id))) continue;
            if (only && Value(save!, id) == 0) continue;
            _rows.Add(id);
        }
        return true;
    }

    private void StepRecord(ref int picked)
    {
        int step = ImGui.IsKeyPressed(ImGuiKey.F5) ? 1 : ImGui.IsKeyPressed(ImGuiKey.F4) ? -1 : 0;
        if (step == 0 || _rows.Count == 0 || AnyPopup) return;
        int at = _rows.IndexOf(picked);
        int to = at < 0 ? (step > 0 ? 0 : _rows.Count - 1) : Math.Clamp(at + step, 0, _rows.Count - 1);
        if (to == at) return;
        _picked[_section.Key] = picked = _rows[to];
        (_focusPicked, _anchor) = (true, picked);
        _chosen.Clear();
    }

    private bool DrawRecords(RecordNames names, SaveFile? save, NeedKind? kind, bool fresh, ref int picked)
    {
        bool framed = save != null || kind != null;
        float footer = ImGui.GetFrameHeightWithSpacing() * 2f;
        int columns = 2 + (save != null ? 1 : 0) + (kind != null ? 1 : 0);
        if (!ImGui.BeginTable(NumberedTable(Id("##db_", _section.Key), names.Count), columns, Grid | ImGuiTableFlags.ScrollY, new Vector2(0f, -footer))) return false;
        ImGui.TableSetupScrollFreeze(0, 1);
        NumberColumn(names.Count);
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch);
        if (save != null) ControlColumn("In save", SaveWidth);
        if (kind != null) ControlColumn("Conditions", ConditionWidth(kind.Value));
        HeadersRow("database", _rows, fresh, column => RecordOrder(column, names, save, kind, work.Pages));
        float row = framed ? GridRow : GridTextRow;
        if (_scrollToTop) ImGui.SetScrollY(0f);
        else if (_scrollToPicked && _rows.IndexOf(picked) is >= 0 and var at) ImGui.SetScrollY(MathF.Max(0f, at * row - ImGui.GetWindowHeight() * 0.3f));
        (_scrollToTop, _scrollToPicked) = (false, false);
        foreach (int i in VisibleRows(_rows.Count, row, _focusPicked ? _rows.IndexOf(picked) : -1))
        {
            int id = _rows[i];
            ImGui.PushID(id);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            DrawRecordNumber(id, framed, ref picked);
            ImGui.TableNextColumn();
            if (framed) ImGui.AlignTextToFramePadding();
            TextFitted(names.Name(id));
            if (save != null)
            {
                ImGui.TableNextColumn();
                DrawValue(save, id);
            }
            if (kind != null)
            {
                ImGui.TableNextColumn();
                ConditionValue.Draw(work, kind.Value, id);
            }
            ImGui.PopID();
        }
        bool focused = ImGui.IsWindowFocused();
        EndGrid();
        return focused;
    }

    private void DrawRecordNumber(int id, bool framed, ref int picked)
    {
        bool clicked = RowSelectable(id.ToString("0000"), _chosen.Count > 0 ? _chosen.Contains(id) : id == picked, framed: framed, overlap: true), onto = ShiftedOnto();
        if (clicked || onto) picked = ClickRecord(id, onto);
        if (_focusPicked && id == picked)
        {
            _focusPicked = false;
            ImGuiP.FocusItem();
        }
        if (!ImGui.IsItemHovered() || !ImGui.IsMouseReleased(ImGuiMouseButton.Right)) return;
        if (!_chosen.Contains(id))
        {
            _chosen.Clear();
            _anchor = id;
        }
        (_picked[_section.Key], picked, _openRecordMenu) = (id, id, true);
    }

    private void DrawMaximum(Database db)
    {
        int count = db.Count(_section);
        ImGui.BeginDisabled(work.ReadOnly);
        bool resizing = ImGui.Button("Maximum number...", new Vector2(Fill, 0f));
        ImGui.EndDisabled();
        if (work.ReadOnly) Tip("The game is open read-only.", disabled: true);
        if (resizing)
        {
            _newCount = count;
            ImGui.OpenPopup("Maximum number");
        }
        if (!BeginDialog("Maximum number")) return;
        CountBox(_section.Label, ref _newCount);
        _newCount = Math.Clamp(_newCount, 1, Math.Max(count, DbSections.Most(_section)));
        if (_newCount < count)
            ColoredText(Yellow, count == _newCount + 1 ? $"Record {count} is deleted." : $"Records {_newCount + 1} to {count} are deleted.");
        if (DialogButtons(ready: _newCount != count && !work.ReadOnly)) db.Resize(_section, _newCount);
        ImGui.EndPopup();
    }

    private static void CountBox(string label, ref int value)
    {
        InlineLabel(label);
        ImGui.SetNextItemWidth(MathF.Max(NumberWidth, DialogButton.X * 2f - TextWidth(label)));
        if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
        WholeNumber("##count", ref value);
    }

    private enum RecordTool { None, Copy, Paste, Clear }

    private int ClickRecord(int id, bool extend)
    {
        var io = ImGui.GetIO();
        int was = _picked.GetValueOrDefault(_section.Key);
        if ((extend || io.KeyShift) && _rows.IndexOf(_anchor) is >= 0 and var from && _rows.IndexOf(id) is >= 0 and var to)
        {
            _chosen.Clear();
            for (int row = Math.Min(from, to); row <= Math.Max(from, to); row++) _chosen.Add(_rows[row]);
        }
        else if (io.KeyCtrl)
        {
            if (_chosen.Count == 0 && _rows.Contains(was)) _chosen.Add(was);
            if (!_chosen.Remove(id)) _chosen.Add(id);
            _anchor = id;
        }
        else
        {
            _chosen.Clear();
            _anchor = id;
        }
        return Chosen(id);
    }

    private int Chosen(int picked)
    {
        if (_chosen.Count == 1)
        {
            picked = _chosen.First();
            _chosen.Clear();
        }
        else if (_chosen.Count > 1 && !_chosen.Contains(picked)) picked = _rows.FirstOrDefault(_chosen.Contains, _chosen.Min());
        return _picked[_section.Key] = picked;
    }

    private IEnumerable<int> Selected(int picked) => _chosen.Count > 0 ? _chosen.Order() : [picked];

    private RecordClip? Pasteable() => Clips.Held(RecordClip.Kind, RecordClip.Of) is { } clip && clip.Section == _section ? clip : null;

    private void DrawRecordTools(Database db, int picked, bool keys)
    {
        var io = ImGui.GetIO();
        var table = db.Table(_section);
        var source = Pasteable();
        bool any = table.ContainsKey(picked), held = source != null;
        var tool = RecordTool.None;
        if (keys && any)
        {
            if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.A, false)) _chosen.UnionWith(_rows);
            else if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.C, false)) tool = RecordTool.Copy;
            else if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.V, false)) tool = RecordTool.Paste;
            else if (ImGui.IsKeyPressed(ImGuiKey.Delete, false)) tool = RecordTool.Clear;
        }

        float inner = InnerGap, third = MathF.Floor((ImGui.GetContentRegionAvail().X - inner * 2f) / 3f);
        ImGui.BeginDisabled(!any);
        if (Glyphs.Button("Copy", Glyph.Copy, width: third)) tool = RecordTool.Copy;
        Tip("Copies the selected records. Ctrl+click or Shift+click records to select several, or press Ctrl+A for all. Ctrl+C", disabled: true);
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(!any || !held || work.ReadOnly);
        if (Glyphs.Button("Paste", Glyph.Paste, width: third)) tool = RecordTool.Paste;
        Tip("Replaces the selected record, or the first of the selected ones, with the copied one. Several copied records replace the ones that follow too, " +
            "adding records at the end if needed. Records copied in another copy of the program paste here too. Ctrl+V", disabled: true);
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(!any || work.ReadOnly);
        if (Glyphs.Button("Clear", Glyph.Clear, width: Fill)) tool = RecordTool.Clear;
        Tip("Resets every field of the selected records to a new record's defaults. Del", disabled: true);
        ImGui.EndDisabled();

        OpenAsked("##record_menu", ref _openRecordMenu);
        if (ImGui.BeginPopup("##record_menu"))
        {
            if (MenuItem("Copy", "Ctrl+C", false, any)) tool = RecordTool.Copy;
            if (MenuItem("Paste", "Ctrl+V", false, any && held && !work.ReadOnly)) tool = RecordTool.Paste;
            if (MenuItem("Clear", "Del", false, any && !work.ReadOnly)) tool = RecordTool.Clear;
            ImGui.EndPopup();
        }

        if (tool == RecordTool.Copy) CopyRecords(db, picked);
        else if (tool == RecordTool.Paste && !work.ReadOnly && source != null && work.Game is { } game) PasteRecords(game, db, Selected(picked).First(), source);
        else if (tool == RecordTool.Clear && any && !work.ReadOnly) db.Clear(_section, Selected(picked));
    }

    private static ChunkList Copy(ChunkList record)
    {
        var copy = new ChunkList();
        foreach (var field in record) copy.Add(new Chunk(field.Id, field.Data.ToArray()));
        return copy;
    }

    private void CopyRecords(Database db, int picked)
    {
        var table = db.Table(_section);
        var records = new List<ChunkList>();
        foreach (int id in Selected(picked))
            if (table.TryGetValue(id, out var record)) records.Add(record);
        if (records.Count > 0) Clips.Put(new RecordClip(_section, db.Encoding.CodePage, db.Is2003, records).ToClip());
    }

    private void PasteRecords(Game game, Database db, int first, RecordClip clip)
    {
        if (work.Unpacked(game, "records", clip.For, out var lost, out var lacks) is not { } records) return;
        var table = db.Table(_section);
        int last = Math.Min(first + records.Count, Math.Max(db.Count(_section), DbSections.Most(_section)) + 1);
        if (_section == DbSections.States && first == BlankRecord.Fallen) BlankRecord.StoreUsualDefaults(records[0]);
        for (int id = first; id < last; id++) table[id] = records[id - first];
        db.Touch(_section);
        _chosen.Clear();
        if (last - first > 1) _chosen.UnionWith(Enumerable.Range(first, last - first));
        (_picked[_section.Key], _anchor) = (first, first);
        work.LogPasted(records.Count == 1 ? "record" : "records", lost, lacks);
        if (last - first < records.Count) work.Log.LogWarning($"Only {last - first} of the {records.Count} copied records {(last - first == 1 ? "was" : "were")} pasted, because this list ends at {last - 1:0000}.");
    }
}
