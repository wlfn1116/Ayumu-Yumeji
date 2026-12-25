using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly Vector2 TroopScreen = new(320f, 160f);
    private const uint TroopDark = 0xC8000000, TroopLight = 0x96FFFFFF, TroopFaint = 0x80FFFFFF;
    private static readonly int TroopFlags2000 = LcfSchema.Flags("TroopPageCondition_Flags").Count(flag => !flag.Only2003),
                                TroopFlags2003 = LcfSchema.Flags("TroopPageCondition_Flags").Count;

    private (long Path, int Number) _troopMember, _troopPage, _troopPageShown;
    private int _troopEnemy = 1;
    private (long Path, int Member, Vector2 Grip, int X, int Y) _troopDrag;
    private (Game? Game, string Name) _troopBackdrop;
    private (int Version, int Files, string Name) _troopBackdropOwn;
    private readonly ButtonStrip _troopPageStrip = new();
    private readonly List<string> _troopPageLabels = [];
    private (int Count, int Last) _troopPagesListed;
    private string[] _troopMemberLabels = [];
    private ReadOnlyMemory<byte>? _troopLabelsOf;
    private int _troopLabelsVersion = -1;
    private (float Inner, float Around, float Both) _troopRoom;

    private static readonly string[] TroopConfigurations = LcfSchema.Choices("Troop_Configuration");

    private void DrawTroop(Game game, Database db, ChunkList record, long path)
    {
        var def = LcfSchema.Struct("Troop");
        var troop = _form.On(def, record);
        float inner = InnerGap;
        bool later = _form.Is2003;
        int at = later ? 2 : 1;
        BeginPage(58f, 324f, 425f);

        var members = troop.Records("members");
        int member = _troopMember.Path == path ? _troopMember.Number : 0;
        if (!members.ContainsKey(member)) member = members.Count > 0 ? members.Keys.First() : 0;

        const float least = 16f;
        float screen = 1.3f, lists = 1f;
        if (_troopRoom.Both > 0f)
        {
            float wide = (_troopRoom.Inner - 2f) / TroopScreen.X, tall = (_troopRoom.Both - MathF.Floor(Em(least)) - _troopRoom.Around - 3f) / TroopScreen.Y;
            screen = _troopRoom.Around + TroopScreen.Y * MathF.Max(1f, MathF.Floor(MathF.Min(wide, tall))) + 3f;
            lists = MathF.Max(1f, _troopRoom.Both - screen);
        }
        if (later) Panel([185f, 129f], [0f, 0f, screen, lists], least);
        else Panel([185f, 129f], [0f, screen, lists], least);
        Box("Name", 0, 0, 2);
        troop.TextBox("name", -(ButtonWidth("Generate name") + inner));
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(work.ReadOnly);
        if (ImGui.Button("Generate name")) troop.Set("name", TroopName(db, members));
        ImGui.EndDisabled();
        EndBox();
        if (later)
        {
            Box("Configuration", 0, 1);
            troop.Radios("auto_alignment", TroopConfigurations);
            EndBox();
            Box("Options", 1, 1);
            troop.Check("appear_randomly", "Appear randomly");
            EndBox();
        }

        bool was = _form.Touched;
        _form.Touched = false;
        Box("Battle screen", 0, at, 2);
        float within = Inner, room = ImGui.GetContentRegionAvail().Y - ImGui.GetFrameHeightWithSpacing();
        DrawTroopScreen(game, db, members, path, ref member, Rest(Em(5f), 1));
        DrawTroopBackdrop(game, db);
        EndBox();
        float box = ImGui.GetItemRectSize().Y;
        Box("Enemies", 0, at + 1);
        DrawTroopMembers(members, ref member);
        EndBox();
        _troopRoom = (within, box - room, box + ImGui.GetItemRectSize().Y);
        if (_form.Touched) troop.Store("members", members);
        _form.Touched |= was;
        _troopMember = (path, member);

        Box("Terrain", 1, at + 1);
        DrawTroopTerrain(troop, Rest(Em(3f)));
        EndBox();

        Panel([1f], [1f]);
        Box("Battle events", 0, 0);
        DrawTroopPages(troop, TroopMemberLabels(record.Get(def.Field("members")!.Id), members, ShownVersion(db)), path);
        EndBox();
        EndPage();
    }

    private string TroopName(Database db, SortedDictionary<int, ChunkList> members)
    {
        var def = LcfSchema.Struct("TroopMember");
        var counted = new List<(int Enemy, int Count)>();
        foreach (var member in members.Values)
        {
            int enemy = _form.Int(def, member, "enemy_id"), at = counted.FindIndex(c => c.Enemy == enemy);
            if (at < 0) counted.Add((enemy, 1));
            else counted[at] = (enemy, counted[at].Count + 1);
        }
        return string.Join(", ", counted.Select(c => db.Name(DbSections.Enemies, c.Enemy) + (c.Count > 1 ? $" x{c.Count}" : "")));
    }

    private void DrawBackground(ImDrawListPtr dl, Game game, Database db, Vector2 origin, Vector2 screen, float scale)
    {
        dl.AddOutline(origin - Vector2.One, origin + screen * scale + Vector2.One, GameArt.Edge);
        dl.PushClipRect(origin, origin + screen * scale, true);
        if (scale >= 1f) Sampling.Pixel(dl);
        if (work.Previews.Get(game, "Backdrop", TroopBackdrop(game, db)) is not { } back) return;
        Vector2 whole = new(back.Width, back.Height), part = Vector2.Min(whole, screen);
        dl.AddImage(back.Ref, origin, origin + part * scale, Vector2.Zero, part / whole);
    }

    private string TroopBackdrop(Game game, Database db)
    {
        if (ReferenceEquals(_troopBackdrop.Game, game)) return _troopBackdrop.Name;
        if ((_troopBackdropOwn.Version, _troopBackdropOwn.Files) == (db.Version, game.FilesVersion)) return _troopBackdropOwn.Name;
        string name = _form.Str(LcfSchema.Struct("System"), db.Single(DbSections.System), "battletest_background");
        if (game.Asset("Backdrop", name) == null)
        {
            name = "";
            var terrain = LcfSchema.Struct("Terrain");
            foreach (var record in db.Table(DbSections.Terrain).Values)
            {
                string own = _form.Str(terrain, record, "background_name");
                if (game.Asset("Backdrop", own) == null) continue;
                name = own;
                break;
            }
        }
        _troopBackdropOwn = (db.Version, game.FilesVersion, name);
        return name;
    }

    private Texture? TroopPicture(Game game, Database db, int enemy)
    {
        if (!db.Table(DbSections.Enemies).TryGetValue(enemy, out var record)) return null;
        var def = LcfSchema.Struct("Enemy");
        return work.Previews.Get(game, "Monster", _form.Str(def, record, "battler_name"), keyed: true, _form.Int(def, record, "battler_hue"));
    }

    private void DrawTroopScreen(Game game, Database db, SortedDictionary<int, ChunkList> members, long path, ref int picked, float height)
    {
        var def = LcfSchema.Struct("TroopMember");
        Vector2 size = new(Inner, height), at = GameArt.Box("##screen", size);
        bool hovered = MouseOver(), pressed = MouseActivated(), held = MouseActive();
        var (scale, origin) = Stage(TroopScreen, at, size);
        if (scale <= 0f) return;
        Vector2 pointer = ImGui.GetIO().MousePos, mouse = (pointer - origin) / scale;

        if (!held && !ImGui.IsMouseReleased(ImGuiMouseButton.Left) || _troopDrag.Path != path || !members.ContainsKey(_troopDrag.Member)) _troopDrag = default;
        if (_troopDrag.Member > 0 && held)
            (_troopDrag.X, _troopDrag.Y) = Dragged(mouse - _troopDrag.Grip, _troopDrag.X, _troopDrag.Y, TroopScreen);
        else if (_troopDrag.Member > 0)
        {
            var moved = _form.On(def, members[_troopDrag.Member]);
            if (moved.Int("x") != _troopDrag.X) moved.Set("x", _troopDrag.X);
            if (moved.Int("y") != _troopDrag.Y) moved.Set("y", _troopDrag.Y);
            _troopDrag = default;
        }

        var dl = ImGui.GetWindowDrawList();
        DrawBackground(dl, game, db, origin, TroopScreen, scale);
        int under = 0;
        Vector2 pickedMin = default, pickedMax = default, underMin = default, underMax = default;
        foreach (var (number, record) in members)
        {
            var member = _form.On(def, record);
            Vector2 middle = number == _troopDrag.Member ? new Vector2(_troopDrag.X, _troopDrag.Y) : new Vector2(member.Int("x"), member.Int("y"));
            var picture = TroopPicture(game, db, member.Int("enemy_id"));
            Vector2 half = picture != null ? new Vector2(picture.Width, picture.Height) * 0.5f : new Vector2(16f);
            Vector2 min = origin + (middle - half) * scale;
            min = new Vector2(MathF.Round(min.X), MathF.Round(min.Y));
            Vector2 max = min + half * (2f * scale);
            if (picture != null) dl.AddImage(picture.Ref, min, max, Vector2.Zero, Vector2.One, member.Int("invisible") != 0 ? TroopFaint : 0xFFFFFFFF);
            else dl.AddOutline(min, max, TroopLight);
            if (number == picked) (pickedMin, pickedMax) = (min, max);
            if (hovered && Inside(pointer, min, max)) (under, underMin, underMax) = (number, min, max);
        }
        if (scale >= 1f) Sampling.Smooth(dl);
        if (pressed && under > 0)
        {
            var taken = _form.On(def, members[under]);
            int x = taken.Int("x"), y = taken.Int("y");
            if (!work.ReadOnly) _troopDrag = (path, under, mouse - new Vector2(x, y), x, y);
            (picked, pickedMin, pickedMax) = (under, underMin, underMax);
        }
        if (under > 0 && under != picked) dl.AddOutline(underMin, underMax, TroopLight);
        if (members.ContainsKey(picked)) MarkPicked(dl, pickedMin, pickedMax);
        dl.PopClipRect();
        if (_troopDrag.Member > 0 || under > 0 && !work.ReadOnly) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
    }

    private static void MarkPicked(ImDrawListPtr dl, Vector2 min, Vector2 max)
    {
        dl.AddOutline(min - Vector2.One, max + Vector2.One, TroopDark);
        dl.AddOutline(min, max, ImGui.GetColorU32(Theme.Mark.OnCanvas));
    }

    private void DrawTroopBackdrop(Game game, Database db)
    {
        string name = TroopBackdrop(game, db);
        uint field = ImGui.GetID("##backdrop");
        ImGui.BeginDisabled(work.ReadOnly);
        bool test = ImGui.Button("Battle test...");
        ImGui.EndDisabled();
        if (work.ReadOnly) Tip("The game is open read-only.", disabled: true);
        ImGui.SameLine(0, InnerGap);
        if (ImGui.Button("Change background...")) _graphics.Ask(field, "Change background", "Backdrop", name, 0, GraphicKind.Whole);
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        TextFitted(Gray, name.Length == 0 ? Words.None : name);
        if (_graphics.Took(field, out string picked, out _)) _troopBackdrop = (game, picked);
        DrawBattleTest(game, db, test);
    }

    private void DrawTroopMembers(SortedDictionary<int, ChunkList> members, ref int picked)
    {
        var def = LcfSchema.Struct("TroopMember");
        _troopEnemy = Math.Clamp(_troopEnemy, 1, Math.Max(1, work.Records(DbSections.Enemies).Count));
        _form.Pick("##add_enemy", "Enemy", ref _troopEnemy, -(ButtonWidth("Add") + InnerGap));
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(work.ReadOnly);
        bool addMember = ImGui.Button("Add");
        ImGui.EndDisabled();
        if (addMember)
        {
            picked = RecordForm.AddRecord(members);
            var added = _form.On(def, members[picked]);
            added.Set("enemy_id", _troopEnemy);
            added.Set("x", (int)TroopScreen.X / 2);
            added.Set("y", (int)TroopScreen.Y / 2);
        }
        bool deleteRow = DrawTroopRows(def, members, ref picked);
        ImGui.BeginDisabled(!members.ContainsKey(picked) || work.ReadOnly);
        if ((ImGui.Button("Delete") || deleteRow) && RecordForm.RemoveRecord(members, picked))
        {
            picked = Math.Min(picked, members.Count);
            _form.Touched = true;
        }
        ImGui.EndDisabled();
        ImGui.BeginDisabled(members.Count == 0 || work.ReadOnly);
        ImGui.SameLine(0, InnerGap);
        if (ImGui.Button("Clear"))
        {
            members.Clear();
            picked = 0;
            _form.Touched = true;
        }
        ImGui.SameLine(0, InnerGap);
        if (ImGui.Button("Arrange")) TroopArrange(members);
        ImGui.EndDisabled();
        if (members.TryGetValue(picked, out var shown)) _form.On(def, shown).Check("invisible", "Appear midway");
        else
        {
            bool off = false;
            ImGui.BeginDisabled();
            ImGui.Checkbox("Appear midway##invisible", ref off);
            ImGui.EndDisabled();
        }
    }

    private static float PairedNumber(float room, long least, long most) => Math.Clamp(MathF.Floor(room * 0.5f), Em(2.6f), NumberFits(ShortNumberWidth, least, most));

    private bool DrawTroopRows(StructDef def, SortedDictionary<int, ChunkList> members, ref int picked)
    {
        var style = ImGui.GetStyle();
        float wide = PairedNumber(Inner - style.CellPadding.X * 6f - style.ScrollbarSize - Em(6f), -PlayerLimits.MostInt, PlayerLimits.MostInt);
        if (!ImGui.BeginTable("##members", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.ScrollY,
                              new Vector2(0f, Rest(Em(4f), 2)))) return false;
        bool deleteRow = false;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Enemy", ImGuiTableColumnFlags.WidthStretch);
        ControlColumn("X", wide);
        ControlColumn("Y", wide);
        HeadersRow();
        var names = work.Records(DbSections.Enemies);
        foreach (var (number, record) in members)
        {
            var member = _form.On(def, record);
            bool dragged = number == _troopDrag.Member;
            ImGui.PushID(number);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            if (RowSelectable("##member", number == picked, framed: true, overlap: true)) picked = number;
            if (DeleteOnItem())
            {
                picked = number;
                deleteRow = !work.ReadOnly;
            }
            ImGui.SameLine(0, 0);
            TextFitted(names.Name(member.Int("enemy_id")));
            ImGui.TableNextColumn();
            if (dragged) TroopShown("##x", _troopDrag.X);
            else member.Number("x", -PlayerLimits.MostInt, PlayerLimits.MostInt, Fill);
            ImGui.TableNextColumn();
            if (dragged) TroopShown("##y", _troopDrag.Y);
            else member.Number("y", -PlayerLimits.MostInt, PlayerLimits.MostInt, Fill);
            ImGui.PopID();
        }
        EndGrid();
        return deleteRow;
    }

    private static void TroopShown(string id, int value)
    {
        ImGui.SetNextItemWidth(Fill);
        WholeNumber(id, ref value);
    }

    private void TroopArrange(SortedDictionary<int, ChunkList> members)
    {
        var def = LcfSchema.Struct("TroopMember");
        int at = 0;
        foreach (var record in members.Values)
        {
            at++;
            var member = _form.On(def, record);
            member.Set("x", (int)MathF.Round(TroopScreen.X * at / (members.Count + 1)));
            member.Set("y", (int)(TroopScreen.Y * (members.Count <= 4 ? 0.5f : at % 2 == 1 ? 0.35f : 0.65f)));
        }
    }

    private void DrawTroopTerrain(Bound troop, float height)
    {
        var field = troop.Def.Field("terrain_set")!;
        var set = troop.Record.Get(field.Id) is { } stored ? stored.Span : default;
        var names = work.Records(DbSections.Terrain);
        int count = names.Count, change = -1;
        float inner = InnerGap;
        ImGui.BeginChild("##terrain_set", new Vector2(0f, height), ImGuiChildFlags.Borders);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 1f));
        float left = ImGui.GetCursorPosX(), line = ImGui.GetFrameHeightWithSpacing();
        var (columns, rows, width) = RecordForm.Flow(names, ImGui.GetFrameHeight() + inner, line);
        foreach (var (i, _) in RecordForm.Flowed(count, columns, rows, left, width, line))
        {
            bool on = i >= set.Length || set[i] != 0;
            ImGui.PushID(i);
            ImGui.BeginDisabled(work.ReadOnly);
            if (ImGui.Checkbox("##on", ref on)) change = i;
            ImGui.EndDisabled();
            ImGui.SameLine(0, inner);
            TextFitted(names.Name(i + 1));
            if (ImGui.IsItemClicked() && !work.ReadOnly) change = i;
            ImGui.PopID();
        }
        ImGui.PopStyleVar();
        ImGui.EndChild();
        if (change >= 0) _form.Flip(troop.Record, field, set, count, change, missing: 1);
    }

    private string[] TroopMemberLabels(ReadOnlyMemory<byte>? data, SortedDictionary<int, ChunkList> members, int version)
    {
        if (Nullable.Equals(data, _troopLabelsOf) && version == _troopLabelsVersion && _troopMemberLabels.Length == members.Count) return _troopMemberLabels;
        (_troopLabelsOf, _troopLabelsVersion) = (data, version);
        var def = LcfSchema.Struct("TroopMember");
        var names = work.Records(DbSections.Enemies);
        _troopMemberLabels = new string[members.Count];
        int at = 0;
        foreach (var member in members.Values)
        {
            _troopMemberLabels[at] = $"{at + 1}: {names.Name(_form.Int(def, member, "enemy_id"))}";
            at++;
        }
        return _troopMemberLabels;
    }
}
