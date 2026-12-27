namespace Ayumu_Yumeji.Lcf;

public sealed partial class DeltaMerge
{
    private enum Trace { Missing, Undone, Gone, Unclear, Edited, Here }

    private readonly record struct Merged(DeltaChange Change, Placed Was, bool Exact);

    private readonly Dictionary<string, (Placed Was, Trace Trace)> _lost = [];
    private readonly HashSet<(string Group, int Id)> _held = [];
    private List<DeltaChange> _here = [];
    private KeyValuePair<string, Placed>[] _remembered = [];
    private Lazy<(int Here, int Gone)> _proven = new(() => (0, 0));
    private Renumbering? _gameNumbers, _deltaNumbers;

    private Renumbering GameNumbers => _gameNumbers ??= Remembered(back: false);

    private Renumbering DeltaNumbers => _deltaNumbers ??= Remembered(back: true);

    private Renumbering Remembered(bool back) => new(
        _remembered.Select(merged => (Change: Numbered(merged.Key), merged.Value.To)).Where(merged => merged.Change != null && merged.To > 0 && merged.To != merged.Change.Id)
                   .Select(merged => (merged.Change!.Part, From: back ? merged.To : merged.Change.Id, To: back ? merged.Change.Id : merged.To)).GroupBy(number => number.Part)
                   .ToDictionary(part => part.Key, part => part.DistinctBy(number => number.From).ToDictionary(number => number.From, number => number.To)),
        _over.Encoding, _over.Database.Is2003);

    private void FindLost(List<DeltaChange> found, Func<DeltaChange, bool> exact)
    {
        _remembered = [.. _before];
        _proven = new(Proves);
        if (_unmarked) return;
        var things = new List<Merged>();
        foreach (var change in found)
            if (!IsNumber(change) && _before.TryGetValue(Key(change), out var was) && IsTrusted(change, was)) things.Add(new(change, was, exact(change)));
        var traced = things.Zip(Traces(things)).ToList();
        _here = [.. traced.Where(thing => thing.Second == Trace.Here).Select(thing => thing.First.Change)];
        var lost = traced.FindAll(thing => thing.Second is Trace.Undone or Trace.Gone or Trace.Unclear || thing.Second == Trace.Missing && _here.Count == 0);
        var maps = lost.Where(thing => thing.First.Change.Part == DeltaChange.MapPart).Select(thing => thing.First.Change.Id).ToHashSet();
        foreach (var ((change, was, _), trace) in lost)
            if ((trace != Trace.Unclear || change.Mergeable || Group(change) != null || maps.Contains(DeltaFolder.TranslatedMap(change))) && _before.Remove(Key(change))) _lost[Key(change)] = (was, trace);
    }

    private void HoldNumbers(List<DeltaChange> found)
    {
        foreach (var change in found)
            if (_before.TryGetValue(Key(change), out var was) && was.To != change.Id && Group(change) is { } group && IsTrusted(change, was)) _held.Add((group, was.To));
    }

    private bool IsHeld(DeltaChange change) => Group(change) is { } group && _held.Contains((group, change.Id));

    private bool IsTrusted(DeltaChange change, Placed was) =>
        !(was.Base == null && InPlaceOfMap(change, was.To)) && (_unmarked ? StillThere(change, was) : !IsNumber(change) || !IsForeign(change, was));

    private static bool IsNumber(DeltaChange change) => change is { Section: not null, Mergeable: false };

    private bool IsForeign(DeltaChange number, Placed was) =>
        HashOf(_game, number, was.To) is var now && !was.Untouched(now) && (now != null || number.Detail != DeltaFolder.UsedWithoutName || Taken(number.Part, was.To)) &&
        !_here.Exists(thing => thing.Mergeable && Scanned(thing)?.Uses(number.Part, number.Id) == true) && !UsedBeforeMerge(number, was.To) && !IsProven;

    private bool UsedBeforeMerge(DeltaChange number, int here) =>
        _lost.Any(lost => lost.Value.Was is var was && Numbered(lost.Key) is { Mergeable: true } thing && HashOf(_game, thing, was.To) == was.Before &&
                          Scanned(thing)?.Uses(number.Part, number.Id) == true && Scanned(_game, thing, was.To)?.Uses(number.Part, here) == true);

