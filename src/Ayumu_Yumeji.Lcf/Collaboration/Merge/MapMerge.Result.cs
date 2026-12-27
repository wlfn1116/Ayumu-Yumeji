using System.Numerics;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class MapMerge
{
    public Map Result()
    {
        if (AllHere || AllDelta) return Read(Here.Id, AllHere ? _here : _there);
        var map = Read(Here.Id, _here);
        foreach (var setting in Changes.OfType<MapSettingChange>().Where(change => change.Pick == MergePick.Delta).OrderBy(change => change.Field))
            if (setting.Field == MapField.Size) Resize(map);
            else Set(map, There, setting.Field);
        var (numbers, none) = (Numbers(), new Dictionary<int, int>());
        foreach (var change in Changes)
        {
            var follows = change.Side == MergeSide.Here ? none : numbers;
            switch (change)
            {
                case MapTileChange { Pick: MergePick.Delta } tiles:
                    foreach (var (x, y) in tiles.Squares)
                    {
                        map.SetLower(x, y, There.LowerAt(x, y));
                        map.SetUpper(x, y, There.UpperAt(x, y));
                    }
                    break;
                case MapEventChange { Pick: MergePick.Delta, There: null } gone:
                    map.RemoveEvent(gone.Id);
                    break;
                case MapEventChange { Pick: MergePick.Delta or MergePick.Both, There: { } there } ev:
                    Put(map, there, ev.Pick == MergePick.Both ? ev.CopyId : ev.Id, follows);
                    break;
                case MapEventChange { Pick: MergePick.Parts, There: { } there } ev:
                    Mix(map, ev, there, follows);
                    break;
            }
        }
        return map;
    }

    private void Resize(Map map)
    {
        ushort[] lower = [.. There.Lower], upper = [.. There.Upper];
        for (int y = 0; y < Math.Min(map.Height, There.Height); y++)
            for (int x = 0; x < Math.Min(map.Width, There.Width); x++)
                (lower[x + y * There.Width], upper[x + y * There.Width]) = Tiles(map, x, y);
        map.SetLayers(There.Width, There.Height, lower, upper);
    }

    private void Mix(Map map, MapEventChange change, MapEvent there, IReadOnlyDictionary<int, int> numbers)
    {
        var ev = map.Events[change.Id];
        bool Takes(string part) => change.Part(part) is { Pick: MergePick.Delta };
        if (Takes(MapEventChange.Place)) (ev.X, ev.Y) = (there.X, there.Y);
        if (Takes(MapEventChange.Name)) ev.Name = there.Name;
        if (Takes(MapEventChange.Rest)) ev.TakeRest(there);
        var pages = change.Pages.Result(at => ev.Pages[at], Theirs, (slot, page, theirs) => slot.Mixed(page, theirs)).ToList();
        ev.Pages.Clear();
        ev.Pages.AddRange(pages.Count > 0 ? pages : [new EventPage()]);
        map.Touch(ev);

        EventPage Theirs(int at)
        {
            var page = there.Pages[at].Clone();
            Follow(page, numbers);
            return page;
        }
    }

    public override byte[] ToBytes() => AllHere ? _here : AllDelta ? _there : Result().ToBytes();

    internal (byte[] Lcf, Dictionary<int, int>? Events, List<string>? LeftOut) Settled()
    {
        var (moved, numbers) = (Numbers(), FinalNumbers());
        byte[] lcf = _there;
        if (moved.Count > 0)
        {
            var map = Read(Here.Id, _there);
            Move(map, moved);
            lcf = map.ToBytes();
        }
        return (lcf, numbers.Count > 0 ? numbers : null, LeftOut());
    }

    private protected override IReadOnlyList<MergeProblem> Found()
    {
        var result = Result();
        var problems = new List<MergeProblem>();
        foreach (var ev in result.Events.Values)
            if (!result.Holds(ev.X, ev.Y) && !Stays(Here, ev) && !Stays(There, ev))
                problems.Add(new($"{MapEvent.DefaultName(ev.Id)} at ({ev.X}, {ev.Y}) is outside the map.", ev.Id));
        problems.AddRange(CutOff(result));
        foreach (var square in result.Events.Values.GroupBy(ev => (ev.X, ev.Y)).Where(square => square.Count() > 1))
            if (!square.All(ev => At(Here, ev)) && !square.All(ev => At(There, ev)))
                problems.Add(new($"{string.Join(" and ", square.Select(ev => MapEvent.DefaultName(ev.Id)))} share the square ({square.Key.X}, {square.Key.Y}).",
                                 [.. square.Select(ev => ev.Id).Reverse()]));
        var gone = Here.Events.Keys.Concat(There.Events.Keys).Concat(Changes.OfType<MapEventChange>().Select(ev => ev.Id))
                       .Where(id => !result.Events.ContainsKey(id)).ToHashSet();
        if (gone.Count > 0)
            foreach (var ev in result.Events.Values)
                foreach (int lost in Uses([ev]).Distinct().Where(gone.Contains))
                    if (!Lost(Here, ev, lost) && !Lost(There, ev, lost))
                        problems.Add(new($"{MapEvent.DefaultName(ev.Id)} uses {MapEvent.DefaultName(lost)}, which isn't on the map.", ev.Id, lost));
        var numbers = Numbers();
        var arrived = new Dictionary<int, MapEventChange>();
        foreach (var ev in Changes.OfType<MapEventChange>())
        {
            if (ev is not { Side: not MergeSide.Here, Pick: MergePick.Delta or MergePick.Both or MergePick.Parts, There: { } there }) continue;
            int id = numbers.GetValueOrDefault(there.Id, ev.Id);
            arrived[id] = ev;
            foreach (var (from, to) in numbers)
                if (there.Pages.Exists(page => EventNumbers.MayUse(page.Commands, from)))
                    problems.Add(new($"{MapEvent.DefaultName(id)} may still go by {from}, the old number of {MapEvent.DefaultName(to)}.", id));
            foreach (int used in Uses([there]).Distinct().Where(used => !There.Events.ContainsKey(used) && result.Events.ContainsKey(used)))
                problems.Add(new($"{MapEvent.DefaultName(id)} uses {MapEvent.DefaultName(used)}, which {Theirs}'s map doesn't have. It's another event here.", id));
        }
        var fresh = result.Events.Keys.Where(id => !Here.Events.ContainsKey(id)).ToHashSet();
        foreach (var ev in result.Events.Values.Where(_ => fresh.Count > 0))
            foreach (int used in OwnUses(ev).Distinct().Where(fresh.Contains))
                problems.Add(new($"{MapEvent.DefaultName(ev.Id)} uses {MapEvent.DefaultName(used)}, which wasn't on this map before. It's {Theirs}'s event now.", ev.Id, used));
        var replaced = _replaced.Where(id => arrived.GetValueOrDefault(id)?.Pick == MergePick.Delta).ToHashSet();
        foreach (var ev in result.Events.Values.Where(_ => replaced.Count > 0))
            foreach (int used in OwnUses(ev).Distinct().Where(replaced.Contains))
                if (There.Events.GetValueOrDefault(ev.Id) is not { } there || !Uses([there]).Contains(used))
                    problems.Add(new($"{MapEvent.DefaultName(ev.Id)} uses {MapEvent.DefaultName(used)}, which {Theirs} has replaced with another event.", ev.Id, used));
        foreach (var (from, to) in FinalNumbers())
            foreach (var (who, _) in Context.Outside().Where(outside => EventNumbers.Uses(outside.Commands, Here.Id, from, Context.Is2003)))
                problems.Add(new($"{who} uses {MapEvent.DefaultName(from)}, but {Theirs}'s event is {MapEvent.DefaultName(to)} here.", to));
        foreach (var change in Changes.OfType<MapEventChange>().Where(change => change.Pick == MergePick.Parts)) problems.AddRange(Clashing(change, result.Events[change.Id]));
        return problems;

        IEnumerable<int> OwnUses(MapEvent ev) => !arrived.TryGetValue(ev.Id, out var change) ? Uses([ev])
            : change.Pick == MergePick.Parts ? Uses([ev]).Intersect(Uses([change.Here!])).Except(Uses([change.There!])) : [];
        static bool At(Map map, MapEvent ev) => map.Events.TryGetValue(ev.Id, out var own) && (own.X, own.Y) == (ev.X, ev.Y);
        static bool Stays(Map map, MapEvent ev) => At(map, ev) && !map.Holds(ev.X, ev.Y);
        bool Lost(Map map, MapEvent ev, int id) => !map.Events.ContainsKey(id) && map.Events.TryGetValue(ev.Id, out var own) && Uses([own]).Contains(id);
    }

    private IEnumerable<MergeProblem> CutOff(Map result)
    {
        if (_original is not { Shape: var was } || Changes.OfType<MapSettingChange>().FirstOrDefault(change => change.Field == MapField.Size) is not { } sized) yield break;
        foreach (var (map, whose) in new[] { (Here, Ours), (There, Theirs) })
        {
            int gone = 0;
            for (int y = 0; y < Math.Min(was.Height, map.Height); y++)
                for (int x = 0; x < Math.Min(was.Width, map.Width); x++)
                    if (!result.Holds(x, y) && Tiles(map, x, y) != Tiles(was, x, y)) gone++;
            if (gone > 0) yield return new($"{Words.Counted(gone, "square")} changed in {whose} {(gone == 1 ? "is" : "are")} outside the map.") { Change = sized };
        }
    }

    private IEnumerable<MergeProblem> Clashing(MapEventChange change, MapEvent ev)
    {
        var (here, there, name, at) = (change.Here!.Pages, change.There!.Pages, MapEvent.DefaultName(ev.Id), 0);
        foreach (var (slot, from) in change.Pages.Kept())
        {
            at++;
            if (from == MergePick.Parts)
                foreach (string text in MergeClashes.Of(Context, slot.Commands!, Side(slot, MergePick.Here), Side(slot, MergePick.Delta))) yield return Problem($"{name} page {at}: {text}", slot);
            if (Hidden(ev.Pages, at - 1) is >= 0 and var later && Hidden(here, slot.Here) < 0 && Hidden(there, slot.There) < 0)
                yield return Problem($"{name} never shows page {at}, because page {later + 1} is always shown instead.", slot);
        }

        MergeProblem Problem(string text, PageSlot slot) => new(text, ev.Id) { Change = change, Slot = slot };
        int Hidden(List<EventPage> pages, int page) => PageRules.HiddenBy(pages, page, Context.Is2003);

        SideChange Side(PageSlot slot, MergePick by)
        {
            var (own, other) = slot.Pages(here, there, by);
            bool Brings(PageFact fact) => slot.Facts.GetValueOrDefault(fact.ToString())?.Brings(by) == true;
            return slot.Commands!.Change(by) with
            {
                Needs = [.. PageRules.Reads(own.Condition, Context.Is2003).Where(need => Brings((PageFact)BitOperations.Log2((uint)need.Bit))).Select(need => (need.Kind, need.Id))],
                Trigger = own.TriggerName, Triggers = Brings(PageFact.Trigger) && Math.Max(own.Trigger, other.Trigger) >= EventPage.Autorun,
            };
        }
    }
}
