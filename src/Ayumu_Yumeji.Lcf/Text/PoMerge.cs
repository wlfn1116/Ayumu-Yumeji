namespace Ayumu_Yumeji.Lcf;

internal sealed record MergeResult(PoFile File, PoFile? StaleFile, int Added, int Changed, int Stale);

internal static class PoMerge
{
    private static void Index<TKey>(Dictionary<TKey, List<PoEntry>> map, TKey key, PoEntry entry) where TKey : notnull
    {
        if (!map.TryGetValue(key, out var list)) map[key] = list = [];
        list.Add(entry);
    }

    private static (string Context, string Where) PlaceKey(PoEntry entry) => (entry.Context ?? "", string.Join('\n', entry.Notes));

    private static (string Context, int Event, int Page, int Command) GroupKey(PoEntry entry) =>
        (entry.Context ?? "", entry.Place.Event, entry.Place.Page, entry.Command);

    public static MergeResult Run(PoFile fresh, PoFile? old, PoFile? stale)
    {
        List<PoEntry> pool = [.. old?.Entries ?? [], .. stale?.Entries ?? []];
        var used = new HashSet<PoEntry>(ReferenceEqualityComparer.Instance);
        var merged = new PoEntry[fresh.Entries.Count];
        var left = MatchTexts(fresh.Entries, pool, used, merged);
        int changed = MatchPlaces(fresh.Entries, left, [.. pool.Where(e => e.Translated && !used.Contains(e))], used, merged);

        var result = PoFile.Fresh(fresh.File.Name, merged);
        if (old != null)
        {
            result.Reheader(old);
            result.Keep(old);
        }
        var staleFile = StaleFile(fresh.File.Name, pool, old, stale, used, out int arrived);
        return new(result, staleFile, left.Count - changed, changed, arrived);
    }

    private static List<int> MatchTexts(IReadOnlyList<PoEntry> fresh, List<PoEntry> pool, HashSet<PoEntry> used, PoEntry[] merged)
    {
        var byKey = new Dictionary<(string, string), List<PoEntry>>();
        var byText = new Dictionary<string, List<PoEntry>>();
        foreach (var entry in pool)
        {
            Index(byKey, (entry.Context ?? "", entry.Original), entry);
            if (entry.Translated) Index(byText, entry.Original, entry);
        }
        var left = new List<int>();
        for (int i = 0; i < merged.Length; i++)
        {
            var entry = fresh[i];
            byKey.TryGetValue((entry.Context ?? "", entry.Original), out var same);
            if (same != null) used.UnionWith(same);
            var slot = same?[0];
            var source = same?.FirstOrDefault(e => e.Translated);
            if (source == null && byText.TryGetValue(entry.Original, out var alike)) source = alike.FirstOrDefault(e => e.Context == entry.Context) ?? alike[0];
            source ??= slot;
            if (source == null)
            {
                left.Add(i);
                continue;
            }
            used.Add(source);
            merged[i] = slot != null && ReferenceEquals(slot, source) && slot.Notes.SequenceEqual(entry.Notes) ? slot : entry.Carrying(source, slot ?? source, changed: false);
        }
        return left;
    }

    private static int MatchPlaces(IReadOnlyList<PoEntry> fresh, List<int> left, List<PoEntry> unused, HashSet<PoEntry> used, PoEntry[] merged)
    {
        var atPlace = new Dictionary<(string, string), List<PoEntry>>();
        var inGroup = new Dictionary<(string, int, int, int), List<PoEntry>>();
        foreach (var entry in unused)
        {
            Index(atPlace, PlaceKey(entry), entry);
            if (entry.Place.Line > 0) Index(inGroup, GroupKey(entry), entry);
        }
        foreach (var list in inGroup.Values) list.Sort((a, b) => a.Place.Line.CompareTo(b.Place.Line));
        var floors = new Dictionary<(string, int, int, int), int>();
        int changed = 0;
        foreach (int i in left)
        {
            var entry = fresh[i];
            var found = atPlace.GetValueOrDefault(PlaceKey(entry))?.FirstOrDefault(e => !used.Contains(e));
            if (found == null && entry.Place.Line > 0 && inGroup.TryGetValue(GroupKey(entry), out var group))
            {
                int best = Nearest(group, floors.GetValueOrDefault(GroupKey(entry)), entry.Place.Line, used);
                if (best >= 0) (found, floors[GroupKey(entry)]) = (group[best], best + 1);
            }
            merged[i] = found == null ? entry : entry.Carrying(found, found, changed: true);
            if (found == null) continue;
            used.Add(found);
            changed++;
        }
        return changed;
    }

    private static int Nearest(List<PoEntry> group, int from, int line, HashSet<PoEntry> used)
    {
        int best = -1;
        for (int i = from; i < group.Count; i++)
            if (!used.Contains(group[i]) && (best < 0 || Math.Abs(group[i].Place.Line - line) < Math.Abs(group[best].Place.Line - line))) best = i;
        return best;
    }

    private static PoFile? StaleFile(string name, List<PoEntry> pool, PoFile? old, PoFile? stale, HashSet<PoEntry> used, out int arrived)
    {
        var lost = stale?.Entries.Where(e => !used.Contains(e)).ToList() ?? [];
        var fromOld = new HashSet<PoEntry>(old?.Entries ?? [], ReferenceEqualityComparer.Instance);
        var arrivals = pool.Where(e => e.Translated && !used.Contains(e) && fromOld.Contains(e)).DistinctBy(e => (e.Context, e.Original, e.Text)).ToList();
        arrived = arrivals.Count;
        if (arrived == 0 && stale == null) return null;
        var file = PoFile.Fresh(PoFile.StaleName(name), [.. lost, .. arrivals.Where(e => !lost.Any(l => l.Context == e.Context && l.Original == e.Original && l.Text == e.Text))]);
        if ((stale ?? old) is { } before) file.Reheader(before);
        if (stale != null) file.Keep(stale);
        return file;
    }
}
