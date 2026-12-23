namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed partial class Part
    {
        private EventCommand[] _list = [];
        private Flow? _flow;

        private Flow Flows() => _flow ??= new Flow(_list, shared.ManiacLoops);

        private void Jump(EventCommand c, int line)
        {
            switch (c.Code)
            {
                case Cmd.JumpToLabel:
                    if (!Flows().Labels.TryGetValue(c.Arg(0), out int label)) return;
                    if (label > line) Hold(label);
                    break;
                case Cmd.BreakLoop:
                    if (Flows().AfterBreak(line) is int after and >= 0) Hold(after);
                    break;
                case Cmd.EndLoop when !Flows().LoopStarts.ContainsKey(line): return;
            }
            Forget();
            _stopped = true;
        }

        private void Repeat(int line)
        {
            if (Flows().LoopEnds.TryGetValue(line, out int repeat)) After(Writes(line + 1, repeat - 1));
            else Forget();
        }

        private void After(CommandWrites writes)
        {
            Drop(writes);
            if (writes.Yields) Waited();
        }

        private sealed class Flow
        {
            public readonly Dictionary<int, int> Labels = [], LoopEnds = [], LoopStarts = [];
            public readonly HashSet<int> Back = [];
            public readonly Dictionary<int, Snapshot> Ahead = [];
            private readonly EventCommand[] _list;
            private readonly bool _maniac;

            public Flow(EventCommand[] list, bool maniac)
            {
                (_list, _maniac) = (list, maniac);
                for (int i = 0; i < list.Length; i++)
                    if (list[i].Code == Cmd.Label) Labels.TryAdd(list[i].Arg(0), i);
                    else if (list[i].Code == Cmd.EndLoop)
                        for (int j = i - 1; j >= 0 && list[j].Indent >= list[i].Indent; j--)
                            if (list[j].Indent == list[i].Indent && list[j].Code == Cmd.Loop)
                            {
                                LoopStarts[i] = j;
                                LoopEnds[j] = Math.Max(LoopEnds.GetValueOrDefault(j), i);
                                break;
                            }
                for (int i = 0; i < list.Length; i++)
                    if (list[i].Code == Cmd.JumpToLabel && Labels.TryGetValue(list[i].Arg(0), out int label) && label <= i) Back.Add(label);
            }

            public int AfterBreak(int line) => CommandRules.BreakTarget(_list, line, _maniac) is >= 0 and var end ? end + 1 : -1;
        }

        private sealed record Snapshot(Dictionary<int, Holding> Held, Run[] Runs);

        private void Hold(int line)
        {
            if (_stopped) return;
            var flow = Flows();
            var here = _held.Count <= shared.Limits.HeldAtJump ? new Snapshot(new Dictionary<int, Holding>(_held), [.. _runs]) : new Snapshot([], []);
            if (flow.Ahead.TryGetValue(line, out var before))
            {
                var held = new Dictionary<int, Holding>();
                foreach (var (variable, was) in before.Held)
                    if (here.Held.TryGetValue(variable, out var now) && Meet(was, now) is { } both) held[variable] = both;
                var runs = new List<Run>();
                MeetRuns([before.Runs, here.Runs], runs);
                Bound(runs, shared.Limits.Runs);
                here = new Snapshot(held, [.. runs]);
            }
            flow.Ahead[line] = here;
        }

        public void Land(int line)
        {
            if (_flow is not { Ahead.Count: > 0 } flow || !flow.Ahead.Remove(line, out var arrived)) return;
            if (_stopped)
            {
                Forget();
                foreach (var (variable, held) in arrived.Held) SetHeld(variable, held);
                _runs.AddRange(arrived.Runs);
                _stopped = false;
                return;
            }
            foreach (var (variable, held) in _held.ToList())
                if (!arrived.Held.TryGetValue(variable, out var other) || Meet(held, other) is not { } both) RemoveHeld(variable);
                else if (!both.Equals(held)) SetHeld(variable, both);
            MeetRuns([[.. _runs], arrived.Runs], _runs);
            Bound();
        }

        private static Holding? Meet(Holding a, Holding b)
        {
            if (a.Maps is { } x && b.Maps is { } y)
            {
                if (ReferenceEquals(x, y)) return a;
                var both = x.Copy();
                both.Add(y);
                return Holding.Of(both);
            }
            return a.Maps == null && b.Maps == null && a.Variable == b.Variable ? a : null;
        }
    }
}
