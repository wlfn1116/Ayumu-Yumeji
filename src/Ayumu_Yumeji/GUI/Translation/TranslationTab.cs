using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class TranslationTab(Workspace work) : ITab
{
    public string Title => "Translation";

    private readonly HashSet<PoFile> _edited = [];
    private List<string> _folders = [];
    private int _gameVersion = -1;
    private Translation? _language;
    private readonly List<FileRow> _files = [];
    private readonly List<FileRow> _listed = [];
    private bool _filesListed, _listedUnfinished, _reveal, _revealFile;
    private (string Query, int Version) _foundFor = ("\0", -1);
    private int _listedVersion = -1;
    private string _totals = "";
    private string _file = "";
    private PoFile? _po;
    private (Translation? Language, int Rereads) _rereadsOf;
    private string _search = "";
    private readonly List<int> _rows = [];
    private (string File, string Search, string Show, int Version) _rowsFor = ("\0", "", "", -1);
    private int _entry = -1;
    private bool _filesTyped, _entriesTyped;
    private string _edit = "", _kept = "";
    private bool _focusText;
    private int _editFor = -1;
    private int _version;
    private float _listWidth, _editorHeight;
    private (PoFile? File, bool Dirty, int Done) _stateFor;
    private (int Entry, string Text) _linesFor = (-1, "");
    private (PoEntry? Entry, int Game, int Translation, float Font) _spotsFor;
    private List<Spot> _spots = [];
    private float[] _spotWidths = [];
    private (int Game, int Edits) _treeMapsFor = (-1, -1);
    private int[] _treeMaps = [];
    private bool _faced, _linesWarn;
    private string _state = "", _lines = "";

    private enum FileKind { Map, Common, Battle, Tree, Database, Other }

    private static readonly string[] ShowNames = ["All", "Untranslated and changed", "Untranslated", "Changed"];
    private static readonly string[] ShowKeys = ["all", "todo", "untranslated", "changed"];

    public int Unsaved
    {
        get
        {
            _edited.RemoveWhere(po => !po.Dirty);
            return _edited.Count;
        }
    }

    public IEnumerable<string> UnsavedFiles
    {
        get
        {
            string root = work.Game?.Folder ?? "";
            return _edited.Where(po => po.Dirty).Select(po => root.Length > 0 ? Path.GetRelativePath(root, po.File.Path) : po.File.Path).Order(StringComparer.OrdinalIgnoreCase);
        }
    }

    public void SaveAll()
    {
        foreach (var po in _edited.Where(po => po.Dirty).ToList()) Save(po);
    }

    public void Discard()
    {
        if (_language is not { } language) return;
        foreach (var po in _edited) language.Reread(po.File.Name);
        _edited.Clear();
        _po = _file.Length > 0 ? language.Po(_file) : null;
        (_editFor, _gameVersion) = (-1, -1);
        _filesListed = false;
        _version++;
        work.TranslationChanged();
    }

    private sealed class FileRow
    {
        public string Name = "", Label = "", DoneText = "", Percent = "";
        public int Entries, Done, Spare, Changed, Found;
        public bool Stale;
        public Vector4 Color;

        public int Unfinished => Entries - Done;

        public float Share => Entries == 0 ? 1f : (float)Done / Entries;

        public void Count(PoFile po)
        {
            (Entries, Done, Changed) = (po.Wanted, po.Done, po.Entries.Count(e => e.Fuzzy));
            Spare = po.Entries.Count - Entries;
            float share = Share;
            DoneText = $"{Done}/{Entries}";
            Percent = Entries == 0 ? "-" : $"{share * 100f:0}";
            Color = Entries == 0 ? Gray : share >= 1f ? Green : share > 0f ? Yellow : Gray;
        }
    }

    private const string EntrySort = "translation_entries";

    public void Draw()
    {
        var game = work.Game;
        if (game == null)
        {
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        TakeReading(game);
        if (_gameVersion != work.GameVersion) FollowGame(game);
        if (_language == null)
        {
            ImGui.BeginDisabled(work.ReadOnly || _reading.Running);
            if (Theme.PrimaryButton("New translation...")) AskNew();
            ImGui.EndDisabled();
            DrawDialogs(game);
            return;
        }
        DrawTop(game);
        DrawDialogs(game);
        if (_language is not { } language) return;
        if (work.Looking && !ReferenceEquals(language, work.Translation)) work.FollowTranslation(language);
        if (_rereadsOf != (language, language.Rereads))
        {
            _rereadsOf = (language, language.Rereads);
            if (_file.Length > 0 && !ReferenceEquals(_po, language.Po(_file))) (_po, _editFor) = (language.Po(_file), -1);
            _filesListed = false;
            _version++;
        }
        ListFiles(language);
        Find();

        float avail = ImGui.GetContentRegionAvail().X;
        if (_listWidth <= 0f) _listWidth = MathF.Max(Em(19f), avail * 0.32f);
        _listWidth = Math.Clamp(_listWidth, Em(12f), MathF.Max(Em(12f), avail - Em(19f)));
        ImGui.BeginChild("##tr_files", new Vector2(_listWidth, 0));
        DrawFiles(game);
        ImGui.EndChild();
        ImGui.SameLine();
        _listWidth += Splitter("##tr_split", new Vector2(6f, ImGui.GetContentRegionAvail().Y), sideBySide: true, wholeLine: true);
        ImGui.SameLine();
        ImGui.BeginChild("##tr_entries", new Vector2(0, 0), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollbar);
        DrawEntries();
        ImGui.EndChild();
    }

    private void FollowGame(Game game)
    {
        (_gameVersion, _listedVersion) = (work.GameVersion, -1);
        foreach (var file in _files) file.Label = "";
        try { _folders = Translation.Folders(game); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _folders = [];
            work.Log.LogError($"Could not read the game's translations: {ex.Message}");
        }
        if (Unsaved > 0) return;
        var shown = work.Translation is { } mounted && _folders.Contains(mounted.Folder) ? mounted : null;
        if (_language == null || !_folders.Contains(_language.Folder)) Choose(shown ?? (_folders.Count > 0 ? Translation.Of(game, _folders[0]) : null));
        else if (shown?.Folder == _language.Folder) _language = shown;
    }

    private void Choose(Translation? language)
    {
        _language = language;
        _edited.Clear();
        _filesListed = false;
        _file = "";
        _po = null;
        _entry = -1;
        _editFor = -1;
        _version++;
    }

    private void DrawTop(Game game)
    {
        var style = ImGui.GetStyle();
        var row = new OptionRow();
        float comboWidth = ImGui.GetFontSize() * 14f;
        row.Place(TextWidth("Language") + style.ItemSpacing.X + comboWidth);
        InlineLabel("Language");
        ImGui.SetNextItemWidth(comboWidth);
        string shown = _language == null ? "" : Label(_language);
        if (FittedCombo("##language", shown))
        {
            foreach (string folder in _folders)
            {
                bool current = folder == _language?.Folder;
                if (ComboRow(Path.GetFileName(folder), current) && !current)
                {
                    string to = folder;
                    work.Guard(() =>
                    {
                        bool mounted = work.Translation?.Folder == _language?.Folder && work.Translation != null;
                        Choose(Translation.Of(game, to));
                        if (mounted) work.Mount(_language);
                    }, Title);
                }
            }
            ImGui.EndCombo();
        }
        bool shownElsewhere = work.Translation != null && work.Translation.Folder == _language?.Folder, mount = shownElsewhere;
        row.Checkbox("Show this language in the other tabs", ref mount,
                     "Shows names, messages and choices in this language on every tab, wherever a translation exists. Text boxes keep the game's own text.");
        if (mount != shownElsewhere) work.Mount(mount ? _language : null);

        float clear = ClearButtonSize + style.ItemInnerSpacing.X, field = Em(16f);
        row.Place(field + clear);
        ImGui.SetNextItemWidth(field);
        InputHint("##tr_search", FittingHint("Search original, translation and context", "Search"), ref _search);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ClearButton("×##clear_tr_search", "Clear the search", ref _search);

        bool busy = _reading.Running;
        float inner = style.ItemInnerSpacing.X;
        row.Place(Glyphs.Width("New translation...", Glyph.Add) + Glyphs.Width("Details...", Glyph.Pencil) + Glyphs.Width("Update", Glyph.Refresh) + inner * 2f);
        ImGui.BeginDisabled(work.ReadOnly || busy);
        if (Glyphs.Button("New translation...", Glyph.Add)) work.Guard(AskNew, Title);
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(work.ReadOnly || _language == null);
        if (Glyphs.Button("Details...", Glyph.Pencil)) AskDetails();
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(work.ReadOnly || busy || _language == null);
        bool update = Glyphs.Button("Update", Glyph.Refresh);
        ImGui.EndDisabled();
        Tip(work.ReadOnly ? "The game is open read-only." : "Adds the game's new text to every file, keeps the translations that still fit, flags the ones whose original changed, and moves the ones the game no longer has to .stale.po files.", disabled: true);
        if (update) work.Guard(Update, Title);

        string progress = _reading.Progress is var (done, total) ? $"Reading maps {done} of {total}" : _filesListed ? _totals : "";
        if (progress.Length == 0) return;
        row.Place(TextWidth(progress));
        ImGui.AlignTextToFramePadding();
        ColoredText(Gray, progress);
    }

    private static string Label(Translation language) =>
        language.Name == language.Code ? language.Code : $"{language.Code} ({language.Name})";
}
