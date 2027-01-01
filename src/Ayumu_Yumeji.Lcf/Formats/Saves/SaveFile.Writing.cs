namespace Ayumu_Yumeji.Lcf;

public sealed partial class SaveFile
{
    private sealed record Parts(LcfFile File, ChunkList System, ChunkList Inventory, ChunkList Location, SortedDictionary<int, ChunkList> Actors);

    private sealed record Arrival(MapInfo? Music, bool Teleport, bool Escape, bool Save);

    public byte[] ToBytes() => Edited().File.ToBytes();

    private Parts Edited()
    {
        var parts = new Parts(_parts.File.Copy(), [.. _parts.System], [.. _parts.Inventory], [.. _parts.Location], new(_parts.Actors));
        if (_arrival != null) Arrive(parts, _arrival);
        if (_systemDirty) WriteSystem(parts);
        if (_inventoryDirty) WriteInventory(parts);
        if (_locationDirty) WriteLocation(parts);
        if (_mapStateDropped) DropMapState(parts.File.Top);
        if (_actorsDirty) WriteActors(parts);
        WriteTitle(parts.File.Top);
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
        foreach (var (timer, seconds) in _timers) inventory.SetInt(TimerField(timer), (int)Math.Min(int.MaxValue, (seconds + 1L) * Fps - 1));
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

    private void Arrive(Parts parts, Arrival at)
    {
        var (system, top) = (parts.System, parts.File.Top);
        system.SetInt(0x79, at.Teleport ? 1 : 0);
        system.SetInt(0x7A, at.Escape ? 1 : 0);
        system.SetInt(0x7B, at.Save ? 1 : 0);
        if (at.Music is { } info)
        {
            var music = new ChunkList(info.MusicSound);
            music.Set(1, Encode(info.Music));
            system.Set(0x4B, LcfIO.StructBytes(music));
        }
        top.Set(SystemChunk, LcfIO.StructBytes(system));
        if (top.Get(PicturesChunk) is not { } pictures) return;
        var kept = LcfIO.ReadArray(pictures);
        foreach (int id in kept.Where(picture => (picture.Value.Int(0x1B, 1) & 1) != 0).Select(picture => picture.Key).ToList()) kept.Remove(id);
        top.Set(PicturesChunk, LcfIO.ArrayBytes(kept));
    }

    private void DropMapState(ChunkList top)
    {
        var info = LcfIO.ReadStruct(top.Get(MapInfoChunk));
        info.SetInt(0x01, _panX);
        info.SetInt(0x02, _panY);
        foreach (int field in (ReadOnlySpan<int>)[0x03, 0x05, 0x0B, 0x15, 0x16, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26]) info.Drop(field);
        top.Set(MapInfoChunk, LcfIO.StructBytes(info));
        top.Drop(EventStateChunk);
    }

    private void WriteActors(Parts parts)
    {
        foreach (var (id, actor) in Actors)
        {
            var c = parts.Actors[id] = [.. parts.Actors[id]];
            var file = _fileActors[id];
            if (actor.Name != file.Name) c.Set(1, actor.Name == null ? DefaultMark : Encode(actor.Name));
            if (actor.Level != file.Level) c.SetInt(0x1F, actor.Level);
            if (actor.Exp != file.Exp) c.SetInt(0x20, actor.Exp);
            if (actor.HpBonus != file.HpBonus) c.SetInt(0x21, actor.HpBonus);
            if (actor.Hp != file.Hp) c.SetInt(0x47, actor.Hp);
            if (!actor.Equipment.AsSpan().SequenceEqual(file.Equipment)) c.Set(0x3D, LcfIO.NumberBytes<short>(actor.Equipment));
            if (actor.Skills.SequenceEqual(file.Skills)) continue;
            c.SetInt(0x33, actor.Skills.Count);
            c.Set(0x34, LcfIO.NumberBytes<short>([.. actor.Skills]));
        }
        parts.File.Top.Set(ActorsChunk, LcfIO.ArrayBytes(parts.Actors));
    }

    private void WriteTitle(ChunkList top)
    {
        if ((_hero == _fileHero && _faces == null) || top.Get(TitleChunk) is not { } raw) return;
        var title = LcfIO.ReadStruct(raw);
        if (_hero.Name != _fileHero.Name) title.Set(0x0B, Encode(_hero.Name));
        if (_hero.Level != _fileHero.Level) title.SetInt(0x0C, _hero.Level);
        if (_hero.Hp != _fileHero.Hp) title.SetInt(0x0D, _hero.Hp);
        for (int i = 0; _faces != null && i < MostParty; i++)
        {
            int field = 0x15 + i * 2;
            title.Drop(field);
            title.Drop(field + 1);
            if (i >= _faces.Length) continue;
            title.Set(field, _faces[i].Name);
            title.SetInt(field + 1, _faces[i].Index);
        }
        top.Set(TitleChunk, LcfIO.StructBytes(title));
    }

    public string? Write(string path, int keep, bool force = false)
    {
        bool own = string.Equals(Path.GetFullPath(path), Path.GetFullPath(File.Path), OnDisk.PathCase);
        var parts = Edited();
        var written = SafeWrite.Write(path, parts.File.ToBytes(), keep, own && !force ? File.Stamp : null);
        (File, _parts) = (new StoredFile(path, null, written.Stamp), parts);
        _systemDirty = _inventoryDirty = _locationDirty = _actorsDirty = _mapStateDropped = false;
        _arrival = null;
        Keep();
        return written.Backup;
    }
}
