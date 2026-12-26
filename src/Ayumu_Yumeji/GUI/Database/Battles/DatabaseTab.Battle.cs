using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly string[] BattleTypes = LcfSchema.Choices("BattleCommands_BattleType");
    private static readonly string[] BattlePlaces = LcfSchema.Choices("BattleCommands_Placement");
    private static readonly string[] BattleRows = LcfSchema.Choices("BattleCommands_RowShown");
    private static readonly string[] BattleWindows = LcfSchema.Choices("BattleCommands_WindowSize");
    private static readonly string[] BattleCommandTypes = LcfSchema.Choices("BattleCommand_Type");
    private static readonly string[] BattleDeaths = LcfSchema.Choices("BattleCommands_Death");
    private static readonly string[] BattleFacings = LcfSchema.Choices("BattleCommands_Facing");
    private static readonly Vector2 BattleScreen = new(320f, 240f), BattlerSize = new(48f, 48f);

    private readonly PlacePicker _battlePlace = new();
    private int _battleActor = 1;
    private (int Actor, Vector2 Grip, int X, int Y) _battleDrag;
    private readonly List<int> _battleActors = [], _commandRows = [];
    private int _battleActorsFor;
    private int _battleCount;
    private string _battlePlaceLine = "";
    private (int Map, int X, int Y, int Face, int Version, int Translation) _battlePlaceLineOf = (-1, 0, 0, 0, 0, 0);

    private void DrawBattle(Game game, Database db, ChunkList record)
    {
        var def = LcfSchema.Struct("BattleCommands");
        var battle = _form.On(def, record);
        BeginPage(56f, 560f, 700f);

        Panel([1f], [1f, 1f, 0f], 9f);
        Box("Battle commands", 0, 0);
        DrawBattleCommandList(battle);
        EndBox();
        Box("Configuration", 0, 1);
        battle.Radios("placement", BattlePlaces);
        bool manual = battle.Int("placement") == 0;
        DrawBattlePlaces(db, manual, Rest(Em(4f)));
        EndBox();
        Box("Death handler", 0, 2);
        DrawBattleDeath(battle);
        EndBox();

        Panel([1.27f, 1.13f, 1f], [1f, 0f], 15f);
        Box("Individual setting", 0, 0, 2);
        DrawBattleScreen(game, db, manual, Rest(Em(5f)));
        EndBox();
        Box("Actor commands", 2, 0);
        DrawActorBattleCommands(db);
        EndBox();
        Box("Battle screen interface", 0, 1);
        battle.Radios("battle_type", BattleTypes, down: true);
        EndBox();
        Box("Window", 1, 1);
        battle.Radios("window_size", BattleWindows, down: true);
        if (HasBoxOf2000("transparency", battle.Int("transparency") != 0)) battle.Check("transparency", "Transparent");
        EndBox();
        Box("Actor row", 2, 1);
        battle.Radios("row", BattleRows, down: true);
        EndBox();
        EndPage();
        _battlePlace.Draw(game, work);
    }

    private void DrawBattleCommandList(Bound battle)
    {
        var commands = battle.Records("commands");
        var def = LcfSchema.Struct("BattleCommand");
        bool was = _form.Touched;
        _form.Touched = false;
        int count = commands.Count == 0 ? 0 : commands.Keys.Max();
        if (ImGui.BeginTable(NumberedTable("##commands", count), 3, Grid | ImGuiTableFlags.ScrollY, new Vector2(0f, Rest(Em(4f), 1))))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            NumberColumn(count);
            ControlColumn("Name", NumberWidth, stretch: true);
            ControlColumn("Type", Em(9f));
            _commandRows.Clear();
            foreach (int number in commands.Keys)
                if (number >= 1) _commandRows.Add(number);
            HeadersRow("battle_commands", _commandRows, true, column => column switch
            {
                "No." => (a, b) => a.CompareTo(b),
                "Name" => (a, b) => Natural.Compare(_form.Str(def, commands[a], "name"), _form.Str(def, commands[b], "name")),
                "Type" => (a, b) => _form.Int(def, commands[a], "type").CompareTo(_form.Int(def, commands[b], "type")),
                _ => null,
            });
            foreach (int row in VisibleRows(_commandRows.Count))
            {
                int number = _commandRows[row];
                var command = _form.On(def, commands[number]);
                ImGui.PushID(number);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(number.ToString("0000"));
                ImGui.TableNextColumn();
                command.TextBox("name");
                ImGui.TableNextColumn();
                command.Choice("type", BattleCommandTypes);
                ImGui.PopID();
            }
            EndGrid();
        }
        ImGui.BeginDisabled(work.ReadOnly);
        bool resizing = ImGui.Button("Maximum number...", new Vector2(EasyRest, 0f));
        ImGui.EndDisabled();
        DrawEasyButton(battle, EasyBattle);
        if (resizing)
        {
            _battleCount = count;
            ImGui.OpenPopup("Maximum number###battle_commands_count");
        }
        if (BeginDialog("Maximum number###battle_commands_count"))
        {
            CountBox("Battle commands", ref _battleCount);
            _battleCount = Math.Clamp(_battleCount, 1, Math.Max(count, DbSections.Most(DbSections.Battle)));
            if (_battleCount < count)
                ColoredText(Yellow, count == _battleCount + 1 ? $"Command {count} is deleted." : $"Commands {_battleCount + 1} to {count} are deleted.");
            if (DialogButtons(ready: _battleCount != count))
            {
                foreach (int number in commands.Keys.Where(number => number > _battleCount).ToList()) commands.Remove(number);
                for (int number = 1; number <= _battleCount; number++) commands.TryAdd(number, []);
                _form.Touched = true;
            }
            ImGui.EndPopup();
        }
        if (_form.Touched) battle.Store("commands", commands);
        _form.Touched |= was;
    }

    private void DrawBattlePlaces(Database db, bool manual, float height)
    {
        var table = db.Table(DbSections.Actors);
        bool fresh = _battleActorsFor != db.Version;
        if (fresh)
        {
            _battleActorsFor = db.Version;
            _battleActors.Clear();
            foreach (int id in table.Keys)
                if (id >= 1) _battleActors.Add(id);
        }
        if (!table.ContainsKey(_battleActor) && _battleActors.Count > 0) _battleActor = _battleActors[0];
        var def = LcfSchema.Struct("Actor");
        bool was = _form.Touched;
        _form.Touched = false;
        if (ImGui.BeginTable("##places", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.ScrollY,
                             new Vector2(0f, height)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Actor", ImGuiTableColumnFlags.WidthStretch);
            ControlColumn("X", NumberFits(ShortNumberWidth, -PlayerLimits.MostInt, PlayerLimits.MostInt));
            ControlColumn("Y", NumberFits(ShortNumberWidth, -PlayerLimits.MostInt, PlayerLimits.MostInt));
            HeadersRow("battle_places", _battleActors, fresh, column => column switch
            {
                "Actor" => (a, b) => a.CompareTo(b),
                "X" => (a, b) => _form.Int(def, table[a], "battle_x").CompareTo(_form.Int(def, table[b], "battle_x")),
                "Y" => (a, b) => _form.Int(def, table[a], "battle_y").CompareTo(_form.Int(def, table[b], "battle_y")),
                _ => null,
            });
            var names = work.Records(DbSections.Actors);
            foreach (int i in VisibleRows(_battleActors.Count))
            {
                int id = _battleActors[i];
                var actor = _form.On(def, table[id]);
                bool dragged = id == _battleDrag.Actor;
                ImGui.PushID(id);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                if (RowSelectable("##actor", id == _battleActor, framed: true, overlap: true)) _battleActor = id;
                ImGui.SameLine(0, 0);
                TextFitted(names.Line(id));
                ImGui.BeginDisabled(!manual);
                ImGui.TableNextColumn();
                if (dragged) TroopShown("##x", _battleDrag.X);
                else actor.Number("battle_x", -PlayerLimits.MostInt, PlayerLimits.MostInt, Fill);
                ImGui.TableNextColumn();
                if (dragged) TroopShown("##y", _battleDrag.Y);
                else actor.Number("battle_y", -PlayerLimits.MostInt, PlayerLimits.MostInt, Fill);
                ImGui.EndDisabled();
                ImGui.PopID();
            }
            EndGrid();
        }
        if (_form.Touched) db.Touch(DbSections.Actors);
        _form.Touched = was;
    }

    private (Texture Sheet, int Index)? BattleIdle(Game game, Database db, ChunkList actor)
    {
        if (!db.Table(DbSections.BattlerAnimations).TryGetValue(_form.Int(LcfSchema.Struct("Actor"), actor, "battler_animation"), out var battler)) return null;
        if (!_form.Records(LcfSchema.Struct("BattlerAnimation"), battler, "poses").TryGetValue(1, out var idle)) return null;
        var pose = _form.On(LcfSchema.Struct("BattlerAnimationPose"), idle);
        if (pose.Int("animation_type") != 0 || work.Previews.Get(game, "BattleCharSet", pose.Str("battler_name"), keyed: true) is not { } sheet) return null;
        return (sheet, Math.Clamp(pose.Int("battler_index"), 0, 7));
    }

    private void DrawBattleScreen(Game game, Database db, bool manual, float height)
    {
        var def = LcfSchema.Struct("Actor");
        var table = db.Table(DbSections.Actors);
        Vector2 size = new(Inner, height), at = GameArt.Box("##screen", size);
        bool hovered = MouseOver(), pressed = MouseActivated(), held = MouseActive();
        var (scale, origin) = Stage(BattleScreen, at, size);
        if (scale <= 0f) return;
        Vector2 pointer = ImGui.GetIO().MousePos, mouse = (pointer - origin) / scale;

        if (!held && !ImGui.IsMouseReleased(ImGuiMouseButton.Left) || !manual || !table.ContainsKey(_battleDrag.Actor)) _battleDrag = default;
        if (_battleDrag.Actor > 0 && held)
            (_battleDrag.X, _battleDrag.Y) = Dragged(mouse - _battleDrag.Grip, _battleDrag.X, _battleDrag.Y, BattleScreen);
        else if (_battleDrag.Actor > 0)
        {
            var moved = table[_battleDrag.Actor];
            bool changed = false;
            foreach (var (key, value) in (ReadOnlySpan<(string, int)>)[("battle_x", _battleDrag.X), ("battle_y", _battleDrag.Y)])
            {
                var field = def.Field(key)!;
                if (LcfValue.Int(moved, field, true) == value) continue;
                LcfValue.SetInt(moved, field, value);
                changed = true;
            }
            if (changed) db.Touch(DbSections.Actors);
            _battleDrag = default;
        }

        var dl = ImGui.GetWindowDrawList();
        DrawBackground(dl, game, db, origin, BattleScreen, scale);
        int under = 0;
        Vector2 pickedMin = default, pickedMax = default, underMin = default, underMax = default;
        if (manual)
            foreach (int id in _battleActors)
            {
                if (!table.TryGetValue(id, out var actor)) continue;
                Vector2 middle = id == _battleDrag.Actor ? new Vector2(_battleDrag.X, _battleDrag.Y)
                    : new Vector2(LcfValue.Int(actor, def.Field("battle_x")!, true), LcfValue.Int(actor, def.Field("battle_y")!, true));
                Vector2 min = origin + (middle - BattlerSize * 0.5f) * scale;
                min = new Vector2(MathF.Round(min.X), MathF.Round(min.Y));
                Vector2 max = min + BattlerSize * scale;
                if (BattleIdle(game, db, actor) is { } idle)
                {
                    Vector2 frame = new(idle.Sheet.Width / 3f, idle.Sheet.Height / 8f), from = new(frame.X, idle.Index * frame.Y);
                    Vector2 all = new(idle.Sheet.Width, idle.Sheet.Height);
                    dl.AddImage(idle.Sheet.Ref, min, max, from / all, (from + frame) / all);
                }
                else dl.AddOutline(min, max, TroopLight);
                if (id == _battleActor) (pickedMin, pickedMax) = (min, max);
                if (hovered && Inside(pointer, min, max)) (under, underMin, underMax) = (id, min, max);
            }
        if (scale >= 1f) Sampling.Smooth(dl);
        if (pressed && under > 0)
        {
            int x = LcfValue.Int(table[under], def.Field("battle_x")!, true), y = LcfValue.Int(table[under], def.Field("battle_y")!, true);
            if (!work.ReadOnly) _battleDrag = (under, mouse - new Vector2(x, y), x, y);
            (_battleActor, pickedMin, pickedMax) = (under, underMin, underMax);
        }
        if (under > 0 && under != _battleActor) dl.AddOutline(underMin, underMax, TroopLight);
        if (manual && table.ContainsKey(_battleActor)) MarkPicked(dl, pickedMin, pickedMax);
        dl.PopClipRect();
        if (!work.ReadOnly && (under > 0 || _battleDrag.Actor > 0)) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
    }

    private void DrawActorBattleCommands(Database db)
    {
        if (!db.Table(DbSections.Actors).TryGetValue(_battleActor, out var actor)) return;
        bool was = _form.Touched;
        _form.Touched = false;
        DrawBattleCommands(_form.On(LcfSchema.Struct("Actor"), actor));
        if (_form.Touched) db.Touch(DbSections.Actors);
        _form.Touched = was;
    }

    private void DrawBattleDeath(Bound battle)
    {
        float inner = InnerGap;
        int handler = battle.Int("death_handler") != 0 ? 1 : 0;
        ImGui.BeginDisabled(work.ReadOnly);
        bool chosen = OptionRow.Radios(BattleDeaths, ref handler, wraps: false);
        ImGui.EndDisabled();
        if (chosen)
        {
            battle.Set("death_handler", handler);
            // RPG Maker 2003 writes this together with the other field, even though the game never reads it.
            battle.Set("death_handler_unused", handler);
        }
        ImGui.BeginDisabled(handler == 0);
        ImGui.SameLine(0, inner);
        battle.Pick("death_event");

        battle.Check("death_teleport", "Transfer player after death");
        int map = battle.Int("death_teleport_id"), x = battle.Int("death_teleport_x"), y = battle.Int("death_teleport_y"), face = battle.Int("death_teleport_face");
        uint field = ImGui.GetID("##death_teleport_place");
        ImGui.BeginDisabled(battle.Int("death_teleport") == 0 || work.ReadOnly);
        ImGui.SameLine(0, inner);
        if (ImGui.Button("Set...##death_teleport_place"))
            _battlePlace.Ask(field, "Transfer player after death", map, x, y, directions: BattleFacings, direction: face);
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        var of = (map, x, y, face, work.GameVersion, work.TranslationVersion);
        if (_battlePlaceLineOf != of)
            (_battlePlaceLineOf, _battlePlaceLine) =
                (of, work.Text!.Place(map, x, y) + (face >= 1 && face < BattleFacings.Length ? ", " + BattleFacings[face] : ""));
        TextFitted(Gray, _battlePlaceLine);
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        if (!_battlePlace.Took(field, out int node, out int toX, out int toY)) return;
        if (node != map) battle.Set("death_teleport_id", node);
        if (toX != x) battle.Set("death_teleport_x", toX);
        if (toY != y) battle.Set("death_teleport_y", toY);
        if (_battlePlace.Direction >= 0 && _battlePlace.Direction != face) battle.Set("death_teleport_face", _battlePlace.Direction);
    }
}
