namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed class PageCalls(Shared shared)
    {
        private readonly HashSet<(int Event, int Page)> _pages = [];

        public bool Any { get; private set; }

        public static PageCalls OfCommons(Shared shared)
        {
            var calls = new PageCalls(shared);
            foreach (var common in shared.Events.Values)
                if (common.Trigger is 3 or 4) calls.Read(common.Commands, 0);
            return calls;
        }

        public bool Has(CommandPlace page) => _pages.Contains((page.Event, page.Page));

        public void Read(EventCommand[] commands, int ev)
        {
            Any |= shared.Picking.Any(commands);
            foreach (var c in commands)
                if (c.Code != Cmd.CallEvent) continue;
                else if (c.Arg(0) == 1) Add((c.Arg(1), c.Arg(2)), ev);
                else if (shared.Commons.TryGetValue(c.Arg(1), out var common))
                    foreach (var call in common.MapCalls) Add(call, ev);
        }

        private void Add((int Event, int Page) call, int ev) => _pages.Add(call.Event == MapEvent.This ? (ev, call.Page) : call);
    }

    private sealed partial class Part
    {
        private PageCalls? _pageCalls;

        private Guard? UnrunOf(MapEvent ev, int at)
        {
            if (PageRules.HiddenBy(ev.Pages, at, is2003) < 0) return null;
            var page = new CommandPlace(_map!.Id, ev.Id, ev.Pages[at].Number, -1);
            _pageCalls ??= CallsOn(_map);
            return _pageCalls.Any || shared.Started.Any || shared.Started.Has(page) ? null : _pageCalls.Has(page) ? Guard.Called : Guard.Hidden;
        }

        private PageCalls CallsOn(Map map)
        {
            var calls = new PageCalls(shared);
            foreach (var ev in map.Events.Values)
                foreach (var page in ev.Pages) calls.Read(page.Commands, ev.Id);
            return calls;
        }

        private PageRun?[] _pages = [];
        private MapEvent? _ev;
        private int _page;

        private PageRun? Page => _ev == null ? null : PageAt(_page);

        private PageRun PageAt(int at)
        {
            if (_pages.Length == 0) _pages = new PageRun?[_ev!.Pages.Count];
            return _pages[at] ??= new PageRun(this, _ev!, at);
        }

        private readonly Dictionary<(int Event, int Page), Guard?> _unrun = [];

        private bool OnlyCalled(CommandPlace page)
        {
            if (!_unrun.TryGetValue(page.Owner, out var unrun))
            {
                var ev = _map!.Events[page.Event];
                int at = 0;
                while (ev.Pages[at].Number != page.Page) at++;
                _unrun[page.Owner] = unrun = UnrunOf(ev, at);
            }
            return unrun != null;
        }

        private sealed class PageRun(Part part, MapEvent ev, int at)
        {
            private readonly EventPage _page = ev.Pages[at];
            private Need[]? _shows, _known;
            private bool? _hidden;
            private Frame? _frame;
            private List<Landing>? _landings;

            private CommandList List => new(_page.Commands, new CommandPlace(part._map!.Id, ev.Id, _page.Number, -1), ev.Id);

            private Need[] Shows => _shows ??= Need.Of(_page.Condition, part.Is2003);

            private bool Hidden => _hidden ??= PageRules.HiddenBy(ev.Pages, at, part.Is2003) >= 0;

            private bool Along => _page.Trigger != EventPage.Parallel;

            private Need[] Known => _known ??= [.. WhileShown()];

            public Guard? Unrun => Hidden ? part.UnrunOf(ev, at) : null;

            public Frame Frame => _frame ??= Hidden ? part.Start(List, Along, [Need.Unknown]) : part.Start(List, Along, Shows, Known);

            public List<Landing> Landings => _landings ??= Array.Exists(_page.Commands, c => part.Carries(c, here: true, ev.Id)) ? new Entering(part, Frame).All(Unrun) : [];

            public Guard Shown(Guard guard, int map, EventCommand? call = null)
            {
                if (Hidden || guard.Never) return guard;
                List<Need[]>? unless = null;
                var under = guard;
                for (int later = at + 1; later < ev.Pages.Count; later++)
                {
                    if (part.PageAt(later) is not { Hidden: false, Shows: { Length: > 0 } shows } page || page.Leads(map, call, under)) continue;
                    Join(unless ??= [.. guard.Unless], shows);
                    if (Least(shows, [.. under.Needs]) is [{ Checkable: true } only]) under = new Guard([.. under.Needs, only.Not()], guard.Unless, guard.Odds);
                }
                return unless == null ? guard : new Guard(guard.Needs, [.. unless], guard.Odds);
            }

            private List<Need> WhileShown()
            {
                var known = new List<Need>(Shows);
                for (int later = at + 1; later < ev.Pages.Count; later++)
                    if (Least(part.PageAt(later).Shows, known) is [{ Checkable: true } only]) known.Add(only.Not());
                return known;
            }

            private bool Leads(int map, EventCommand? call, Guard under)
            {
                var called = call == null ? null : part.List(call, ev.Id)?.Place;
                foreach (int line in Frame.Scene.Leads)
                {
                    var c = _page.Commands[line];
                    if ((c.PartyTarget is { } to ? map > 0 && to.Map == map : called != null && part.List(c, ev.Id)?.Place == called) && Covers(Frame.Under(line), under)) return true;
                }
                return map > 0 && Landings.Exists(landing => landing.Map == map && Covers(landing.Guard, under));
            }

            private bool Covers(Guard own, Guard under) =>
                !own.Never && (Shows.Length == 0 ? own : new Guard(Array.FindAll(own.Needs, need => !Need.Granted(Shows, need)), own.Unless, own.Odds)).Covers(under);
        }
    }
}
