using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class TranslationTab
{
    private void ListFiles(Translation language)
    {
        if (_filesListed) return;
        _filesListed = true;
        _files.Clear();
        _listedVersion = -1;
        _foundFor = ("\0", -1);
        foreach (var (name, po) in work.TryRead($"the translation {language.Code}", language.All, toldOnceFor: language.Folder) ?? [])
        {
            var file = new FileRow { Name = name, Stale = name.EndsWith(".stale.po", StringComparison.OrdinalIgnoreCase) };
            file.Count(po);
            _files.Add(file);
        }
        Total();
    }

    private void Total()
    {
        var counted = _files.Where(f => !f.Stale).ToList();
        int entries = counted.Sum(f => f.Entries), done = counted.Sum(f => f.Done), spare = counted.Sum(f => f.Spare), changed = counted.Sum(f => f.Changed);
        _totals = _files.Count == 0 ? "" : entries + spare == 0 ? "No entries"
            : $"{done} of {entries} entries translated ({(entries == 0 ? 100.0 : done * 100.0 / entries):0.#}%)" + (changed > 0 ? $", {changed} changed" : "")
              + (spare > 0 ? $", {spare} more need none" : "");
    }

    private void Find()
    {
        string query = _search.Trim();
        if (_foundFor == (query, _version) || _language is not { } language) return;
        _foundFor = (query, _version);
        _listedVersion = -1;
        foreach (var file in _files)
            file.Found = query.Length > 0 && language.Po(file.Name) is { } po ? Found(po, query) : 0;
    }

    private int Found(PoFile po, string query) => po.Entries.Count(e => Matches(e, query));

    private bool Matches(PoEntry e, string query) => ListFilter.Matches(query, e.Original, e.Text, Context(e));

    private void DrawFiles(Game game)
    {
        ImGui.Checkbox("Only unfinished", ref work.Settings.TranslationOnlyUnfinished);
        bool searching = _search.Trim().Length > 0;
        bool fresh = _listedVersion != _version || _listedUnfinished != work.Settings.TranslationOnlyUnfinished;
        if (fresh)
        {
            (_listedVersion, _listedUnfinished) = (_version, work.Settings.TranslationOnlyUnfinished);
            _listed.Clear();
            foreach (var file in _files)
            {
                if (work.Settings.TranslationOnlyUnfinished && file.Unfinished <= 0 && file.Name != _file) continue;
                if (searching && file.Found == 0) continue;
                if (file.Label.Length == 0) file.Label = FileLabel(game, file.Name);
                _listed.Add(file);
            }
        }
        if (!ImGui.BeginTable(Id("##tr_file_table", searching ? "found" : ""), searching ? 4 : 3, Grid | ImGuiTableFlags.ScrollY)) return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("File", ImGuiTableColumnFlags.WidthStretch);
        if (searching) TextColumn("Found", TextWidth(_listed.Count == 0 ? "0" : _listed.Max(f => f.Found).ToString()));
        float done = 0f;
        foreach (var file in _files) done = MathF.Max(done, TextWidth(file.DoneText));
        TextColumn("Done", done);
        TextColumn("%", TextWidth("100"));
        HeadersRow("translation_files", _listed, fresh || _filesTyped, FileOrder);
        _filesTyped = false;
        int open = _revealFile ? _listed.FindIndex(f => f.Name == _file) : -1;
        foreach (int i in VisibleRows(_listed.Count, open))
        {
            var file = _listed[i];
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            if (RowSelectable(Id("##file", file.Name), file.Name == _file)) Open(file.Name);
            if (i == open) ImGui.SetScrollHereY(0.5f);
            ImGui.SameLine(0, 0);
            TextFitted(file.Label);
            if (searching)
            {
                ImGui.TableNextColumn();
                TextFitted(file.Found.ToString());
            }
            ImGui.TableNextColumn();
            TextFitted(file.DoneText);
            ImGui.TableNextColumn();
            TextFitted(file.Color, file.Percent);
        }
        _revealFile = false;
        EndGrid();
    }

    private static Comparison<FileRow>? FileOrder(string column) => column switch
    {
        "File" => (a, b) => Natural.Compare(a.Label, b.Label),
        "Found" => (a, b) => a.Found.CompareTo(b.Found),
        "Done" => (a, b) => a.Done.CompareTo(b.Done) is var c and not 0 ? c : a.Entries.CompareTo(b.Entries),
        "%" => (a, b) => a.Share.CompareTo(b.Share),
        _ => null,
    };

    private static string FileLabel(Game game, string name) =>
        KindOf(name) is (FileKind.Map, var id) ? $"{name}  {game.Tree.Name(id)}" : name;

    private static (FileKind Kind, int Id) KindOf(string file)
    {
        if (file.EndsWith(".stale.po", StringComparison.OrdinalIgnoreCase)) return (FileKind.Other, -1);
        if (string.Equals(file, Translation.CommonFile, StringComparison.OrdinalIgnoreCase)) return (FileKind.Common, 0);
        if (string.Equals(file, Translation.BattleFile, StringComparison.OrdinalIgnoreCase)) return (FileKind.Battle, -1);
        if (string.Equals(file, Translation.TreeFile, StringComparison.OrdinalIgnoreCase)) return (FileKind.Tree, -1);
        if (string.Equals(file, Translation.DatabaseFile, StringComparison.OrdinalIgnoreCase)) return (FileKind.Database, -1);
        return file.StartsWith("Map", StringComparison.OrdinalIgnoreCase) && file.Length >= 7 && int.TryParse(file.AsSpan(3, 4), out int id)
            ? (FileKind.Map, id) : (FileKind.Other, -1);
    }

    private void Open(string name)
    {
        if (_po is { Dirty: true }) work.Log.LogWarning($"{_po.File.Name} has unsaved changes; they are kept.");
        _file = name;
        _po = _language?.Po(name);
        _entry = -1;
        _editing = null;
        _version++;
    }

    private bool Shown(PoEntry e) => work.Settings.TranslationShow switch
    {
        "todo" => !e.Done && e.Wanted,
        "untranslated" => e.Wanted && !e.Translated,
        "changed" => e.Fuzzy,
        _ => true,
    };
}
