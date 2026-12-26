using System.Collections.Concurrent;

namespace Ayumu_Yumeji.Lcf;

internal enum ArrivalChange { Moves, Tiles }

internal sealed class Arrivals
{
    private const int Moves = 1, Tiles = 2, Teleports = 4, Pages = 8, SomeEvent = -1;

    private readonly IReadOnlyDictionary<int, CommonEvent> _commons;
    private readonly bool _is2003;
    private readonly CommonEffects _effects, _moving;
    private readonly HashSet<int> _waterways = [];
    private readonly int[] _everywhere, _movedEverywhere;
    private readonly ConcurrentDictionary<int, int[]> _movedBy = new();

    public Arrivals(GameSnapshot game)
    {
        (_commons, _is2003) = (game.Database.CommonEvents, game.Is2003);
        (_effects, _moving) = (new CommonEffects(_commons, Effect), new CommonEffects(_commons, static command => Moved(command).Length));
        (_everywhere, _movedEverywhere) = (Everywhere(_effects), [.. Everywhere(_moving).SelectMany(MovedBy).Distinct()]);
        foreach (var (id, terrain) in game.Database.Table(DbSections.Terrain))
            if (terrain.Int(5, 0) != 0 || terrain.Int(6, 0) != 0) _waterways.Add(id);
    }

    private int[] Everywhere(CommonEffects effects) =>
        [.. _commons.Values.Where(common => common.Trigger is EventPage.Autorun or EventPage.Parallel && effects.Any(common.Commands)).Select(common => common.Id)];

    private bool Shows(MapEvent ev, EventPage page) => PageRules.HiddenBy(ev.Pages, ev.Pages.IndexOf(page), _is2003) < 0;

    public Dictionary<(int X, int Y), int> TilesOf(Map map, Chipset chipset)
    {
        var tiles = new Dictionary<(int X, int Y), int>();
        HashSet<int>? leaving = null;
        foreach (var ev in map.Events.Values)
        {
            if (!ev.Pages.Exists(page => TileBelow(page) > 0)) continue;
            int beneath = tiles.GetValueOrDefault((ev.X, ev.Y), Pass.Above);
            bool goes = ev.Pages.TrueForAll(page => Need.Of(page.Condition, _is2003).Length > 0) || (leaving ??= Leaving(map)).Contains(ev.Id) || leaving.Contains(SomeEvent);
            int pass = goes ? beneath : 0;
            foreach (var page in ev.Pages)
            {
                int own = TileBelow(page) is not (> 0 and var tile) ? beneath : (chipset.PassUpper[tile] & Pass.Above) != 0 ? Pass.Above : chipset.PassUpper[tile] & Pass.Any;
                if ((own & ~pass) != 0 && Shows(ev, page)) pass |= own;
            }
            tiles[(ev.X, ev.Y)] = pass;
        }
        return tiles;
    }

    private static int TileBelow(EventPage page) => page.Layer == EventPage.BelowCharacters && page.UsesTile && page.CharIndex is > 0 and <= 143 ? page.CharIndex : 0;

    private HashSet<int> Leaving(Map map)
    {
        HashSet<int> leaving = [.. _movedEverywhere];
        foreach (var ev in map.Events.Values)
            foreach (var page in ev.Pages)
            {
                if (page.MoveType > 0) leaving.Add(ev.Id);
                foreach (var command in page.Commands)
                    foreach (int id in CommonEffects.Called(command) is int common ? MovedBy(common) : Moved(command))
                        leaving.Add(id == MapEvent.This ? ev.Id : id);
            }
        return leaving;
    }

    private int[] MovedBy(int common) => _movedBy.GetOrAdd(common, first =>
    {
        var (moved, looked, calls) = (new HashSet<int>(), new HashSet<int>(), new Stack<int>([first]));
        while (calls.TryPop(out int id))
        {
            if (!looked.Add(id) || !_commons.TryGetValue(id, out var called)) continue;
            foreach (var (command, _, _) in _moving.In(called.Commands))
                if (CommonEffects.Called(command) is int callee) calls.Push(callee);
                else moved.UnionWith(Moved(command));
        }
        return [.. moved];
    });

