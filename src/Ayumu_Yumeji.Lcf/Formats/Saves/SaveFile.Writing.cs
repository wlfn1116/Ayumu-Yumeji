namespace Ayumu_Yumeji.Lcf;

public sealed partial class SaveFile
{
    private sealed record Parts(LcfFile File, ChunkList System, ChunkList Inventory, ChunkList Location, SortedDictionary<int, ChunkList> Actors);

    public byte[] ToBytes() => Edited().File.ToBytes();

    private Parts Edited()
    {
        var parts = new Parts(_parts.File.Copy(), [.. _parts.System], [.. _parts.Inventory], [.. _parts.Location], new(_parts.Actors));
        if (_systemDirty) WriteSystem(parts);
        if (_inventoryDirty) WriteInventory(parts);
        if (_locationDirty) WriteLocation(parts);
        if (_mapStateDropped) DropMapState(parts.File.Top);
        if (_actorsDirty) WriteActors(parts);
        return parts;
    }

    private void WriteSystem(Parts parts)
    {
        var system = parts.System;
        system.SetInt(0x1F, SwitchCount);
        system.Set(0x20, [.. Switches.Skip(1).Select(on => on ? (byte)1 : (byte)0)]);
        system.SetInt(0x21, VariableCount);
        system.Set(0x22, LcfIO.NumberBytes<int>(Variables.AsSpan(1)));
        parts.File.Top.Set(SystemChunk, LcfIO.StructBytes(system));
    }

    private void WriteInventory(Parts parts)
    {
        var inventory = parts.Inventory;
        inventory.SetInt(0x01, Party.Count);
        inventory.Set(0x02, LcfIO.NumberBytes<short>([.. Party.Select(id => (short)id)]));
        inventory.SetInt(0x0B, Items.Count);
        inventory.Set(0x0C, LcfIO.NumberBytes<short>([.. Items.Keys.Select(id => (short)id)]));
        inventory.Set(0x0D, [.. Items.Values.Select(count => (byte)count)]);
        inventory.Set(0x0E, [.. Items.Keys.Select(id => _itemUses.GetValueOrDefault(id))]);
        inventory.SetInt(0x15, Gold);
        parts.File.Top.Set(InventoryChunk, LcfIO.StructBytes(inventory));
    }

    private void WriteLocation(Parts parts)
    {
        var location = parts.Location;
        location.SetInt(0x0B, MapId);
        location.SetInt(0x0C, X);
        location.SetInt(0x0D, Y);
        location.SetInt(0x83, -1);
        foreach (int pan in (ReadOnlySpan<int>)[0x6F, 0x70, 0x71, 0x72, 0x73]) location.Drop(pan);
        parts.File.Top.Set(LocationChunk, LcfIO.StructBytes(location));
    }

    private void DropMapState(ChunkList top)
    {
        var info = LcfIO.ReadStruct(top.Get(MapInfoChunk));
        info.SetInt(0x01, _panX);
        info.SetInt(0x02, _panY);
        foreach (int field in (ReadOnlySpan<int>)[0x05, 0x0B, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26]) info.Drop(field);
        top.Set(MapInfoChunk, LcfIO.StructBytes(info));
        top.Drop(EventStateChunk);
    }

    private void WriteActors(Parts parts)
    {
        foreach (var (id, actor) in Actors)
        {
            var c = parts.Actors[id] = [.. parts.Actors[id]];
            if (actor.Name != null) c.Set(1, Encode(actor.Name));
            else if (c.Get(1) is { } named && !IsDefaultMark(named.Span)) c.Set(1, DefaultMark);
            if (actor.Title != null) c.Set(2, Encode(actor.Title));
            c.SetInt(0x1F, actor.Level);
            c.SetInt(0x20, actor.Exp);
            if (_fileActors.TryGetValue(id, out var file))
            {
                if (actor.HpBonus != file.HpBonus) c.SetInt(0x21, actor.HpBonus);
                if (actor.Hp != file.Hp) c.SetInt(0x47, actor.Hp);
            }
            c.SetInt(0x33, actor.Skills.Count);
            c.Set(0x34, LcfIO.NumberBytes<short>([.. actor.Skills]));
        }
        parts.File.Top.Set(ActorsChunk, LcfIO.ArrayBytes(parts.Actors));
    }

    public string? Write(string path, int keep, bool force = false)
    {
        bool own = string.Equals(Path.GetFullPath(path), Path.GetFullPath(File.Path), StringComparison.OrdinalIgnoreCase);
        var parts = Edited();
        var written = SafeWrite.Write(path, parts.File.ToBytes(), keep, own && !force ? File.Stamp : null);
        (File, _parts) = (new StoredFile(path, null, written.Stamp), parts);
        _systemDirty = _inventoryDirty = _locationDirty = _actorsDirty = _mapStateDropped = false;
        Keep();
        return written.Backup;
    }
}
