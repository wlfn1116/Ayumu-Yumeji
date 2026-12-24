namespace Ayumu_Yumeji.Lcf;

public sealed class EventPlan
{
    private readonly record struct Settled<T>(T State, bool ByHand, bool Kept, bool Clashes);

    private readonly NewRecords _live;
    private readonly IReadOnlySet<PlanPlace> _dropped;
    private readonly List<Planned> _places = [];
    private readonly List<EventChange> _events = [];
    private readonly List<(DbSection Section, int Id, ChunkList? State)> _records = [];

    public EventPlan(NewRecords live, Drafted made, Drafted wanted, IReadOnlySet<PlanPlace> dropped)
    {
        (_live, _dropped, After, Outside) = (live, dropped, wanted.Database, wanted.Outside);
        foreach (var (section, id) in wanted.Records.Keys.Union(made.Records.Keys)) Take(section, id, made.Records, wanted.Records);
        foreach (var on in wanted.Events.Keys.Union(made.Events.Keys).GroupBy(at => at.Map))
        {
            var moved = on.Where(wanted.Events.ContainsKey).Select(at => wanted.Events[at]).Where(change => change.Moves).ToArray();
            foreach (var at in on) Take(live.On(at.Map)!.Map, at.Id, made.Events.GetValueOrDefault(at), wanted.Events.TryGetValue(at, out var change) ? change : null, moved);
        }
        Places = [.. _places.OrderBy(place => place.Step != PlanStep.None ? 0 : place.ByHand ? 1 : 2).ThenBy(place => place.Place.Section?.Chunk ?? int.MaxValue).ThenBy(place => place.Place.Map).ThenBy(place => place.Place.Id)];
    }

    public IReadOnlyList<Planned> Places { get; }
    public IReadOnlyList<EventChange> Events => _events;
    public Database After { get; }
    public bool Outside { get; }
    public bool ChangesRecords => _records.Count > 0;

    public void Apply()
    {
        foreach (var part in _records.GroupBy(record => record.Section)) _live.Database.Restore(part.Key, part.Select(record => (record.Id, record.State)));
        foreach (var change in _events) change.Map.Restore(change.Id, change.After);
    }

    private Settled<T> Settle<T>(PlanPlace place, T made, T now, T wanted, Func<T, T, bool> same, Func<T, T, T, (T State, bool Clashes)> mix)
    {
        if (same(made, now)) return new(wanted, false, false, false);
        if (_dropped.Contains(place)) return new(same(wanted, now) ? made : wanted, true, false, false);
        if (same(wanted, now) || same(wanted, made)) return new(now, true, true, false);
        var (state, clashes) = mix(made, now, wanted);
        return new(state, true, true, clashes);
    }

    private void Take(DbSection section, int id, Dictionary<(DbSection, int), ChunkList?> made, Dictionary<(DbSection, int), ChunkList?> wanted)
    {
        static bool Same(ChunkList? a, ChunkList? b) => a == null || b == null ? a == b : a.Same(b);
        var (db, place) = (_live.Database, new PlanPlace(section, 0, id, 0));
        var now = section.IsTable ? db.Record(section, id) : db.Single(section);
        var remade = made.TryGetValue((section, id), out var again) ? again : now;
        var (state, byHand, kept, clashes) = Settle(place, remade, now, wanted.TryGetValue((section, id), out var asked) ? asked : now, Same, Mix);
        var step = Same(state, now) ? PlanStep.None : now == null ? PlanStep.Added : state == null ? PlanStep.Removed : PlanStep.Changed;
        if (step != PlanStep.None) _records.Add((section, id, state));
        if ((step != PlanStep.None || byHand) && !(now == null && state is { Count: 0 })) _places.Add(new PlannedRecord(place, step, byHand, kept, clashes, remade, now, state));

        (ChunkList?, bool) Mix(ChunkList? was, ChunkList? here, ChunkList? there)
        {
            if (was == null || here == null || there == null) return (here, true);
            var merge = new RecordMerge(section, was, here, there, there, null, again: false, new MergeContext("", db.Encoding, db.Is2003));
            var clashing = merge.Changes.Where(change => change.Clashes).ToArray();
            foreach (var change in clashing) change.Take(MergePick.Here);
            return (merge.Result(), clashing.Length > 0);
        }
    }

