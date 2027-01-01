using System.Numerics;
using System.Runtime.CompilerServices;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab(Workspace workspace) : BoxedPage(workspace), ITab
{
    public string Title => "Database";

    private DbSection _section = DbSections.Actors;
    private DbSection? _showSection;
    private readonly Dictionary<string, int> _picked = [];
    private readonly Dictionary<string, string> _filters = [];
    private bool _onlySet, _scrollToPicked, _scrollToTop;
    private readonly List<int> _rows = [];
    private (DbSection? Section, string Filter, bool OnlySet, int Records, int Save, PageOverlay? Pages) _rowsFor = (null, "", false, -1, -1, null);
    private List<Use> _uses = [];
    private (DbSection? Section, int Id, int Game, bool Indexed) _usesFor;
    private string _usesFilter = "";
    private List<int> _usesShown = [];
    private ((DbSection? Section, int Id, int Game, bool Indexed) Uses, (DbSection? Section, int Id, int Version) References, string Filter) _usesShownFor;
    private (int Records, int Translation) _shownOf;
    private int _shownVersion;
    private float _listWidth;
    private bool _openRecordMenu;
    private readonly HashSet<int> _chosen = [];
    private int _anchor;
    private DbSection? _chosenIn;
    private readonly HashSet<string> _openBoxes = [];
    private (DbSection? Section, int Id) _openBoxesFor;

    public int Unsaved => work.Game is { Database.Dirty: true } ? 1 : 0;

    public IEnumerable<string> UnsavedFiles => work.Game is { Database.Dirty: true } game ? [game.Database.File.Name] : [];

    private bool _focusPicked;

    public void SaveAll() => work.SaveDatabase();

    public void Discard()
    {
        if (work.Game is { Database.Dirty: true }) work.ReloadDatabase();
    }

    private static bool HasValues(DbSection section) =>
        section == DbSections.Switches || section == DbSections.Variables || section == DbSections.Items;

    private float SaveWidth => _section == DbSections.Switches ? ImGui.GetFrameHeight() : NumberWidth;

    private bool HasBoxOf2000(string box, bool holds) => !_form.Is2003 || StaysOpen(box, holds);
    private bool HasBoxOf2003(string box, bool holds) => _form.Is2003 || StaysOpen(box, holds);

    private bool StaysOpen(string box, bool holds)
    {
        var record = (_section, _picked.GetValueOrDefault(_section.Key));
        if (_openBoxesFor != record)
        {
            _openBoxesFor = record;
            _openBoxes.Clear();
        }
        if (holds) _openBoxes.Add(box);
        return _openBoxes.Contains(box);
    }

    private static float ConditionWidth(NeedKind kind) => kind == NeedKind.Variable ? NumberWidth : ImGui.GetFrameHeight();

    private float ListLeast(Database db)
    {
        var style = ImGui.GetStyle();
        float cell = style.CellPadding.X * 2f;
        float least = MathF.Max(TextWidth(db.Count(_section).ToString("0000")), HeaderWidth("No.")) + Em(6f) + cell * 2f + style.ScrollbarSize;
        if (work.Save != null && HasValues(_section)) least += MathF.Max(SaveWidth, HeaderWidth("In save")) + cell;
        if (ConditionValue.Kind(_section) is { } kind) least += MathF.Max(ConditionWidth(kind), HeaderWidth("Conditions")) + cell;
        return least;
    }

    public override void ForgetGame()
    {
        base.ForgetGame();
        _picked.Clear();
        (_rowsFor, _troopBackdrop, _troopLabelsOf, _animationFor, _openBoxesFor, _enemyHue) = ((null, "", false, -1, -1, null), null, null, default, default, default);
        (_animationFramesFrom, _animationLast, _animationTimingsFrom, _enemyRowsOf) = (null, 0, null, null);
        (_terrainFrom, _lowerFrom, _upperFrom, _terrain, _lower, _upper) = (null, null, null, [], [], []);
        (_systemPartyFrom, _systemMenuFrom, _systemOptionsFrom, _battleCommandsFrom) = (null, null, null, null);
        (_systemParty, _systemMenu, _systemOptions, _battleCommands) = (null, null, null, null);
        (_poseLinesFor, _weaponLinesFor, _battlerDataOf) = (default, default, null);
        (_uses, _usesShown) = ([], []);
        _animationTimingRows.Clear();
        StopCellDrag();
        _palettes.Release();
        _animationTargetShape.Release();
        _chosen.Clear();
    }

    public void Draw()
    {
        var game = work.Game;
        if (game == null)
        {
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        var db = game.Database;
        work.Edits.Watch(db);
        DrawOpen(game, db);
        work.Edits.Settle(db, (_section, _picked.GetValueOrDefault(_section.Key)));
    }

    private void DrawOpen(Game game, Database db)
    {
        _form.Bind(game);
        if (work.Asks.Take(out RecordAsk record))
        {
            _chosen.Clear();
            Ask(record.Section, record.Id);
        }
        if (work.Asks.Take(out SectionAsk asked))
            foreach (var section in DbSections.All)
                if (section.Key == asked.Key) (_showSection, _section) = (section, section);
        TakeBack(db, work.Edits.Keys());

        DrawSections(db);
        if (db.Damaged(_section))
        {
            WrappedText(Yellow, $"The {_section.Label} data in {Path.GetFileName(db.File.Path)} is damaged and can't be shown. Saving leaves it as it is.");
            return;
        }
        if (!_section.IsTable)
        {
            ImGui.BeginChild(Id("##db_struct_", _section.Key), Vector2.Zero, ImGuiChildFlags.None, ImGuiWindowFlags.HorizontalScrollbar);
            var single = db.Single(_section);
            _page = _section.Key;
            _form.Touched = false;
            if (_section == DbSections.System) DrawSystem(game, single);
            else if (_section == DbSections.Terms) DrawTerms(single);
            else if (_section == DbSections.Battle) DrawBattle(game, db, single);
            if (_form.Touched) db.Touch(_section);
            _graphics.Draw(game, work);
            ImGui.EndChild();
            return;
        }

        float avail = ImGui.GetContentRegionAvail().X;
        if (_listWidth <= 0f) _listWidth = Math.Clamp(avail * 0.17f, Em(14f), Em(19f));
        float buttons = MathF.Max(Glyphs.Width("Copy", Glyph.Copy), MathF.Max(Glyphs.Width("Paste", Glyph.Paste), Glyphs.Width("Clear", Glyph.Clear)));
        var style = ImGui.GetStyle();
        float least = MathF.Max(Em(13f), buttons * 3f + style.ItemInnerSpacing.X * 2f);
        float page = Em(WidestPage) + style.ScrollbarSize + Split + style.ItemSpacing.X * 2f;
        var width = PaneSize.Of(_listWidth, MathF.Max(least, ListLeast(db)), avail - page);
        ImGui.BeginChild("##db_list", new Vector2(width.Shown, 0));
        DrawList(db);
        ImGui.EndChild();
        ImGui.SameLine();
        if (Splitter("##db_split", new Vector2(Split, ImGui.GetContentRegionAvail().Y), sideBySide: true, wholeLine: true) is var moved and not 0f) _listWidth = width.Moved(moved);
        ImGui.SameLine();
        ImGui.BeginChild(Id("##db_detail_", _section.Key), new Vector2(0, 0));
        DrawDetail(game, db);
        ImGui.EndChild();
    }

    private void TakeBack(Database db, int way)
    {
        if (work.Edits.TakeBack(db, way) is not [var (section, id), ..]) return;
        if (!section.IsTable) (_showSection, _section) = (section, section);
        else if (section != _section || id != _picked.GetValueOrDefault(section.Key)) Ask(section, id);
    }

    private void Ask(DbSection section, int id)
    {
        (_showSection, _section) = (section, section);
        _filters[section.Key] = "";
        _picked[section.Key] = _anchor = id;
        if (!_chosen.Contains(id)) _chosen.Clear();
        (_onlySet, _scrollToPicked, _focusPicked) = (false, true, section.IsTable);
    }

    private bool TabShown(DbSection section, Database db) =>
        !(section.Only2003 && !db.Is2003) && (section != DbSections.StringVariables || work.Game?.Runtime.Maniac == true || db.Table(section).Count > 0);

    private void DrawSections(Database db)
    {
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X, names = 0f;
        int tabs = 0;
        foreach (var section in DbSections.All)
        {
            if (!TabShown(section, db)) continue;
            names += TextWidth(section.Label);
            tabs++;
        }
        float needed = names + inner * (tabs - 1) + tabs * 2f * (style.FramePadding.X + 1f);
        float rest = ImGui.GetContentRegionAvail().X - style.ItemSpacing.X;
        bool nameSteps = rest - DatabaseEdits.Width() >= needed;
        float bar = rest - DatabaseEdits.Width(nameSteps), note = TextWidth(DatabaseEdits.ReadOnly) + style.ItemSpacing.X;
        bool beside = work.ReadOnly && bar - note >= needed;
        if (beside) bar -= note;
        ImGui.BeginChild("##db_sections", new Vector2(MathF.Max(1f, bar), ImGui.GetFrameHeight()), ImGuiChildFlags.None,
                         ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        float room = (bar - names - inner * (tabs - 1)) / (tabs * 2f) - 1f;
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(Math.Clamp(MathF.Floor(room), 2f, style.FramePadding.X), style.FramePadding.Y));
        if (ImGui.BeginTabBar("##database_parts", ImGuiTabBarFlags.FittingPolicyScroll))
        {
            foreach (var section in DbSections.All)
            {
                if (!TabShown(section, db)) continue;
                var flags = _showSection == section ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
                string? beyond = section == DbSections.StringVariables ? work.Game?.Runtime.Uses(RuntimeSupport.StringVariables) : null;
                BeginNote(beyond);
                bool open = ImGui.BeginTabItem(section.Label, ref Unsafe.NullRef<bool>(), flags);
                EndNote(beyond);
                if (!open) continue;
                if (_showSection == null || _showSection == section) _section = section;
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
        }
        ImGui.PopStyleVar();
        _showSection = null;
        ImGui.EndChild();
        ImGui.SameLine();
        if (beside) InlineLabel(Gray, DatabaseEdits.ReadOnly);
        TakeBack(db, work.Edits.Buttons(db, nameSteps));
        if (work.ReadOnly && !beside) WrappedText(Gray, DatabaseEdits.ReadOnly);
    }

    private int ShownVersion(Database db)
    {
        if (_shownOf != (db.Version, work.TranslationVersion)) (_shownOf, _shownVersion) = ((db.Version, work.TranslationVersion), _shownVersion + 1);
        return _shownVersion;
    }

    private void DrawValue(SaveFile save, int id)
    {
        ImGui.BeginDisabled(work.ReadOnly);
        bool changed;
        if (_section == DbSections.Switches)
        {
            bool on = save.Switch(id);
            if (changed = ImGui.Checkbox("##on", ref on)) save.SetSwitch(id, on);
        }
        else if (_section == DbSections.Variables)
        {
            int value = save.Variable(id);
            ImGui.SetNextItemWidth(Fill);
            if (changed = NumberInput("##value", ref value, work.Game?.Runtime.Note(Measure.Variable, value))) save.SetVariable(id, value);
        }
        else
        {
            int count = save.ItemCount(id);
            ImGui.SetNextItemWidth(Fill);
            if (changed = NumberInput("##count", ref count, work.Game?.Runtime.Note(Measure.Items, count), 0, PlayerLimits.MostByte)) save.SetItem(id, count);
        }
        ImGui.EndDisabled();
        if (changed) work.SaveChanged();
    }

    private void BeginFields()
    {
        ImGui.BeginChild("##fields", Vector2.Zero, ImGuiChildFlags.None, ImGuiWindowFlags.HorizontalScrollbar);
        _form.Touched = false;
        _page = _section.Key;
    }

    private void DrawDetail(Game game, Database db)
    {
        int id = _picked.GetValueOrDefault(_section.Key);
        if (!db.Table(_section).TryGetValue(id, out var record))
        {
            ColoredText(Gray, "No records.");
            return;
        }
        var def = LcfSchema.Struct(_section.Struct);
        long path = HashCode.Combine(_section.Chunk, id);
        ImGui.PushID(id);
        bool changed = false;
        if (_section == DbSections.CommonEvents)
        {
            if (ImGui.BeginTabBar("##ce_tabs"))
            {
                if (ImGui.BeginTabItem("Common event"))
                {
                    BeginFields();
                    DrawCommonEvent(record, path);
                    changed |= _form.Touched;
                    ImGui.EndChild();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem("Called from"))
                {
                    DrawUses(game, id);
                    ImGui.EndTabItem();
                }
                ImGui.EndTabBar();
            }
        }
        else
        {
            BeginFields();
            if (_section == DbSections.Actors) DrawActor(game, db, record);
            else if (_section == DbSections.Skills) DrawSkill(game, db, record);
            else if (_section == DbSections.Switches || _section == DbSections.Variables || _section == DbSections.StringVariables) DrawNamed(game, def, record);
            else if (_section == DbSections.Items) DrawItem(game, db, record);
            else if (_section == DbSections.Enemies) DrawEnemy(game, db, record, path);
            else if (_section == DbSections.Troops) DrawTroop(game, db, record, path);
            else if (_section == DbSections.Elements) DrawElement(game, record);
            else if (_section == DbSections.States) DrawState(game, db, record);
            else if (_section == DbSections.Animations) DrawAnimation(game, db, record, path);
            else if (_section == DbSections.Terrain) DrawTerrain(game, record);
            else if (_section == DbSections.Tilesets) DrawTileset(game, record);
            else if (_section == DbSections.Classes) DrawClass(game, db, record);
            else if (_section == DbSections.BattlerAnimations) DrawBattler(game, db, record, path);
            changed |= _form.Touched;
            _graphics.Draw(game, work);
            ImGui.EndChild();
        }
        ImGui.PopID();
        if (changed) db.Touch(_section);
    }
}
