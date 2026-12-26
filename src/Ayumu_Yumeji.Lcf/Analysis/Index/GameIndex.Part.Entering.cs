namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed partial class Part
    {
        private sealed record Landing(CommandPlace At, CommandPlace Call, bool Fixed, int Variable, Numbers? Maps, int X, int Y, Guard Guard) : IComparable<Landing>
        {
            public int Map => Maps != null && Maps.Single(out int map) ? map : 0;

            public CalledTeleport Under(int guard) => new(At, Call, Fixed, Variable, Maps, X, Y, guard);

            public int CompareTo(Landing? other) => other == null ? 1 : At.CompareTo(other.At) is not 0 and var order ? order : Call.CompareTo(other.Call);
        }

        private readonly List<Landing> _landings = [];

        private bool Carries(EventCommand c, bool here, int ev) => EffectsOf(c, here, ev) is { Transfers: true };

        private void Enter(PageRun page)
        {
            foreach (var landing in page.Landings) _landings.Add(landing with { Guard = page.Shown(landing.Guard, landing.Map) });
        }

        private void AddLandings()
        {
            if (_landings.Count == 0) return;
            var own = new Dictionary<CommandPlace, Guard>();
            foreach (var link in Links)
                if (!Guards[link.Guard].Never) own[link.At] = Guards[link.Guard];
            var (told, added) = (new List<Landing>(), new List<CalledTeleport>());
            foreach (var call in Neighbors(_landings, static (a, b) => a.Call == b.Call))
            {
                var maps = new HashSet<int>();
                foreach (var landing in call)
                    if (!own.TryGetValue(landing.At, out var alone) || !alone.Covers(landing.Guard)) maps.Add(landing.Map);
                told.AddRange(call.FindAll(landing => maps.Contains(landing.Map)));
            }
            foreach (var same in Neighbors([.. told.Order()], static (a, b) => a.CompareTo(b) == 0))
            {
                var ways = new List<Guard>();
                foreach (var landing in same)
                {
                    if (ways.Exists(known => known.Covers(landing.Guard))) continue;
                    ways.RemoveAll(landing.Guard.Covers);
                    ways.Add(landing.Guard);
                }
                foreach (var way in ways) added.Add(same[0].Under(Guards.Id(way)));
            }
            Called.InsertRange(0, added);
            _landings.Clear();
        }

        private static IEnumerable<List<Landing>> Neighbors(List<Landing> landings, Func<Landing, Landing, bool> together)
        {
            for (int first = 0, next; first < landings.Count; first = next)
            {
                next = first + 1;
                while (next < landings.Count && together(landings[first], landings[next])) next++;
                yield return landings.GetRange(first, next - first);
            }
        }

        private sealed class Entering(Part part, Frame root)
        {
            private readonly List<Landing> _found = [];
            private readonly HashSet<(int Event, int Page)> _chain = [root.Scene.Place.Owner];
            private readonly Stack<(Frame Frame, int Next)> _open = [];
            private CommandPlace _call;
            private int _left = part.Limits.CallCommands;

            public List<Landing> All(Guard? unrun)
            {
                foreach (int line in root.Scene.Leads)
                {
                    if (root.Scene.List[line].Code != Cmd.CallEvent || part.CalledBy(root, line) is not { } list) continue;
                    _call = root.Scene.Place with { Line = line };
                    var guard = unrun ?? root.Under(line);
                    if (guard.Never) Add(list, guard, commonsOnly: true);
                    else Follow(list, line, guard);
                }
                return _found;
            }

            private void Follow(CommandList list, int line, Guard guard)
            {
                int before = _found.Count;
                Enter(root, line, list, guard);
                while (_left > 0 && _open.TryPop(out var at))
                {
                    var scene = at.Frame.Scene;
                    if (at.Next == scene.Leads.Length)
                    {
                        _chain.Remove(scene.Place.Owner);
                        continue;
                    }
                    _left--;
                    _open.Push((at.Frame, at.Next + 1));
                    int lead = scene.Leads[at.Next];
                    var under = at.Frame.Under(lead);
                    if (scene.List[lead].PartyTarget is { } to) Add(scene.Place with { Line = lead }, to, under);
                    else if (part.CalledBy(at.Frame, lead) is { } called) Enter(at.Frame, lead, called, under);
                }
                if (_open.Count == 0) return;
                _open.Clear();
                _chain.Clear();
                _chain.Add(root.Scene.Place.Owner);
                _found.RemoveRange(before, _found.Count - before);
                Add(list, Unsure(guard));
            }

            private void Enter(Frame from, int line, CommandList list, Guard guard)
            {
                if (guard.Never) return;
                if (_left <= 0) Add(list, Unsure(guard));
                else if (_chain.Add(list.Place.Owner)) _open.Push((part.Inner(from, line, list, guard), 0));
            }

            private static Guard Unsure(Guard guard) => new([.. guard.Needs, Need.Unknown], guard.Unless, guard.Odds);

            private void Add(CommandList called, Guard guard, bool commonsOnly = false)
            {
                foreach (var list in part.Within([called], battles: false))
                    if (!commonsOnly || list.Place.InCommonEvent)
                        for (int line = 0; line < list.Commands.Length; line++)
                            if (list.Commands[line].PartyTarget is { } to) Add(list.Place with { Line = line }, to, guard, commonsOnly);
            }

            private void Add(CommandPlace at, (int Map, int X, int Y) to, Guard guard, bool never = false)
            {
                if (never || !guard.Never) _found.Add(new Landing(at, _call, true, 0, Numbers.Of(to.Map, to.Map), to.X, to.Y, guard));
            }
        }
    }
}