    private static int[] Moved(EventCommand command)
    {
        int Event(int at, int mode) => (mode & 15) == 0 ? command.Arg(at) : SomeEvent;
        return command.Code switch
        {
            Cmd.MoveEvent => [Event(0, command.Arg(2) >> 8)],
            Cmd.SetEventLocation => [Event(0, command.Arg(1) >> 8)],
            Cmd.SwapEventLocations => [Event(0, command.Arg(2)), Event(1, command.Arg(2) >> 4)],
            Cmd.Pathfinder or Cmd.CallMovementAction or Cmd.DestroyMapEvent => [Event(1, command.Arg(0))],
            Cmd.EraseEvent when command.Args.Length < 3 => [MapEvent.This],
            Cmd.EraseEvent when command.Arg(1) == 0 => [Event(2, command.Arg(0) >> 4) is not 0 and var erased ? erased : MapEvent.This],
            _ => CommonEffects.Picks(command) && command is not { Code: Cmd.CallEvent, Args: [2, ..] } ? [SomeEvent] : [],
        };
    }

    public bool Stuck(Map map, Chipset chipset, Dictionary<(int X, int Y), int> tiles, int x, int y)
    {
        if (_waterways.Contains(chipset.Terrain[TileId.LowerKind(map.LowerAt(x, y))])) return false;
        var beside = new List<(int X, int Y)>();
        foreach (var (dx, dy, leave, enter) in Steps)
        {
            var (nx, ny) = map.Square(x + dx, y + dy);
            if (!map.Holds(nx, ny)) continue;
            if (Passes(map, chipset, tiles, x, y, leave) && Passes(map, chipset, tiles, nx, ny, enter)) return false;
            beside.Add((nx, ny));
        }
        foreach (var ev in map.Events.Values)
            if ((ev.X, ev.Y) == (x, y) ? Helps(map, ev, EventPage.ActionButton, sameLayer: false) : beside.Contains((ev.X, ev.Y)) && Helps(map, ev, EventPage.EventTouch, sameLayer: true)) return false;
        return true;
    }

    private bool Helps(Map map, MapEvent ev, int lastTrigger, bool sameLayer) =>
        ev.Pages.Exists(page => page.Trigger <= lastTrigger && (page.Layer == EventPage.SameLayer) == sameLayer && Shows(ev, page) && Find(page.Commands, new(map), ev.Id) != null);

    private static readonly (int X, int Y, int Leave, int Enter)[] Steps =
        [(0, 1, Pass.Down, Pass.Up), (-1, 0, Pass.Left, Pass.Right), (1, 0, Pass.Right, Pass.Left), (0, -1, Pass.Up, Pass.Down)];

    private static bool Passes(Map map, Chipset chipset, Dictionary<(int X, int Y), int> tiles, int x, int y, int bit)
    {
        int onTile = tiles.GetValueOrDefault((x, y), Pass.Above);
        if ((onTile & bit) != 0) return true;
        if ((onTile & Pass.Above) == 0) return false;
        int upper = chipset.PassUpper[TileId.UpperIndex(map.UpperAt(x, y))];
        if ((upper & bit) == 0) return false;
        if ((upper & Pass.Above) == 0) return true;
        int lower = map.LowerAt(x, y), pass = chipset.PassLower[TileId.LowerKind(lower)];
        return (pass & bit) != 0 || (pass & Pass.Wall) != 0 && TileId.IsWallTop(lower);
    }

    private static int Effect(EventCommand command)
    {
        if (command.PartyTarget != null || command.PartyMapVariable > 0) return Teleports;
        return command.Code switch
        {
            Cmd.MoveEvent or Cmd.SetEventLocation or Cmd.SwapEventLocations or Cmd.Pathfinder or Cmd.CallMovementAction =>
                Array.Exists(Moved(command), id => id is MapEvent.Player or SomeEvent) ? Moves : 0,
            Cmd.ChangeTileset or Cmd.TileSubstitution or Cmd.EditTile or Cmd.RewriteMap => Tiles,
            Cmd.CallEvent when command.Arg(0) == 1 => Pages,
            _ => CommonEffects.Picks(command) ? Moves : 0,
        };
    }

