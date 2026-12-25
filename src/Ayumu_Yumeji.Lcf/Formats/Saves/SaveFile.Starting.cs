using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class SaveFile
{
    private const int VehicleChunks = 0x68, Left = 3, MoveSpeed = 0x25;
    private static readonly int LastOfNewGame = VehicleChunks + MapTree.VehicleNames.Length;

    public static SaveFile Of(PageOverlay state, Game game)
    {
        var save = PageRules.SaveBeneath(state)?.Copy() ?? NewGame(game);
        foreach (var (kind, id, value) in state.Facts.Where(fact => state.Beneath(fact.Kind, fact.Id) != fact.Value).OrderBy(fact => fact.Value)) save.Set(kind, id, value);
        return save;
    }

    private SaveFile Copy() => Of(Edited().File, _gameEncoding);

    private static SaveFile Of(LcfFile file, Encoding encoding)
    {
        var save = new SaveFile { _gameEncoding = encoding };
        save.Read(file);
        return save;
    }

    private static SaveFile NewGame(Game game)
    {
        var file = LcfFile.New(Header);
        var system = game.Database.Single(DbSections.System);
        var def = LcfSchema.Struct("System");
        for (int who = 1; who <= MapTree.VehicleNames.Length; who++)
        {
            var (map, x, y) = game.Tree.StartOf(who);
            string name = MapTree.VehicleNames[who - 1].ToLowerInvariant();
            var vehicle = new ChunkList();
            vehicle.SetInt(0x0B, map);
            vehicle.SetInt(0x0C, x);
            vehicle.SetInt(0x0D, y);
            vehicle.SetInt(0x15, Left);
            vehicle.SetInt(0x16, Left);
            vehicle.SetInt(MoveSpeed, who == MapTree.VehicleNames.Length ? 5 : 4);
            if (system.Get(def.Field(name + "_name")!.Id) is { } graphic) vehicle.Set(0x49, graphic);
            vehicle.SetInt(0x4A, LcfValue.Int(system, def.Field(name + "_index")!, game.Database.Is2003));
            file.Top.Set(VehicleChunks + who, LcfIO.StructBytes(vehicle));
        }
        var player = new ChunkList();
        player.SetInt(MoveSpeed, new EffectSystem(game.Database).NormalSpeed);
        file.Top.Set(LocationChunk, LcfIO.StructBytes(player));
        var save = Of(file, game.Encoding);
        foreach (int actor in Database.InitialParty(system.Get(0x16))) save.SetInParty(actor, true);
        return save;
    }

    public bool Set(NeedKind kind, int id, int value)
    {
        bool on = value != 0;
        if (kind == NeedKind.Actor) return SetInParty(id, on);
        if (kind == NeedKind.Switch) SetSwitch(id, on);
        else if (kind == NeedKind.Variable) SetVariable(id, value);
        else if (kind == NeedKind.Other) SetTimer(id, value);
        else
        {
            SetItem(id, on ? Math.Max(1, ItemCount(id)) : 0);
            if (!on) Unequip(id);
        }
        return true;
    }
}
