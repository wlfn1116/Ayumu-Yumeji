using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class TranslationTab
{
    private void DrawEditor(PoFile po)
    {
        ImGui.BeginChild("##tr_editor", new Vector2(0, 0));
        if (_entry < 0 || _entry >= po.Entries.Count)
        {
            ColoredText(Gray, "Pick an entry to translate it.");
            ImGui.EndChild();
            return;
        }
        var e = po.Entries[_entry];
        if (_editFor != _entry)
        {
            _editFor = _entry;
            _edit = e.Text;
            _faced = Faced(e);
            _linesFor = (-1, "");
        }
        var spacing = ImGui.GetStyle().ItemSpacing;
        var wanted = (e, work.GameVersion, work.TranslationVersion, ImGui.GetFontSize());
        if (_spotsFor != wanted)
        {
            (_spotsFor, _spots) = (wanted, Spots(e));
            _spotWidths = [.. _spots.Select(s => ButtonWidth(s.Label))];
        }
        int spotLines = _spots.Count == 0 ? 0 : Math.Min(3, OptionRow.Lines(_spotWidths, spacing.X));
        float spotHeight = spotLines * ImGui.GetFrameHeight() + Math.Max(0, spotLines - 1) * spacing.Y;
        int rows = OptionRow.Lines([ButtonWidth("Copy original"), ButtonWidth("Next untranslated"), OptionRow.ControlWidth("Changed", null), TextWidth(_lines)], spacing.X);
        float boxes = MathF.Max(60f, ImGui.GetContentRegionAvail().Y - ImGui.GetTextLineHeightWithSpacing() * 2f - (spotLines == 0 ? 0f : spotHeight + spacing.Y) - rows * ImGui.GetFrameHeightWithSpacing());

        TextFitted(Gray, Context(e));
        if (spotLines > 0) DrawSpots(spotHeight);
        int[] guides = Guides(e);
        bool next = DrawTexts(po, e, guides, boxes) | DrawEntryButtons(po, e, guides);
        ImGui.EndChild();
        if (next && Next()) _focusText = true;
    }

    private void SetText(PoFile po, PoEntry e, string text)
    {
        _edit = text;
        e.SetText(text);
        Edited(po);
    }

    private void DrawSpots(float height)
    {
        ImGui.BeginChild("##tr_spots", new Vector2(0, height));
        var row = new OptionRow(ImGui.GetStyle().ItemSpacing.X);
        for (int i = 0; i < _spots.Count; i++)
        {
            row.Place(_spotWidths[i]);
            ImGui.PushID(i);
            if (ImGui.Button(_spots[i].Label)) _spots[i].Open();
            ImGui.PopID();
        }
        ImGui.EndChild();
    }

    private static void ReadOnlyText(string id, string text, int[] guides, Vector2 size)
    {
        var shown = TextGuides.Begin(text, guides);
        InputLines(id, ref text, size, ImGuiInputTextFlags.ReadOnly);
        shown.End(id);
        ImGui.SameLine();
    }

    private bool DrawTexts(PoFile po, PoEntry e, int[] guides, float height)
    {
        bool previous = e.Fuzzy && e.Previous.Length > 0;
        string[] heads = previous ? ["Previous original", "Original", "Translation"] : ["Original", "Translation"];
        float gap = ImGui.GetStyle().ItemSpacing.X, part = (ImGui.GetContentRegionAvail().X - gap * (heads.Length - 1)) / heads.Length, left = ImGui.GetCursorPosX();
        for (int i = 0; i < heads.Length; i++)
        {
            if (i > 0) ImGui.SameLine(0, 0);
            ImGui.SetCursorPosX(left + (part + gap) * i);
            ColoredText(Gray, heads[i]);
        }
        var size = new Vector2(part, height);
        if (previous) ReadOnlyText("##tr_previous", e.Previous, guides, size);
        ReadOnlyText("##tr_original", e.Original, guides, size);
        if (_focusText) ImGui.SetKeyboardFocusHere();
        _focusText = false;
        var textGuides = TextGuides.Begin(_edit, guides);
        bool typed = InputLines("##tr_text", ref _edit, size, work.ReadOnly ? ImGuiInputTextFlags.ReadOnly : ImGuiInputTextFlags.None);
        textGuides.End("##tr_text");
        if (typed) SetText(po, e, _edit);
        // ImGui puts the old text back on Escape. Keep what was typed instead.
        if (!work.ReadOnly && ImGui.IsItemDeactivated() && ImGui.IsKeyPressed(ImGuiKey.Escape, false) && _edit != _kept) SetText(po, e, _kept);
        else if (ImGui.IsItemActive()) _kept = _edit;
        return ImGui.IsItemDeactivated() && ImGui.GetIO().KeyCtrl && EnterKey();
    }

    private bool DrawEntryButtons(PoFile po, PoEntry e, int[] guides)
    {
        var buttons = new OptionRow(ImGui.GetStyle().ItemSpacing.X);
        buttons.Place(ButtonWidth("Copy original"));
        ImGui.BeginDisabled(work.ReadOnly);
        bool copyOriginal = ImGui.Button("Copy original");
        ImGui.EndDisabled();
        if (copyOriginal) SetText(po, e, e.Original);
        if (HelpHovered()) ImGui.SetTooltip("Copies the original text into the translation, useful for lines with only control codes.");
        buttons.Place(ButtonWidth("Next untranslated"));
        bool next = ImGui.Button("Next untranslated");
        Tip("Goes to the next untranslated or changed entry in the files listed, and starts typing there. Ctrl+Enter in the translation box does the same.");
        buttons.Place(OptionRow.ControlWidth("Changed", null));
        bool changed = e.Fuzzy;
        ImGui.BeginDisabled(work.ReadOnly);
        if (ImGui.Checkbox("Changed", ref changed))
        {
            e.SetChanged(changed);
            Edited(po);
        }
        ImGui.EndDisabled();
        Tip("The original changed since this was translated. Untick it once the translation fits. Editing the text unticks it too.", disabled: true);
        if (_linesFor != (_entry, _edit))
        {
            _linesFor = (_entry, _edit);
            (_lines, _linesWarn) = LineNote(e, guides);
        }
        buttons.Place(TextWidth(_lines));
        ImGui.AlignTextToFramePadding();
        TextFitted(_linesWarn ? Yellow : Gray, _lines);
        return next;
    }

    private void Edited(PoFile po)
    {
        (_filesTyped, _entriesTyped) = (true, true);
        _edited.Add(po);
        po.Forget();
        _spotsFor = default;
        if (_files.Find(f => f.Name == po.File.Name) is { } file)
        {
            file.Count(po);
            if (_search.Trim() is { Length: > 0 } query) file.Found = Found(po, query);
        }
        Total();
    }

    private bool Next()
    {
        if (_listed.Count == 0 || _language == null) return false;
        string query = _search.Trim();
        int start = Math.Max(0, _listed.FindIndex(f => f.Name == _file));
        for (int step = 0; step <= _listed.Count; step++)
        {
            var row = _listed[(start + step) % _listed.Count];
            bool current = row.Name == _file;
            if (row.Unfinished <= 0) continue;
            var po = current && _po != null ? _po : _language.Po(row.Name);
            if (po == null) continue;
            var order = Sorted(EntrySort, po.Entries.Count, column => EntryOrder(po, column));
            int at = current ? order.IndexOf(_entry) : -1;
            int from = current && step == 0 ? at + 1 : 0, to = current && step == _listed.Count ? Math.Min(at + 1, order.Count) : order.Count;
            for (int p = from; p < to; p++)
            {
                int i = order[p];
                var e = po.Entries[i];
                if (!e.Wanted || e.Done || query.Length > 0 && !Matches(e, query)) continue;
                if (!current) Open(row.Name);
                (_entry, _reveal, _revealFile) = (i, true, true);
                _version++;
                return true;
            }
        }
        return false;
    }

    private void Save(PoFile po, bool force = false)
    {
        if (work.ReadOnly) return;
        work.TrySave($"save {po.File.Name}", force, () =>
        {
            po.Save(force);
            work.Log.Log($"Saved {po.File.Name}: {po.Done} of {po.Wanted} entries translated.");
            _files.Find(f => f.Name == po.File.Name)?.Count(po);
            Total();
            _version++;
            _gameVersion = -1;
            work.TranslationChanged();
        }, () =>
        {
            if (_edited.Contains(po)) Save(po, force: true);
        }, backed: false);
    }
}