    private void Take(Map map, int id, EventChange made, EventChange? wanted, EventChange[] moved)
    {
        var now = map.Events.GetValueOrDefault(id);
        int seen = 0;
        bool changes = now == null;
        if ((wanted == null ? now : wanted.Value.After) is not { } after)
        {
            if (now == null) return;
            Gone(now.Pages.Count, []);
            _events.Add(new EventChange(map, id, now.Clone(), null));
            return;
        }
        int[] from = now == null ? [.. after.Pages.Select(_ => -1)] : wanted?.From ?? [.. Enumerable.Range(0, after.Pages.Count)];
        var pages = new List<EventPage>();
        foreach (var (at, was) in from.Index())
        {
            var page = after.Pages[at];
            var (place, step, settled) = (new PlanPlace(null, map.Id, id, was < 0 ? ~at : was + 1), PlanStep.Added, new Settled<EventPage>(page, false, false, false));
            if (was >= 0)
            {
                Gone(was, from);
                seen = Math.Max(seen, was + 1);
                var own = now!.Pages[was];
                settled = Settle(place, Follow(Remade(was) ?? own), Follow(own), page, (a, b) => a.Same(b), Mix);
                step = settled.State.Same(own) ? PlanStep.None : PlanStep.Changed;
            }
            var state = settled.State.Clone();
            state.Number = at + 1;
            pages.Add(state);
            changes |= step != PlanStep.None || was != at;
            var remade = was < 0 ? null : Remade(was);
            if (step != PlanStep.None || settled.ByHand || remade != null) _places.Add(new PlannedPage(place, step, settled.ByHand, settled.Kept, settled.Clashes, after.Name, remade, was < 0 ? null : now!.Pages[was], state));
        }
        if (now != null) Gone(now.Pages.Count, from);
        if (!changes) return;
        var result = after.Clone();
        result.Pages.Clear();
        result.Pages.AddRange(pages);
        _events.Add(new EventChange(map, id, now?.Clone(), result));

        EventPage? Remade(int page) => made.After is { } again && Array.IndexOf(made.From, page) is >= 0 and var at ? again.Pages[at] : null;

        void Gone(int before, int[] stay)
        {
            for (; seen < before; seen++)
            {
                if (stay.Contains(seen)) continue;
                var (page, remade) = (now!.Pages[seen], Remade(seen));
                changes = true;
                _places.Add(new PlannedPage(new(null, map.Id, id, seen + 1), PlanStep.Removed, remade?.Same(page) == false, false, false, now.Name, remade, page, null));
            }
        }

        EventPage Follow(EventPage page)
        {
            var commands = moved.Aggregate(page.Commands, (all, other) => MapChange.Calling(all, id, other.Id, other.Now) ?? all);
            if (ReferenceEquals(commands, page.Commands)) return page;
            var copy = page.Clone();
            copy.Commands = commands;
            return copy;
        }
    }

    private static (EventPage, bool) Mix(EventPage was, EventPage here, EventPage there)
    {
        var theirs = PageSide.Of(there);
        var slot = PageSlot.Of("", 0, 0, PageSide.Of(was), PageSide.Of(here), theirs, theirs, MergeSide.Both);
        static bool Clash(IEnumerable<MergePart> parts) => parts.Any(part => part.Side == MergeSide.Both);
        foreach (var part in slot.Parts) part.Pick = part.Own;
        if (Clash(slot.Commands!.Parts))
            foreach (var part in slot.Commands.Parts) part.Pick = MergePick.Here;
        return (slot.Mixed(here.Clone(), there), Clash(slot.Parts));
    }
}
