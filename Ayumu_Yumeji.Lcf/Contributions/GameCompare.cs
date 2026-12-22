using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static class GameCompare
{
    public static List<(int Map, string What)> Changes(GameSnapshot mine, GameSnapshot theirs, CancellationToken cancel = default)
    {
        var changes = new List<(int, string)>();
        bool moved = !Transcode.Same(theirs.Encoding, mine.Encoding);
        foreach (var section in DbSections.All)
            if (!Same(section, mine, theirs)) changes.Add((0, section.Label + (section.Label.EndsWith('s') ? " differ" : " differs")));
        foreach (int id in mine.MapFiles.Keys.Union(theirs.MapFiles.Keys).Order())
        {
            cancel.ThrowIfCancellationRequested();
            if (!theirs.MapFiles.ContainsKey(id)) { changes.Add((id, "Only in this copy")); continue; }
            if (!mine.MapFiles.ContainsKey(id)) { changes.Add((id, "Only in the other copy")); continue; }
            Map here, there;
            try { (here, there) = (mine.LoadMap(id), theirs.LoadMap(id)); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException) { continue; }
            if (moved)
            {
                here.Reencode(Encoding.UTF8, null);
                there.Reencode(Encoding.UTF8, null);
            }
            var said = new List<string>();
            if (mine.Tree.Name(id) != theirs.Tree.Name(id)) said.Add($"named {theirs.Tree.Name(id)} in the other copy");
            said.AddRange(MapChanges(here, there, mine.Database.ChipsetName, theirs.Database.ChipsetName, " in the other copy"));
            if (said.Count > 0) changes.Add((id, Words.Capital(string.Join(", ", said))));
        }
        return changes;
    }

    internal static List<string> MapChanges(Map here, Map there, Func<int, string> ours, Func<int, string> theirs, string where = "")
    {
        bool sized = (here.Width, here.Height) != (there.Width, there.Height);
        int tiles = 0;
        for (int i = 0; !sized && i < here.Lower.Length; i++)
            if (here.Lower[i] != there.Lower[i] || here.Upper[i] != there.Upper[i]) tiles++;
        var deeds = here.Events.Keys.Union(there.Events.Keys).Select(id => MapMerge.Deed(here.Events.GetValueOrDefault(id), there.Events.GetValueOrDefault(id)));
        return Counted(tiles, MapMerge.Differing(here, there).Select(field => MapText.Changed(field, here, there, ours, theirs)), [.. deeds.OfType<EventDeed>()], where);
    }

    internal static List<string> Counted(int tiles, IEnumerable<string> settings, IReadOnlyList<EventDeed> deeds, string where = "")
    {
        var said = settings.ToList();
        if (tiles > 0) said.Add($"tiles changed on {Words.Counted(tiles, "square")}");
        void Say(string what, params ReadOnlySpan<EventDeed> which)
        {
            int count = 0;
            foreach (var deed in deeds)
                if (which.Contains(deed)) count++;
            if (count > 0) said.Add($"{Words.Counted(count, "event")} {what}");
        }
        Say("added" + where, EventDeed.Added);
        Say("removed" + where, EventDeed.Removed);
        Say("moved", EventDeed.Moved);
        Say("changed", EventDeed.Changed, EventDeed.MovedAndChanged);
        return said;
    }

    private static bool Same(DbSection section, GameSnapshot mine, GameSnapshot theirs)
    {
        var (here, there) = (mine.Database.Parts.GetValueOrDefault(section.Chunk), theirs.Database.Parts.GetValueOrDefault(section.Chunk));
        return Transcode.Same(mine.Encoding, theirs.Encoding) && here is { } a && there is { } b && a.Span.SequenceEqual(b.Span) || Told(mine, here).AsSpan().SequenceEqual(Told(theirs, there));

        byte[] Told(GameSnapshot of, ReadOnlyMemory<byte>? part)
        {
            part = Transcode.DatabasePart(section, part, of.Encoding, Encoding.UTF8, null);
            return section.IsTable ? RecordFields.Plain(LcfIO.ReadArray(part), LcfSchema.Struct(section.Struct), of.Is2003)
                : LcfIO.StructBytes(RecordFields.Plain(section, LcfIO.ReadStruct(part), of.Is2003));
        }
    }
}
