using System.Numerics;
using System.Text;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class TranslationTab
{
    private void DrawEntries()
    {
        if (_po is not { } po)
        {
            ColoredText(Gray, "Pick a file on the left.");
            return;
        }
        DrawEntryBar(po);
        bool fresh = ListEntries(po);
        float total = ImGui.GetContentRegionAvail().Y;
        if (_editorHeight <= 0f) _editorHeight = MathF.Max(Em(11f), total * 0.38f);
        var height = PaneSize.Of(_editorHeight, Em(9f), total - Em(7f));
        if (ImGui.BeginTable("##tr_entry_table", 3, Grid | ImGuiTableFlags.ScrollY, new Vector2(0, total - height.Shown - 6f - ImGui.GetStyle().ItemSpacing.Y))) DrawEntryRows(po, fresh);
        if (Splitter("##tr_editor_split", new Vector2(ImGui.GetContentRegionAvail().X, 6f), sideBySide: false, wholeLine: false) is var moved and not 0f) _editorHeight = height.Moved(-moved);
        DrawEditor(po);
    }

    private void DrawEntryBar(PoFile po)
    {
        var bar = new OptionRow();
        bar.Place(TextWidth("Show") + ImGui.GetStyle().ItemSpacing.X + ComboWidth(ShowNames));
        InlineLabel("Show");
        Pick("##tr_show", ref work.Settings.TranslationShow, ShowNames, ShowKeys, ComboWidth(ShowNames));
        bar.Place(Glyphs.Width("Save file", Glyph.Save));
        ImGui.BeginDisabled(!po.Dirty || work.ReadOnly);
        if (Glyphs.Button("Save file", Glyph.Save, filled: true) || SavePressed() && po.Dirty) work.TranslationEdits.Save(po);
        ImGui.EndDisabled();
        Tip(work.ReadOnly ? "The game is open read-only." : "Saves this file's changed entries and keeps the original file as a backup.", disabled: true);
        if (_stateFor != (po, po.Dirty, po.Done))
        {
            _stateFor = (po, po.Dirty, po.Done);
            int spare = po.Entries.Count - po.Wanted, changed = po.Entries.Count(e => e.Fuzzy);
            _state = po.Dirty ? "Unsaved changes"
                : $"{po.Done} of {po.Wanted} translated" + (changed > 0 ? $", {changed} changed" : "") + (spare > 0 ? $", {spare} need none" : "");
        }
        bar.Place(TextWidth(_state));
        ImGui.AlignTextToFramePadding();
        ColoredText(po.Dirty ? Yellow : Gray, _state);
    }

    private bool ListEntries(PoFile po)
    {
        string query = _search.Trim();
        var key = (_file, query, work.Settings.TranslationShow, _version);
        if (key == _rowsFor) return false;
        _rowsFor = key;
        _rows.Clear();
        for (int i = 0; i < po.Entries.Count; i++)
        {
            var e = po.Entries[i];
            if (i != _entry && (!Shown(e) || query.Length > 0 && !Matches(e, query))) continue;
            _rows.Add(i);
        }
        return true;
    }

    private void DrawEntryRows(PoFile po, bool fresh)
    {
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Where", ImGuiTableColumnFlags.WidthFixed, Em(11f));
        ImGui.TableSetupColumn("Original", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Translation", ImGuiTableColumnFlags.WidthStretch);
        HeadersRow(EntrySort, _rows, fresh || _entriesTyped, column => EntryOrder(po, column));
        _entriesTyped = false;
        int open = _reveal ? _rows.IndexOf(_entry) : -1;
        foreach (int r in VisibleRows(_rows.Count, open))
        {
            int i = _rows[r];
            var e = po.Entries[i];
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.PushID(i);
            if (RowSelectable("##entry", i == _entry)) _entry = i;
            if (r == open) ImGui.SetScrollHereY(0.5f);
            ImGui.SameLine(0, 0);
            TextFitted(Where(e, _file));
            ImGui.PopID();
            ImGui.TableNextColumn();
            TextFitted(OneLine(e.Original));
            ImGui.TableNextColumn();
            if (e.Translated) TextFitted(e.Fuzzy ? Yellow : TextColor, OneLine(e.Text));
            else TextFitted(PrefixGray, e.Wanted ? "-" : "needs none");
        }
        _reveal = false;
        EndGrid();
    }

    private Comparison<int>? EntryOrder(PoFile po, string column) => column switch
    {
        "Where" => ByText(po.Entries.Count, i => Where(po.Entries[i], po.File.Name)),
        "Original" => (a, b) => Natural.Compare(po.Entries[a].Original, po.Entries[b].Original),
        "Translation" => (a, b) => Natural.Compare(Translated(po.Entries[a]), Translated(po.Entries[b])),
        _ => null,
    };

    private static string Translated(PoEntry e) => e.Translated ? e.Text : "";

    private string Where(PoEntry e, string file)
    {
        var (ev, page, line) = e.Place;
        string more = e.Places.Count > 1 ? $" +{e.Places.Count - 1}" : "";
        if (e.Command == 0) return Context(e) + (ev > 0 ? $" {(KindOf(file).Kind == FileKind.Tree ? TreeMap(ev) : ev)}" : "") + more;
        return KindOf(file).Kind == FileKind.Map ? $"EV{ev:0000} p{page} l{line}{more}" : page > 0 ? $"{ev:0000} p{page} l{line}{more}" : $"{ev:0000} l{line}{more}";
    }

    private static int[] Guides(PoEntry e) => e.Command switch
    {
        Cmd.ShowMessage => TextGuides.Message,
        Cmd.ShowChoice => TextGuides.Choice,
        _ => e.Context is "items.description" or "skills.description" ? TextGuides.Description : [],
    };

    private bool Faced(PoEntry e)
    {
        if (e.Command is not (Cmd.ShowMessage or Cmd.ShowChoice)) return false;
        var game = work.Game!;
        var (kind, mapId) = KindOf(_file);
        var map = kind == FileKind.Map ? LcfIO.Readable(() => game.LoadMap(mapId)) : null;
        foreach (var (id, page, line) in e.Places)
        {
            var commands = kind switch
            {
                FileKind.Map => map?.Events.GetValueOrDefault(id)?.Page(page)?.Commands,
                FileKind.Common => game.Database.CommonEvents.GetValueOrDefault(id)?.Commands,
                FileKind.Battle => DatabaseView.TroopPage(game.Database.Record(DbSections.Troops, id), page),
                _ => null,
            };
            if (commands != null && line > 0 && line <= commands.Length && GameText.FaceShown(commands, line - 1)) return true;
        }
        return false;
    }

    private (string Note, bool Warns) LineNote(PoEntry e, int[] guides, Encoding font)
    {
        var boxes = e.Command is Cmd.ShowMessage or Cmd.ShowChoice ? GameText.Boxes(_edit) : [[.. _edit.Split('\n')]];
        for (int b = 0; b < boxes.Count && guides.Length > 0; b++)
        {
            int[] columns = e.Command == Cmd.ShowChoice && b < boxes.Count - 1 ? TextGuides.Message : guides;
            bool face = columns.Length == 2 && _faced;
            int limit = columns[face || columns.Length == 1 ? 0 : 1];
            for (int i = 0; i < boxes[b].Count; i++)
                if (GameText.Width(boxes[b][i], font) > limit)
                    return ($"{(boxes.Count > 1 ? $"Box {b + 1}, line" : "Line")} {i + 1} runs past column {limit}{(face ? ", the limit with a face" : "")}.", true);
        }
        if (e.Command == Cmd.ShowMessage && boxes.Count > 1)
        {
            int over = boxes.FindIndex(box => box.Count > GameText.BoxLines);
            return over >= 0 ? ($"Box {over + 1} has {boxes[over].Count} lines; a message box fits four.", true)
                : ($"Message boxes of {string.Join(" + ", boxes.Select(box => box.Count))} lines", false);
        }
        int originalLines = 1 + e.Original.AsSpan().Count('\n'), textLines = _edit.Length == 0 || boxes.Count == 0 ? 0 : boxes[^1].Count;
        return textLines > originalLines && e.Context == null ? ($"{textLines} lines; the original has {originalLines}, and a message box fits four.", true)
            : ($"{originalLines} {(originalLines == 1 ? "line" : "lines")} in the original", false);
    }

    private int TreeMap(int position)
    {
        var tree = work.Game!.Tree;
        var now = (work.GameVersion, tree.Edits);
        if (_treeMapsFor != now) (_treeMapsFor, _treeMaps) = (now, [.. tree.Maps.Keys]);
        return _treeMaps.ElementAtOrDefault(position - 1);
    }

    private string Context(PoEntry e)
    {
        if (e.Command != 0) return CommandEdit.Name(e.Command);
        string[] part = e.Context?.Split('.') ?? [];
        if (part.Length == 2 && DbSections.All.FirstOrDefault(s => s.Key == part[0]) is { } section)
            return $"{section.Label}: {LcfSchema.Struct(section.Struct).Field(part[1])?.LabelFor(work.Game!.Database.Is2003) ?? part[1]}";
        return e.Context ?? "Map name";
    }

    private static string OneLine(string text) => text.Contains('\n') ? text.Replace("\n", " / ") : text;

    private readonly record struct Spot(string Label, Action Open);

    private List<Spot> Spots(PoEntry e)
    {
        var spots = new List<Spot>();
        var (kind, map) = KindOf(_file);
        var db = work.Game!.Database;
        string[] part = e.Context?.Split('.') ?? [];
        var section = part.Length == 2 ? DbSections.All.FirstOrDefault(s => s.Key == part[0]) : null;
        foreach (var (id, page, line) in e.Places)
            switch (kind)
            {
                case FileKind.Map:
                    spots.Add(new($"EV{id:0000} page {page}, line {line}", () => work.OpenMap(new MapTarget(map, -1, -1, id, page, line - 1))));
                    break;
                case FileKind.Common:
                    spots.Add(new($"Common event {work.Label(id, db.CommonEventName(id))}, line {line}", () => work.OpenRecord(DbSections.CommonEvents, id)));
                    break;
                case FileKind.Battle:
                    spots.Add(new($"Troop {work.Label(id, db.Name(DbSections.Troops, id))}, page {page}, line {line}", () => work.OpenRecord(DbSections.Troops, id)));
                    break;
                case FileKind.Tree when TreeMap(id) is > 0 and int mapId:
                    spots.Add(new($"Map {work.Label(mapId, work.Game!.Tree.Name(mapId))}", () => work.OpenMap(new MapTarget(mapId, -1, -1))));
                    break;
                case FileKind.Database when section is { IsTable: true }:
                    spots.Add(new($"{section.Label} {work.Label(id, db.Name(section, id))}", () => work.OpenRecord(section, id)));
                    break;
            }
        if (kind == FileKind.Database && section is { IsTable: false }) spots.Add(new(section.Label, () => work.OpenRecord(section, 1)));
        return spots;
    }
}
