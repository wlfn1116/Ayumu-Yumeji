using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class Game
{
    private static readonly (string Name, int Type)[] NewBattleCommands = [("Attack", 0), ("Skill", 1), ("Defend", 3), ("Item", 4)];

    private static readonly string[] NewPoses =
        ["Idle", "Attack right", "Attack left", "Skill", "Dead", "Damage", "Dazed", "Defend", "Walk left", "Walk right", "Victory", "Item"];

    private static byte[] NewDatabase(Encoding encoding, bool is2003)
    {
        var top = new ChunkList();
        void Add(DbSection section, int count = 1, string firstName = "") =>
            top.Set(section.Chunk, LcfIO.ArrayBytes(NewRecords(count, firstName, encoding, section, is2003)));
        Add(DbSections.Actors, firstName: "Hero");
        Add(DbSections.Skills);
        Add(DbSections.Items);
        Add(DbSections.Enemies);
        Add(DbSections.Troops);
        Add(DbSections.Terrain, firstName: "Ground");
        Add(DbSections.Elements);
        Add(DbSections.States, firstName: "Fallen");
        Add(DbSections.Animations);
        Add(DbSections.Tilesets, firstName: "Tileset 1");
        top.Set(DbSections.Terms.Chunk, LcfIO.StructBytes([]));
        top.Set(DbSections.System.Chunk, LcfIO.StructBytes(NewSystem(is2003)));
        Add(DbSections.Switches, 20);
        Add(DbSections.Variables, 20);
        Add(DbSections.CommonEvents);
        if (is2003) Add2003(top, encoding);

        using var ms = new MemoryStream();
        LcfIO.WriteHeader(ms, "LcfDataBase");
        LcfIO.WriteStruct(ms, top);
        return ms.ToArray();
    }

    private static SortedDictionary<int, ChunkList> NewRecords(int count, string firstName, Encoding encoding, DbSection? of = null, bool is2003 = false)
    {
        var records = new SortedDictionary<int, ChunkList>();
        for (int id = 1; id <= count; id++) records[id] = of == null ? [] : BlankRecord.Of(of, is2003, id);
        if (firstName.Length > 0) records[1].Set(1, encoding.GetBytes(firstName));
        return records;
    }

    private static ChunkList NewSystem(bool is2003)
    {
        var system = new ChunkList();
        system.SetInt(0x15, 1);
        system.Set(0x16, LcfIO.NumberBytes<short>([1]));
        if (!is2003) return system;
        // RPG Maker 2003 marks its databases by writing 2003 here.
        system.SetInt(0x0A, 2003);
        LcfValue.SetNumbers(system, LcfSchema.Struct("System").Field("menu_commands")!, [1, 2, 3, 4, 5, 6, 7, 8]);
        return system;
    }

    private static void Add2003(ChunkList top, Encoding encoding)
    {
        // Every RPG Maker 2003 database has these three fields, empty.
        foreach (int unused in (ReadOnlySpan<int>)[0x1B, 0x1C, 0x1F]) top.Set(unused, []);

        foreach (var (section, name) in (ReadOnlySpan<(DbSection, string)>)[(DbSections.Actors, "Hero"), (DbSections.Classes, "")])
        {
            var records = NewRecords(1, name, encoding, section, is2003: true);
            var commands = LcfSchema.Struct(section.Struct).Field("battle_commands")!;
            records[1].Set(commands.Id, LcfIO.NumberBytes<int>(BattleCommandList(commands, Enumerable.Range(1, NewBattleCommands.Length))));
            top.Set(section.Chunk, LcfIO.ArrayBytes(records));
        }

        var list = new SortedDictionary<int, ChunkList>();
        for (int i = 0; i < NewBattleCommands.Length; i++)
        {
            var command = new ChunkList();
            command.Set(1, encoding.GetBytes(NewBattleCommands[i].Name));
            if (NewBattleCommands[i].Type != 0) command.SetInt(2, NewBattleCommands[i].Type);
            list[i + 1] = command;
        }
        var battle = new ChunkList();
        battle.Set(LcfSchema.Struct("BattleCommands").Field("commands")!.Id, LcfIO.ArrayBytes(list));
        top.Set(DbSections.Battle.Chunk, LcfIO.StructBytes(battle));

        var poses = NewRecords(BattlerPoses, "", encoding);
        for (int i = 0; i < NewPoses.Length; i++) poses[i + 1].Set(1, encoding.GetBytes(NewPoses[i]));
        var battlers = NewRecords(1, "", encoding);
        var battler = LcfSchema.Struct("BattlerAnimation");
        battlers[1].Set(battler.Field("poses")!.Id, LcfIO.ArrayBytes(poses));
        battlers[1].Set(battler.Field("weapons")!.Id, LcfIO.ArrayBytes(NewRecords(BattlerWeapons, "", encoding)));
        top.Set(DbSections.BattlerAnimations.Chunk, LcfIO.ArrayBytes(battlers));
    }
}