    private DeltaItem? StillSame(DeltaChange number)
    {
        if (number.Detail != DeltaFolder.UsedWithoutName || !_before.TryGetValue(Key(number), out var was) || IsTrusted(number, was) || UsedBefore(number, sure: false) == true ||
            was.To == number.Id && Uses(number.Part, number.Id) == Place.Shared || !MayStandFor(number, was.To)) return null;
        return new DeltaItem(number, DeltaAction.Renumber, [DeltaAction.Renumber, DeltaAction.Keep],
                             $"It was merged from {Theirs}{(was.To == number.Id ? "" : $" as {was.To:0000}")} before, and it can't be told whether this game still means the same thing by it.")
            { Match = was.To, Known = true, Unnamed = true };
    }

    private bool MayStandFor(DeltaChange number, int here)
    {
        var users = _remembered.Select(merged => (Change: Numbered(merged.Key), merged.Value.To))
                               .Where(merged => merged.Change is { Mergeable: true } thing && Scanned(thing)?.Uses(number.Part, number.Id) == true).ToList();
        return users.Count == 0 || users.Exists(merged => Scanned(_game, merged.Change!, merged.To)?.Uses(number.Part, here) == true);
    }

    private bool IsProven => _lost.Count == 0 && _proven.Value is (> 0, 0);

    private (int Here, int Gone) Proves()
    {
        var found = new bool?[_remembered.Length];
        Parallel.For(0, found.Length, Workers.Options(), at => found[at] = Numbered(_remembered[at].Key) is { } change && _remembered[at].Value is { Hash.Length: > 0 } was ? Proof(change, was) : null);
        return (found.Count(here => here == true), found.Count(here => here == false));
    }

    private bool? Proof(DeltaChange change, Placed was) => HashOf(_game, change, was.To) is not { } now ? was.Before is { Length: > 0 } ? null : false
        : IsAsMerged(change, was, now) ? was.Before != null && was.Before != now ? true : null : now == was.Before ? false : null;

    private bool IsAsMerged(DeltaChange change, Placed was, string now) =>
        was.Untouched(now) && (change.Part != DeltaChange.MapPart || HasItsEntry(was) || MapOf(_game, was.To) is not { } map || !IsBare(map) || IsNamed(change, was.To));

    private bool HasItsEntry(Placed map) => MapNode(map.To) is { } node && DeltaFolder.Hash(node) == map.Node;

    private bool IsNamed(DeltaChange change, int here) =>
        Holds((change.Section != null ? _over.Database.File : _over.Tree.File).Name) && Meaningful(change, Name(_over, change, change.Id)) is { } name && name == Name(_game, change, here);

    private static bool IsBare(Map map) => map.Events.Count == 0 && IsPlain(map);

    private Trace[] Traces(List<Merged> things)
    {
        var found = new Trace[things.Count];
        var context = Context;
        Parallel.For(0, things.Count, Workers.Options(), at => found[at] = TraceOf(things[at], context));
        if (!found.Any(trace => trace is Trace.Gone or Trace.Unclear or Trace.Edited)) return found;
        var (here, gone) = _proven.Value;
        bool proven = here > gone, likely = proven || here + found.Count(trace => trace == Trace.Edited) > gone + found.Count(trace => trace == Trace.Gone);
        return [.. found.Select(trace => trace switch
        {
            Trace.Edited => likely ? Trace.Here : Trace.Unclear,
            Trace.Gone or Trace.Unclear when proven => Trace.Here,
            _ => trace,
        })];
    }

    private Trace TraceOf(Merged thing, MergeContext context)
    {
        var (change, was, exact) = thing;
        if (HashOf(_game, change, was.To) is not { } now) return Trace.Missing;
        if (IsAsMerged(change, was, now)) return Trace.Here;
        if (now == was.Before || exact && now == change.Base) return Trace.Undone;
        if (change.Kind == DeltaKind.Added && (IsNamed(change, was.To) || HasItsEntry(was) && Meaningful(change, Name(_game, change, was.To)) != null)) return Trace.Edited;
        return LcfIO.Readable(() => Held(thing, context)) switch
        {
            null or (0, 0, _) => Trace.Unclear,
            (0, _, _) => change.Kind == DeltaKind.Changed && HashOf(_over, change, change.Id) == was.From ? Trace.Undone : Trace.Gone,
            var (taken, back, unclear) => taken > back + unclear ? Trace.Edited : Trace.Unclear,
        };
    }