    private (int Flags, int Common)? Find(EventCommand[] commands, Lazy<Map?> map, int self, int after = -1, int ignored = 0)
    {
        foreach (var (command, flags, common) in _effects.In(commands, after))
        {
            int found = flags & ~(Pages | ignored);
            if (found == 0 && (flags & Pages) != 0) found = Inside(command, map, self) & ~(Pages | ignored);
            if (found != 0) return (found, common);
        }
        return null;
    }

    private int Inside(EventCommand call, Lazy<Map?> map, int self)
    {
        int all = 0;
        var looked = new HashSet<(EventCommand[] Commands, int Self)>();
        var calls = new Stack<(EventCommand Call, int Self)>([(call, self)]);
        while (calls.TryPop(out var next))
        {
            int? common = CommonEffects.Called(next.Call);
            int ev = common != null || next.Call.Arg(1) == MapEvent.This ? next.Self : next.Call.Arg(1);
            var commands = common is int id ? _commons.GetValueOrDefault(id)?.Commands : map.Value?.Events.GetValueOrDefault(ev)?.Page(next.Call.Arg(2))?.Commands;
            if (commands == null || !looked.Add((commands, ev))) continue;
            foreach (var (command, flags, _) in _effects.In(commands))
            {
                all |= flags;
                if ((flags & Pages) != 0) calls.Push((command, ev));
            }
        }
        return all;
    }

    private static ArrivalChange Kind(int flags) => (flags & (Moves | Teleports)) != 0 ? ArrivalChange.Moves : ArrivalChange.Tiles;

    public (ArrivalChange Kind, string Who)? After(CommandPlace at, bool calls, Map? source, Lazy<Map?> target)
    {
        var commands = at.Map == 0 ? _commons.GetValueOrDefault(at.Event)?.Commands : source?.Events.GetValueOrDefault(at.Event)?.Page(at.Page)?.Commands;
        if (commands == null || Find(commands, target, 0, at.Line, Teleports) is not { } found) return null;
        string own = calls ? "an event that calls this one" : at.Map == 0 ? _effects.Label(at.Event) : "the teleporting event";
        return (Kind(found.Flags), found.Common > 0 ? _effects.Label(found.Common) : own);
    }

    public (ArrivalChange Kind, string Who)? There(Map map, MapLink link)
    {
        foreach (var ev in map.Events.Values)
        {
            bool there = (ev.X, ev.Y) == (link.ToX, link.ToY);
            foreach (var page in ev.Pages)
                if ((page.Trigger is EventPage.Autorun or EventPage.Parallel || there && StartsOnArrival(page)) &&
                    !(map.Id == link.At.Map && ev.Id == link.At.Event && page.Number == link.At.Page) && Shows(ev, page) && Find(page.Commands, new(map), ev.Id) is { } found)
                    return (Kind(found.Flags), found.Common > 0 ? _effects.Label(found.Common) : $"EV{ev.Id:0000} of that map");
        }
        foreach (int id in _everywhere)
            if (Find(_commons[id].Commands, new(map), 0) is { } every) return (Kind(every.Flags), _effects.Label(id));
        return null;
    }

    private static bool StartsOnArrival(EventPage page) => page.Trigger == EventPage.EventTouch && page.Layer != EventPage.SameLayer;

    public MapEvent? TeleportsOn(Map map, int x, int y)
    {
        foreach (var ev in map.Events.Values)
            if ((ev.X, ev.Y) == (x, y) && Teleporting(ev)) return ev;
        return null;
    }

    private bool Teleporting(MapEvent ev) =>
        ev.Pages.Exists(page => StartsOnArrival(page) && Array.Exists(page.Commands, static command => Effect(command) == Teleports) && Shows(ev, page));
}
