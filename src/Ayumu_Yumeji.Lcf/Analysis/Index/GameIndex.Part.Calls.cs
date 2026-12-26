namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed record CommandList(EventCommand[] Commands, CommandPlace Place, int Event);

    private sealed partial class Part
    {
        private bool _quiet, _carries;
        private int _followed;
        private readonly HashSet<(int Event, int Page)> _chain = [];
        private readonly List<Landing> _found = [];

        private IEnumerable<CommandList> Lists(EventCommand c, int ev) =>
            c.Code == Cmd.EnemyEncounter ? Fights(c, ev) : (c.Code == Cmd.BattleCallCommonEvent ? Common(c.Arg(0), ev) : List(c, ev)) is { } called ? [called] : [];

        private IEnumerable<CommandList> Fights(EventCommand battle, int ev) =>
            shared.Fought(battle).Select(page => new CommandList(page.Commands, new CommandPlace(-1, page.Troop, page.Page, -1), ev));

        private CommandList? List(EventCommand call, int ev) => call.Arg(0) switch
        {
            0 => Common(call.Arg(1), ev),
            1 => PageOf(call.Arg(1) == MapEvent.This ? ev : call.Arg(1), call.Arg(2)),
            _ => null,
        };

        private CommandList? Common(int id, int ev) =>
            shared.Events.TryGetValue(id, out var common) ? new CommandList(common.Commands, new CommandPlace(0, id, 0, -1), shared.CallSelf.Contains(id) ? ev : 0) : null;

        private CommandList? PageOf(int ev, int page) =>
            _map?.Events.TryGetValue(ev, out var target) == true && target.Page(page) is { } called ? new CommandList(called.Commands, new CommandPlace(_map.Id, ev, page, -1), ev) : null;

        private IEnumerable<CommandList> Within(IEnumerable<CommandList> lists, bool battles)
        {
            var seen = new HashSet<CommandList>();
            var next = new Stack<CommandList>(lists);
            while (next.TryPop(out var list))
            {
                if (!seen.Add(list)) continue;
                yield return list;
                foreach (var c in list.Commands)
                    if (c.Code == Cmd.CallEvent || battles && c.Code is Cmd.EnemyEncounter or Cmd.BattleCallCommonEvent)
                        foreach (var called in Lists(c, list.Event))
                            if (!seen.Contains(called)) next.Push(called);
            }
        }

        private CommandWrites? EffectsOf(EventCommand c, bool here, int ev) =>
            c.Code != Cmd.CallEvent || c.Arg(0) is not (0 or 1) ? null : CallWrites(c, here, ev) ?? (c.Arg(0) == 0 ? shared.Commons.GetValueOrDefault(c.Arg(1)) : null);

        private CommandList? CalledBy(Frame from, int line) =>
            List(from.Scene.List[line], from.Scene.Event) is { } list && !(list.Place.Map > 0 && from.Scene.Gone(line)) ? list : null;

        private Frame Inner(Frame from, int line, CommandList list, Guard guard) =>
            new(new Ways(SceneOf(list, from.Scene.Into(list, line)), from.Ways.With(guard.Needs), new Caller(from.Ways, line)), guard, from.AskedAt(line));

        private void Call(EventCommand c, int line, CommandPlace at)
        {
            if (EffectsOf(c, _map != null, _event) is not { } effects) return;
            _carries |= effects.Transfers;
            if (!effects.ByVariables || Page?.Unrun != null) return;
            Call(line, at, 1);
            foreach (var landing in _found) Called.Add(landing.Under(Guards.Id(Page?.Shown(landing.Guard, landing.Map, c) ?? landing.Guard)));
            _found.Clear();
        }

        private void Call(int line, CommandPlace call, int depth)
        {
            if (EffectsOf(_list[line], _map != null, _event) is not { ByVariables: true } || CalledBy(Current, line) is not { } list) return;
            bool page = list.Place.Map > 0;
            if (page && _held.Count == 0 && _runs.Count == 0 && !OnlyCalled(list.Place)) return;
            var guard = Current.Under(line);
            if (guard.Never) return;
            var limits = shared.Limits;
            if (depth <= limits.CallDepth && (!page || list.Commands.Length <= limits.CalledPage) && (long)_followed + list.Commands.Length <= limits.CallCommands && _chain.Add(list.Place.Owner))
            {
                Follow(list, Inner(Current, line, list, guard), call, depth);
                _chain.Remove(list.Place.Owner);
            }
            else Past(list, call, guard);
        }

        private void Follow(CommandList called, Frame inner, CommandPlace call, int depth)
        {
            _followed += called.Commands.Length;
            var (held, runs, forks, undo, stopped) = (_held, _runs, _forks, _undo, _stopped);
            (_held, _runs, _forks, _undo, _stopped) = (new Dictionary<int, Holding>(held), [.. runs], [], [], false);
            var (frame, list, flow, self, quiet, player) = (_frame, _list, _flow, _event, _quiet, _player);
            (_frame, _list, _flow, _event, _quiet) = (inner, called.Commands, null, called.Event, true);
            bool page = called.Place.Map > 0, counts = !page || OnlyCalled(called.Place);
            if (page) _player = Whereabouts.AtHome;
            for (int line = 0; line < _list.Length; line++)
            {
                var at = called.Place with { Line = line };
                var c = _list[line];
                Land(line);
                if (c.PartyMapVariable > 0)
                {
                    var (variable, maps, toX, toY, picked) = Destination(c, line);
                    if (counts || maps != null || variable != c.PartyMapVariable) _found.Add(new Landing(at, call, false, variable, maps, toX, toY, inner.Under(line, picked)));
                }
                else if (c.Code == Cmd.CallEvent) Call(line, call, depth + 1);
                Track(c, at);
            }
            (_held, _runs, _forks, _undo, _stopped) = (held, runs, forks, undo, stopped);
            (_frame, _list, _flow, _event, _quiet, _player) = (frame, list, flow, self, quiet, player);
        }

        private void Past(CommandList called, CommandPlace call, Guard guard)
        {
            foreach (var list in Within([called], battles: false))
                if (list.Place.InCommonEvent || OnlyCalled(list.Place))
                    for (int line = 0; line < list.Commands.Length; line++)
                        if (list.Commands[line].PartyMapVariable is > 0 and var variable) _found.Add(new Landing(list.Place with { Line = line }, call, false, variable, null, -1, -1, guard));
        }
    }
}
