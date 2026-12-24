namespace Ayumu_Yumeji.Lcf;

internal readonly record struct EffectSwap(int CommonEvent, int Line, int Depth, bool Back);

internal static class EffectSwaps
{
    private const int FewestToCompare = 3;

    public static List<EffectSwap> Of(Database db, List<Effect> effects)
    {
        var swaps = new List<EffectSwap>();
        if (effects.Count < FewestToCompare) return swaps;
        var owners = effects.SelectMany((effect, place) => effect.Items.Where(id => Effects.Usable(db, id)).Select(id => (Item: id, Place: place)))
                            .DistinctBy(owned => owned.Item).ToDictionary(owned => owned.Item, owned => owned.Place);
        foreach (var common in db.CommonEvents.Values)
            if (Array.Exists(common.Commands, c => c.Code == Cmd.Item)) Search(common.Id, common.Commands, CommandPart.Whole(common.Commands));
        return swaps.Exists(swap => !swap.Back) ? swaps : [];

        void Search(int id, EventCommand[] list, CommandPart part)
        {
            var steps = new List<(int Effect, bool Back, int End)>();
            for (int i = part.From, next; i < part.To; i = next)
            {
                next = CommandEdit.End(list, i);
                var last = new Dictionary<int, bool>();
                foreach (var c in list.AsSpan(i, next - i))
                    if (c.Code == Cmd.Item && c.Arg(1) == 0 && owners.TryGetValue(c.Arg(2), out int owner)) last[owner] = c.Arg(0) == 0;
                if (last.Count == 1) steps.AddRange(last.Select(one => (one.Key, one.Value, next)));
                else if (last.Count > 1 && list[i].Code == Cmd.Branch)
                {
                    var (then, otherwise) = CommandPart.Of(list, i);
                    Search(id, list, then);
                    if (otherwise is { } other) Search(id, list, other);
                }
            }
            foreach (var way in steps.GroupBy(step => step.Back))
                if (way.DistinctBy(step => step.Effect).Count() * 2 > effects.Count) swaps.Add(new EffectSwap(id, way.Last().End, part.Depth, way.Key));
        }
    }

    public static ILookup<int, int> Copies(Database db)
    {
        var given = new HashSet<(int From, int To)>();
        foreach (var common in db.CommonEvents.Values)
            for (int line = 0; line < common.Commands.Length; line++)
                if (Test.Of(common.Commands[line])?.Item is > 0 and var held)
                    foreach (var c in CommandPart.Of(common.Commands, line).Then.In(common.Commands))
                        if (c.GivenItem is > 0 and var with && with != held) given.Add((held, with));
        return given.Where(way => given.Contains((way.To, way.From))).ToLookup(way => way.From, way => way.To);
    }

    public static List<EffectSwap> Made(Database db)
    {
        var swaps = new List<EffectSwap>();
        foreach (var (made, back) in (ReadOnlySpan<(SharedEvent, bool)>)[(SharedEvent.GrayOut, false), (SharedEvent.MakeUsable, true)])
            if (made.In(db) is > 0 and var id) swaps.Add(new EffectSwap(id, EventCommand.Body(db.Commands(id)).Count, 0, back));
        return swaps;
    }

    public static int[] Add(NewRecords records, int[] items, List<EffectSwap> swaps)
    {
        if (swaps.Count == 0) return items;
        var db = records.Database;
        int item = items[0], grayedOut = !swaps.Exists(swap => swap.Back) ? 0
            : Array.Find(items, id => !Effects.Usable(db, id)) is > 0 and var known ? known : records.Copy(DbSections.Items, item, Effects.UsableOnMap, 0);
        (int From, int With) Exchanged(EffectSwap swap) => swap.Back ? (grayedOut, item) : (item, grayedOut);
        bool Missing(EffectSwap swap) => !Array.Exists(db.Commands(swap.CommonEvent), c => c.TakenItem == Exchanged(swap).From);
        foreach (var swap in swaps.Where(Missing).OrderByDescending(swap => swap.Line))
        {
            var to = new CommandWriter(db);
            var (from, with) = Exchanged(swap);
            to.If(Test.Has(from), () =>
            {
                to.Take(from);
                if (with > 0) to.Give(with);
            });
            db.SetCommands(swap.CommonEvent, CommandEdit.InsertAt(db.Commands(swap.CommonEvent), swap.Line, swap.Depth, to.Lines));
        }
        return grayedOut == 0 || items.Contains(grayedOut) ? items : [.. items, grayedOut];
    }
}
