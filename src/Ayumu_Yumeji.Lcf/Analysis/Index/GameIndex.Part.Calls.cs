namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed partial class Part
    {
        private bool _quiet;
        private int _followed;
        private readonly HashSet<(int Map, int Event, int Page)> _chain = [];

        private void Call(EventCommand c, CommandPlace call, int depth)
        {
            var limits = shared.Limits;
            if (c.Arg(0) == 0)
            {
                int common = c.Arg(1);
                if (!shared.ByVariables(common) || !shared.Events.TryGetValue(common, out var ce)) return;
                int guard = GuardId(-common);
                if (depth <= limits.CallDepth && (long)_followed + ce.Commands.Length <= limits.CallCommands && !_chain.Contains((0, common, 0)))
                    Follow(ce.Commands, 0, common, 0, call, Guards[guard], depth);
                else Past(common, call, guard, []);
            }
            else if (c.Arg(0) == 1 && depth <= limits.CallDepth && (_held.Count > 0 || _runs.Count > 0) && CallWrites(c) is { ByVariables: true })
            {
                int ev = c.Arg(1) == MapEvent.This ? _event : c.Arg(1);
                if (_map!.Events.TryGetValue(ev, out var target) && target.Page(c.Arg(2)) is { } page
                    && page.Commands.Length <= limits.CalledPage && (long)_followed + page.Commands.Length <= limits.CallCommands
                    && !_chain.Contains((_map.Id, ev, page.Number)))
                    Follow(page.Commands, _map.Id, ev, page.Number, call, Guards[GuardId(0)], depth);
            }
        }

        private void Follow(EventCommand[] commands, int map, int ev, int page, CommandPlace call, Guard outer, int depth)
        {
            _followed += commands.Length;
            _chain.Add((map, ev, page));
            var (held, runs, branches, forks, undo, stopped) = (_held, _runs, _branches, _forks, _undo, _stopped);
            (_held, _runs, _branches, _forks, _undo, _stopped) = (new Dictionary<int, Holding>(held), [.. runs], [], [], [], false);
            var (pages, pageAt, condition, pageNeeds, eventPages, outerBefore, quiet, moved) = (_pages, _page, _condition, _pageNeeds, _eventPages, _outer, _quiet, _moved);
            var (list, flow, self, away) = (_list, _flow, _event, _away);
            (_pages, _condition, _pageNeeds, _outer, _quiet, _list, _flow) = (null, PageCondition.None, null, outer, true, commands, null);
            if (map > 0) _event = ev;
            _version++;
            for (int line = 0; line < commands.Length; line++)
            {
                var at = new CommandPlace(map, ev, page, line);
                var c = Entered(commands, line);
                if (c.PartyMapVariable > 0)
                {
                    var (variable, maps, toX, toY) = Destination(c);
                    if (map == 0 || maps != null || variable != c.PartyMapVariable)
                        Called.Add(new CalledTeleport(at, call, variable, maps, toX, toY, GuardId(maps != null && maps.Single(out int one) ? one : 0, Picks(c.PartyMapVariable))));
                }
                else if (c.Code == Cmd.CallEvent) Call(c, call, depth + 1);
                Track(c, at);
            }
            (_held, _runs, _branches, _forks, _undo, _stopped) = (held, runs, branches, forks, undo, stopped);
            (_pages, _page, _condition, _pageNeeds, _eventPages, _outer, _quiet, _moved) = (pages, pageAt, condition, pageNeeds, eventPages, outerBefore, quiet, moved);
            (_list, _flow, _event, _away) = (list, flow, self, away);
            _chain.Remove((map, ev, page));
            _version++;
        }

        private void Past(int common, CommandPlace call, int guard, HashSet<int> seen)
        {
            if (!seen.Add(common) || !shared.Events.TryGetValue(common, out var ce)) return;
            var commands = ce.Commands;
            for (int line = 0; line < commands.Length; line++)
            {
                var c = commands[line];
                if (c.PartyMapVariable > 0) Called.Add(new CalledTeleport(new CommandPlace(0, common, 0, line), call, c.PartyMapVariable, null, -1, -1, guard));
                else if (c.Code == Cmd.CallEvent && c.Arg(0) == 0 && shared.ByVariables(c.Arg(1))) Past(c.Arg(1), call, guard, seen);
            }
        }
    }
}
