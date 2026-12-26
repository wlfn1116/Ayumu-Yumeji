namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed class SwitchChanges
    {
        private readonly HashSet<int> _switches = [];
        private readonly List<(int First, int Last)> _runs = [];
        private bool _any;

        public bool Has(int sw)
        {
            if (_any) return true;
            foreach (var (first, last) in _runs)
                if (first <= sw && sw <= last) return true;
            return _switches.Contains(sw);
        }

        public static bool Moves(EventCommand c, int sw)
        {
            foreach (var step in MoveRoute.Switches(c))
                if (step.A == sw) return true;
            return false;
        }

        public void Read(MoveStep[] switches)
        {
            foreach (var step in switches) _switches.Add(step.A);
        }

        public void Read(EventCommand[] commands)
        {
            foreach (var c in commands)
                if (c.Code == Cmd.MoveEvent) Read(MoveRoute.Switches(c));
                else if (c.Code == Cmd.Switch && c.Arg(0) == 0) _switches.Add(c.Arg(1));
                else if (c.Code == Cmd.Switch && c.Arg(0) == 1) _runs.Add((Math.Min(c.Arg(1), c.Arg(2)), Math.Max(c.Arg(1), c.Arg(2))));
                else _any |= c.Code == Cmd.Switch || CommonEffects.Picks(c) || CommandWrites.Unknown(c.Code) && CommandForms.Of(c.Code, c.Args, true) == null;
        }
    }

    private sealed partial class Part
    {
        private readonly Dictionary<(int Kind, int Id, int Page, int Caller), SwitchChanges> _switchesBy = [];
        private SwitchChanges? _switchesBeside;

        private bool SwitchedBeside(Map map, int sw)
        {
            foreach (var common in shared.Events.Values)
                if (common.Trigger == 4 && SwitchesOf(common.Id)?.Has(sw) == true) return true;
            return (_switchesBeside ??= SwitchesBeside(map)).Has(sw);
        }

        private SwitchChanges SwitchesBeside(Map map)
        {
            var changes = SwitchesIn(
                [.. shared.Events.Values.Where(common => common.Trigger == 4 && SwitchesOf(common.Id) == null).Select(common => new CommandList(common.Commands, new CommandPlace(0, common.Id, 0, -1), 0)),
                 .. map.Events.Values.SelectMany(ev => ev.Pages.Where(page => page.Trigger == 4)
                                                               .Select(page => new CommandList(page.Commands, new CommandPlace(map.Id, ev.Id, page.Number, -1), ev.Id)))]);
            foreach (var ev in map.Events.Values)
                foreach (var page in ev.Pages) changes.Read(page.RouteSwitches);
            return changes;
        }

        private SwitchChanges? SwitchesOf(int common) =>
            !shared.Commons.TryGetValue(common, out var writes) || writes.MapCalls.Count > 0 ? null
            : shared.SwitchesBy.GetOrAdd(common, static (id, part) => part.SwitchesIn(part.Common(id, 0) is { } list ? [list] : []), this);

        private SwitchChanges SwitchesBy(EventCommand call, int ev)
        {
            if (call.Code == Cmd.CallEvent && call.Arg(0) == 0 && SwitchesOf(call.Arg(1)) is { } known) return known;
            var key = KeyOf(call, here: true, ev);
            if (!_switchesBy.TryGetValue(key, out var changes)) _switchesBy[key] = changes = SwitchesIn(Lists(call, ev));
            return changes;
        }

        private SwitchChanges SwitchesIn(IEnumerable<CommandList> lists)
        {
            var changes = new SwitchChanges();
            foreach (var list in Within(lists, battles: true)) changes.Read(list.Commands);
            return changes;
        }
    }
}
