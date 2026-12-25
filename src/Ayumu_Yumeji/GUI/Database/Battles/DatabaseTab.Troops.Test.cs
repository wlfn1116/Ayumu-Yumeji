using System.Runtime.CompilerServices;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private const int TestMost = 4;
    private static readonly string[] TestWorn = ["weapon_id", "shield_id", "armor_id", "helmet_id", "accessory_id"];
    private static readonly StructDef TestBattlerDef = LcfSchema.Struct("TestBattler");
    private readonly ChunkList[] _testMembers = [[], [], [], []];
    private int _testSize, _testMember, _testTroop;
    private bool _testShowMember;
    private int _testTerrain, _testFormation, _testCondition;
    private static readonly string[] TestFormations = LcfSchema.Choices("System_BattleFormation");
    private static readonly string[] TestConditions = LcfSchema.Choices("System_BattleCondition");
    private static readonly string[] TestFields = ["battletest_terrain", "battletest_formation", "battletest_condition"];
    private readonly List<int>[] _testItems = [[], [], [], [], []];
    private (int Version, int Actor) _testItemsFor;
    private readonly int[] _testStats = [-1, -1, -1, -1, -1, -1];
    private readonly string[] _testStatsText = ["", "", "", "", "", ""];

    private void DrawBattleTest(Game game, Database db, bool open)
    {
        if (open) OpenBattleTest(db);
        if (!BeginDialog("Battle test")) return;
        bool was = _form.Touched;

        InlineLabel("Party size");
        int size = _testSize;
        if (ImGui.RadioButton("Not set", size == 0)) size = 0;
        for (int members = 1; members <= TestMost; members++)
        {
            ImGui.SameLine();
            if (ImGui.RadioButton(AnimationNumbers[members], size == members)) size = members;
        }
        if (size != _testSize) SetTestSize(db, size);
        ImGui.SameLine(0, Em(2f));
        bool start = Glyphs.Button("Start test", Glyph.Play);
        if (db.Is2003 && RecordForm.OpenRows("##battlefield")) DrawBattlefield();
        if (_testSize > 0) DrawTestMembers(db);

        ImGui.Spacing();
        bool ok = Theme.PrimaryButton("OK", DialogButton);
        ImGui.SameLine();
        bool cancel = ImGui.Button("Cancel", DialogButton) || EscapePressed();
        if (start || ok) StoreBattleTest(game, db, background: start);
        if (ok || cancel) ImGui.CloseCurrentPopup();
        _form.Touched = was;
        Playtest.DrawProblem(work, onDialog: true);
        ImGui.EndPopup();
        if (!start) return;
        work.SaveDatabase();
        if (!db.Dirty) work.BattleTest(_testTroop);
    }

    private void OpenBattleTest(Database db)
    {
        var def = LcfSchema.Struct("System");
        var system = db.Single(DbSections.System);
        int held = 0;
        foreach (var member in _form.Records(def, system, "battletest_data").Values)
            if (held < TestMost) _testMembers[held++] = Copy(member);
        (_testSize, _testMember, _testShowMember, _testTroop) = (held, 0, true, _picked.GetValueOrDefault(_section.Key));
        (_testTerrain, _testFormation, _testCondition) =
            (_form.Int(def, system, TestFields[0]), _form.Int(def, system, TestFields[1]), _form.Int(def, system, TestFields[2]));
        ImGui.OpenPopup("Battle test");
    }

    private void DrawBattlefield()
    {
        RecordForm.Row("Terrain");
        ImGui.BeginDisabled(_testFormation != 0);
        _form.Pick("##test_terrain", "Terrain", ref _testTerrain, Em(15f), none: _testTerrain < 1);
        ImGui.EndDisabled();
        RecordForm.Row("Field depth");
        OptionRow.Radios(TestFormations, ref _testFormation, wraps: false);
        RecordForm.Row("Battle formation");
        ImGui.SetNextItemWidth(Em(15f));
        Dropdown("##test_condition", ref _testCondition, TestConditions);
        RecordForm.CloseRows();
    }

    private void DrawTestMembers(Database db)
    {
        ImGui.SeparatorText("Status");
        if (ImGui.BeginTabBar("##members"))
        {
            for (int at = 0; at < _testSize; at++)
            {
                var flags = _testShowMember && at == _testMember ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
                if (!ImGui.BeginTabItem(Id("Member ", AnimationNumbers[at + 1]), ref Unsafe.NullRef<bool>(), flags)) continue;
                if (!_testShowMember) _testMember = at;
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
        }
        _testShowMember = false;
        _testMember = Math.Clamp(_testMember, 0, _testSize - 1);
        ImGui.PushID(_testMember);
        DrawTestMember(db, _testMembers[_testMember]);
        ImGui.PopID();
    }

    private void SetTestSize(Database db, int size)
    {
        int actors = Math.Max(1, work.Records(DbSections.Actors).Count);
        for (int at = _testSize; at < size; at++)
        {
            int actor = 1;
            for (int before = 0; before < at; before++)
            {
                if (_form.Int(TestBattlerDef, _testMembers[before], "actor_id") != actor) continue;
                (actor, before) = (actor + 1, -1);
            }
            _testMembers[at] = [];
            ResetTestMember(db, _testMembers[at], Math.Min(actor, actors));
        }
        _testSize = size;
        if (size > 0) (_testMember, _testShowMember) = (Math.Min(_testMember, size - 1), true);
    }

    private void ResetTestMember(Database db, ChunkList record, int actor)
    {
        var actorDef = LcfSchema.Struct("Actor");
        var member = _form.On(TestBattlerDef, record);
        db.Table(DbSections.Actors).TryGetValue(actor, out var of);
        short[] worn = of != null ? _form.Shorts(actorDef, of, "initial_equipment") : [];
        member.Set("actor_id", actor);
        member.Set("level", of != null ? _form.Int(actorDef, of, "initial_level") : 1);
        for (int slot = 0; slot < TestWorn.Length; slot++) member.Set(TestWorn[slot], slot < worn.Length ? worn[slot] : 0);
    }

    // Some files have stray bits above the item number. The game ignores them, so they are masked off here too.
    private int TestItem(ChunkList member, int slot) => _form.Int(TestBattlerDef, member, TestWorn[slot]) & 0xFFFF;

    private List<int>[] TestItems(Database db, int actor, bool dual)
    {
        if (_testItemsFor == (db.Version, actor)) return _testItems;
        _testItemsFor = (db.Version, actor);
        var wearable = ActorStats.Wearable(db, actor);
        for (int slot = 0; slot < _testItems.Length; slot++)
        {
            _testItems[slot].Clear();
            _testItems[slot].AddRange(wearable[slot]);
        }
        if (dual)
        {
            _testItems[1].Clear();
            _testItems[1].AddRange(_testItems[0]);
        }
        return _testItems;
    }

    private void DrawTestMember(Database db, ChunkList record)
    {
        var actorDef = LcfSchema.Struct("Actor");
        var member = _form.On(TestBattlerDef, record);
        float inner = InnerGap, list = Em(15f);
        int actor = member.Int("actor_id"), picked = actor;
        InlineLabel("Name", inner);
        if (_form.Pick("##actor", "Actor", ref picked, list))
        {
            ResetTestMember(db, record, picked);
            actor = picked;
        }
        db.Table(DbSections.Actors).TryGetValue(actor, out var of);
        int first = of != null ? _form.Int(actorDef, of, "initial_level") : 1, top = of != null ? Math.Max(first, _form.Int(actorDef, of, "final_level")) : first;
        ImGui.SameLine();
        ImGui.TextUnformatted("Level");
        ImGui.SameLine(0, inner);
        member.Number("level", first, top, ShortNumberWidth);
        ImGui.SameLine();
        if (ImGui.Button("Reset to default")) ResetTestMember(db, record, actor);

        bool dual = of != null && _form.Int(actorDef, of, "two_weapon") != 0;
        var items = TestItems(db, actor, dual);
        var names = work.Records(DbSections.Items);
        float label = LabelWidth(Worn);
        if (!ImGui.BeginTable("##member", 2, ImGuiTableFlags.SizingFixedFit)) return;
        ImGui.TableSetupColumn("##worn", ImGuiTableColumnFlags.WidthFixed, label + list);
        ImGui.TableSetupColumn("##stats", ImGuiTableColumnFlags.WidthFixed, Em(11f));
        ImGui.TableNextColumn();
        ImGui.SeparatorText("Equipment");
        for (int slot = 0; slot < TestWorn.Length; slot++)
        {
            FormLabel(slot == 1 && dual ? Worn[0] : Worn[slot], label);
            int item = TestItem(record, slot);
            ImGui.SetNextItemWidth(list);
            if (NamePicker.Among(Id("##", TestWorn[slot]), ref item, names, items[slot])) member.Set(TestWorn[slot], item);
        }

        int[] stats = ActorStats.Of(work.Game!, actor, member.Int("level"), [.. Enumerable.Range(0, TestWorn.Length).Select(slot => TestItem(record, slot))]);
        ImGui.TableNextColumn();
        ImGui.SeparatorText("Actor stats");
        if (BeginFacts("##stats"))
        {
            for (int stat = 0; stat < stats.Length; stat++)
            {
                if (_testStats[stat] != stats[stat]) (_testStats[stat], _testStatsText[stat]) = (stats[stat], stats[stat].ToString());
                Fact(CurveEditor.Names[stat], _testStatsText[stat]);
            }
            EndFacts();
        }
        ImGui.EndTable();
    }

    private void StoreBattleTest(Game game, Database db, bool background)
    {
        var def = LcfSchema.Struct("System");
        var system = db.Single(DbSections.System);
        var held = _form.Records(def, system, "battletest_data");
        var party = new SortedDictionary<int, ChunkList>();
        bool same = held.Count == _testSize;
        for (int at = 0; at < _testSize; at++)
        {
            var member = Copy(_testMembers[at]);
            held.TryGetValue(at + 1, out var before);
            foreach (var field in TestBattlerDef.Fields)
            {
                int value = LcfValue.Int(member, field, db.Is2003);
                same &= before != null && LcfValue.Int(before, field, db.Is2003) == value;
                if (value == field.DefaultFor(db.Is2003)) member.Drop(field.Id);
            }
            party[at + 1] = member;
        }
        bool changed = false;
        if (!same)
        {
            _form.StoreRecords(def, system, "battletest_data", party);
            changed = true;
        }
        string shown = TroopBackdrop(game, db);
        if (background && shown.Length > 0 && shown != _form.Str(def, system, "battletest_background"))
        {
            _form.Set(def, system, "battletest_background", shown);
            changed = true;
        }
        if (db.Is2003)
        {
            ReadOnlySpan<int> set = [_testTerrain, _testFormation, _testCondition];
            for (int i = 0; i < TestFields.Length; i++)
            {
                if (_form.Int(def, system, TestFields[i]) == set[i]) continue;
                _form.Set(def, system, TestFields[i], set[i]);
                changed = true;
            }
        }
        if (changed) db.Touch(DbSections.System);
    }
}