    private Tally? Held(Merged thing, MergeContext context)
    {
        var (change, was, exact) = thing;
        bool added = change.Kind == DeltaKind.Added;
        if (change.Section is { } section)
        {
            if (!change.Mergeable || DeltaFolder.Record(_game, section, was.To) is not { } mine) return null;
            var plain = added ? BlankRecord.Of(section, _game.Database.Is2003, was.To) : exact ? _originals.Record(change, mine) : null;
            return plain != null && MergedRecord(section, change, was, plain) is var (record, own) ? new RecordMerge(section, plain, mine, record, own, was.LeftOut, again: false, context).Held(added) : null;
        }
        if (change.Part != DeltaChange.MapPart || DeltaFolder.MapBytes(_game, was.To) is not { } here || MergedMap(change, was) is not var (there, made, events)) return null;
        if (added) return Alike(Read(here), Read(there), edited: true) ? new(1, 0, 0) : IsBare(Read(there)) ? null : new(0, 1, 0);
        return exact && Load(_over, change.Id) is { } now && _originals.Map(change, now) is { } original
            ? new MapMerge(was.To, here, made, _ => there, events == null && was.Events is { } moved ? original.Without(moved.Keys) : original, was with { Events = events }, again: false, renames: false,
                           _reserved.Value, context).Held(added) : null;

        Map Read(byte[] lcf) => Map.FromBytes(lcf, "", was.To, _game.Encoding, _game.Database.Is2003);
    }

    private (byte[] There, byte[] Made, Dictionary<int, int>? Events)? MergedMap(DeltaChange change, Placed was) =>
        _merged?.Map(change.Id, was.Hash) is { } kept ? (kept, DeltaNumbers.MapBytes(kept, was.To), null)
            : Shows(change, was) && DeltaFolder.MapBytes(_over, change.Id) is { } made ? (GameNumbers.MapBytes(made, was.To), made, was.Events) : null;

    private (ChunkList There, ChunkList Made)? MergedRecord(DbSection section, DeltaChange change, Placed was, ChunkList plain) =>
        _merged?.Record(section, change.Id, was.Hash) is { } kept ? (kept, Renumbered(section, kept, plain, DeltaNumbers))
            : Shows(change, was) && DeltaFolder.Record(_over, section, change.Id) is { } made ? (Renumbered(section, made, plain, GameNumbers), made) : null;

    private bool Shows(DeltaChange change, Placed was) => _unmarked && change.Kind == DeltaKind.Added || HashOf(_over, change, change.Id) == was.From;

    private int StillAt(DeltaChange change)
    {
        if (!_unmarked || !_before.TryGetValue(Key(change), out var was) || Apart(change, was.To) || HashOf(_game, change, was.To) is not { } now || now == was.Before) return 0;
        bool same = HashOf(_over, change, change.Id) == was.From;
        bool still = IsNumber(change) ? UsedBefore(change, sure: !same) == true
            : same && IsAsMerged(change, was, now) || _proven.Value is var (here, gone) && here >= gone &&
              LcfIO.Readable(() => Held(new(change with { Kind = DeltaKind.Added }, was, Exact: false), Context)) switch
            {
                null => same && change.Part != DeltaChange.MapPart,
                var (taken, back, unclear) => taken > (same ? 0 : back + unclear),
            };
        return still ? was.To : 0;
    }

    private DeltaItem? AskAgain(DeltaChange change, Placed was, Trace trace, bool exact)
    {
        string why = trace == Trace.Unclear ? Edited : change.Kind == DeltaKind.Added ? NotHere : Gone;
        if (exact && change is { Kind: DeltaKind.Changed, Mergeable: true } && was.To == change.Id && Combine(change, was.To, was, exact) is { Whole: null } merge && !IsAnother(merge))
            return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Merge], why) { Match = was.To, Known = true, Compares = true, Merge = merge };
        if (trace == Trace.Undone && change.Kind == DeltaKind.Added && Group(change) != null)
            return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, was.To == change.Id ? DeltaAction.Take : DeltaAction.Update, .. Merges(change, was.To)], Gone)
                { Match = was.To, Known = true, Compares = change.Mergeable };
        var item = Afresh(change, exact);
        bool doubted = trace == Trace.Unclear && change is { Kind: DeltaKind.Added, Mergeable: true };
        if (item == null || item.Asks && !doubted || change.Kind == DeltaKind.Removed) return item;
        var anew = item.Options.Contains(DeltaAction.Renumber) ? DeltaAction.Renumber : DeltaAction.Take;
        return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, anew, .. doubted ? Merges(change, was.To) : []], why)
            { Match = doubted ? was.To : item.Match, Known = doubted, Compares = doubted || item.Compares, Merge = item.Merge };
    }
}
