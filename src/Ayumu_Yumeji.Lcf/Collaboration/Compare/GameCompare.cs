using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed record CopyChange(int Map, string Part, string What, bool Inside = false);

public static class GameCompare
{
    public static List<CopyChange> Changes(Game mine, Game theirs, CancellationToken cancel = default)
    {
        var changes = new List<CopyChange>();
        var (here, there) = (GameSnapshot.Take(mine), GameSnapshot.Take(theirs));
        foreach (var section in DbSections.All)
            if (!Same(section, here, there)) changes.Add(new(0, "Database", section.Label + (section.Label.EndsWith('s') ? " differ" : " differs")));
        if (DeltaFolder.StartFields(mine.Tree, theirs.Tree) is { Length: > 0 } starts) changes.Add(new(0, "Start position", starts));
        foreach (int id in mine.MapFiles.Keys.Union(theirs.MapFiles.Keys).Union(mine.Tree.Maps.Keys).Union(theirs.Tree.Maps.Keys).Where(id => id > 0).Order())
        {
            cancel.ThrowIfCancellationRequested();
            var (area, other) = (IsArea(mine, id), IsArea(theirs, id));
            if (area != other)
            {
                changes.Add(new(id, "", area == null ? "Only in the other copy" : other == null ? "Only in this copy"
                    : area == true ? "An area in this copy, a map in the other copy" : "A map in this copy, an area in the other copy"));
                continue;
            }
            var (contents, inside) = area == false ? Contents(mine, theirs, id) : ([], false);
            List<string> said = [.. Entry(mine, theirs, id), .. contents];
            if (said.Count > 0) changes.Add(new(id, "", Words.Capital(string.Join(", ", said)), inside));
        }
        return changes;
    }

    private static bool? IsArea(Game copy, int id) => DeltaFolder.HasMap(copy, id) ? false : copy.Tree.Maps.TryGetValue(id, out var node) && node.IsArea ? true : null;

    private static List<string> Entry(Game mine, Game theirs, int id)
    {
        if (!mine.Tree.Maps.TryGetValue(id, out var here)) return theirs.Tree.Maps.ContainsKey(id) ? ["only in the other copy's map tree"] : [];
        if (!theirs.Tree.Maps.TryGetValue(id, out var there)) return ["only in this copy's map tree"];
        List<string> said = here.Name == there.Name ? [] : [$"{(there.Name.Length > 0 ? $"named {there.Name}" : "without a name")} in the other copy"];
        if (DeltaFolder.NodeFields(mine, theirs, id, named: false) is not DeltaFolder.SavedDifferently and var fields) said.Add(fields);
        return said;
    }

    private static (List<string> Said, bool Inside) Contents(Game mine, Game theirs, int id)
    {
        var (here, there) = (Read(mine), Read(theirs));
        if (here == null && there == null && DeltaFiles.SameContents(mine.MapFiles[id], theirs.MapFiles[id])) return ([], false);
        if (here == null || there == null) return ([$"can't be read in {(here != null ? "the other copy" : there != null ? "this copy" : "either copy")}"], false);
        var said = MapChanges(here, there, mine.Database.ChipsetName, theirs.Database.ChipsetName, " in the other copy");
        return (said, said.Count > 0);

        Map? Read(Game copy) => LcfIO.Readable(() =>
        {
            var map = copy.LoadMap(id);
            if (!Transcode.Same(theirs.Encoding, mine.Encoding)) map.Reencode(Encoding.UTF8, null);
            return map;
        });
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
