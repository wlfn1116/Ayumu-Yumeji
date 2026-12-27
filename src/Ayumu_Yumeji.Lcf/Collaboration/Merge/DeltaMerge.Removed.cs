namespace Ayumu_Yumeji.Lcf;

public sealed partial class DeltaMerge
{
    private readonly List<Removal> _removals = [];
    private readonly Dictionary<(CommandPlace At, DeltaItem Map), bool> _ledThere = [];
    private int[] _movedStarts = [];

    private sealed record Removal(DeltaItem Map, IReadOnlyList<DeltaAction> Options, string Why, CommandPlace[] Leading);

    private void FindRemovals(DeltaChange? starts)
    {
        _movedStarts = starts == null ? [] : MovedStarts(starts);
        foreach (var on in _movedStarts.GroupBy(who => _over.Tree.StartOf(who).Map).Where(on => _over.Tree.Maps.ContainsKey(on.Key) && !Stands(on.Key, maybe: true)))
            LeaveOut($"{Named(on)} start", on.Key);
        foreach (var on in _entries.Select(entry => entry.Change.Part == DeltaChange.TreePart ? _over.Tree.Maps.GetValueOrDefault(entry.Change.Id) : null).OfType<MapInfo>()
                                   .Where(node => node.IsArea).GroupBy(area => area.Parent).Where(on => !Stands(on.Key, maybe: true)))
            LeaveOut(Areas([.. on]), on.Key);

        var removed = _items.FindAll(item => item.Change.Part == DeltaChange.TreePart && item.Options.Contains(DeltaAction.Remove));
        if (removed.Count == 0) return;
        var leading = (_index?.Links ?? []).Where(link => link.At.Map != link.ToMap).ToLookup(link => link.ToMap, link => link.At with { Page = 0, Line = 0 });
        _removals.AddRange(removed.Select(item => new Removal(item, item.Options, item.Why, [.. leading[item.To].Distinct()])));

        void LeaveOut(string what, int map) =>
            _notes.Add($"{Words.Capital(Theirs)} has {what} on {Words.Numbered(map, _over.Tree.Name(map))}, which isn't in this game, so that was left out.");
    }

    private void CheckRemovals()
    {
        if (_removals.Count == 0) return;
        var renumber = Renumbering();
        bool follows = _items.Exists(item => item.Action == DeltaAction.Take && item.Change.Part == DeltaChange.StartPart);
        var starting = DeltaFolder.Starting.ToLookup(who => (follows && _movedStarts.Contains(who) ? StartAfter(who, renumber, maybe: true) : _game.Tree.StartOf(who)).Map);
        var rows = _items.Where(item => item.Change.Part == DeltaChange.MapPart || item.Change.Section != null).ToLookup(item => (item.Change.Part, item.To));
        var placed = _items.Where(item => Doing(item) && item.Change.Part is DeltaChange.MapPart or DeltaChange.TreePart).Select(item => item.To).ToHashSet();
        var staying = _removals.ToDictionary(removal => removal, removal => removal.Leading.Where(at => Stays(at, removal.Map, rows)).ToList());
        var needed = new Dictionary<DeltaItem, string>();
        for (int before = -1; before < needed.Count;)
        {
            before = needed.Count;
            var gone = _removals.Where(Goes).Select(removal => removal.Map.To).ToHashSet();
            needed = _removals.Select(removal => (removal.Map, Why: Needing(removal, gone))).Where(map => map.Why != null).ToDictionary(map => map.Map, map => map.Why!);
        }
        foreach (var (map, options, why, _) in _removals)
        {
            var needing = needed.GetValueOrDefault(map);
            if (options.Count > 1) map.Turn(options, needing == null ? why : $"{why} {Words.Capital(needing)}");
            else map.Turn(needing != null || map.Refused ? [DeltaAction.Keep, DeltaAction.Remove] : options, needing == null ? why : $"{Words.Capital(Theirs)} removes it, but {needing}");
        }

        bool Goes(Removal removal) =>
            removal.Map is { Decided: true } map ? map.Action == DeltaAction.Remove : removal.Options[0] == DeltaAction.Remove && !needed.ContainsKey(removal.Map);

        string? Needing(Removal removal, HashSet<int> gone)
        {
            var starts = starting[removal.Map.To];
            if (starts.Any()) return $"{Named(starts)} {(starts.Count() == 1 ? "starts" : "start")} there in this game.";
            var areas = _game.Tree.Maps.GetValueOrDefault(removal.Map.To)?.Children.Where(id => !gone.Contains(id) && !placed.Contains(id)).Select(id => _game.Tree.Maps[id]).Where(child => child.IsArea).ToList() ?? [];
            if (areas.Count > 0) return $"this game has {Areas(areas)} on it.";
            var places = staying[removal].Where(at => !gone.Contains(at.Map)).Select(at => Words.Small(Told(at))).ToList();
            return places.Count == 0 ? null : $"{Words.Listed(places, 2)} {(places.Count == 1 ? "leads" : "lead")} there.";
        }
    }

    private bool Stays(CommandPlace at, DeltaItem map, ILookup<(string Part, int Id), DeltaItem> rows)
    {
        var section = at.Map > 0 ? null : at.InCommonEvent ? DbSections.CommonEvents : DbSections.Troops;
        int id = at.Map > 0 ? at.Map : at.Event;
        var row = rows[(section?.Key ?? DeltaChange.MapPart, id)].FirstOrDefault();
        if (row?.Action is DeltaAction.Take or DeltaAction.Update or DeltaAction.Remove) return false;
        if (row?.Action == DeltaAction.Merge && !(row.Merge is RecordMerge record ? Leads(record.Section, record.Result(), map.To) : Leads((row.Merge as MapMerge)?.Result(), at.Event, map.To))) return false;
        int there = row?.Change.Id ?? id;
        if (_base == null && !Holds(section == null ? _over.FileNameOf(there) : _over.Database.File.Name)) return true;
        if (!_ledThere.TryGetValue((at, map), out bool led))
            _ledThere[(at, map)] = led = section == null ? Leads(MapOf(_over, there), at.Event, map.Change.Id) : Leads(section, DeltaFolder.Record(_over, section, there), map.Change.Id);
        return !led;
    }

    private static bool Leads(DbSection section, ChunkList? record, int to) => record != null && Leads(RecordFields.Lists(section, record), to);

    private static bool Leads(Map? map, int ev, int to) => map?.Events.GetValueOrDefault(ev) is { } there && Leads(there.Pages.Select(page => page.Commands), to);

    private static bool Leads(IEnumerable<EventCommand[]> lists, int to) => LcfIO.Readable(() => lists.FirstOrDefault(list => Array.Exists(list, command => command.PartyTarget?.Map == to))) != null;

    private static string Areas(List<MapInfo> areas) => $"the {(areas.Count == 1 ? "area" : "areas")} {Words.Listed(areas.Select(area => Words.Numbered(area.Id, area.Name)), 3)}";

    private static string Named(IEnumerable<int> starts) => string.Join(" and ", starts.Select(who => $"the {DeltaFolder.StartName(who).ToLowerInvariant()}"));

    private static string Told(CommandPlace at) =>
        at.Map > 0 ? $"{MapEvent.DefaultName(at.Event)} on map {at.Map:0000}" : $"{(at.InCommonEvent ? "Common event" : "Troop")} {at.Event:0000}";
}
