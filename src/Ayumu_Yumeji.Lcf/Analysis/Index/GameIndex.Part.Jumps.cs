namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed partial class Part
    {
        private EventCommand[] _list = [];
        private Flow? _flow;

        private Flow Flows() => _flow ??= new Flow(_list, ManiacLoops);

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
                case Cmd.EndLoop:
                    if (!Flows().LoopStarts.TryGetValue(line, out int start)) return;
                    if (!EndsByItself(_list[start]) && !EndsByItself(c)) break;
                    Forget();
                    Lose(line);
                    _stopped = false;
                    return;
            }
            Forget();
            _stopped = true;
        }

        private static bool EndsByItself(EventCommand loop) => loop.Args.Length >= 5 && loop.Arg(0) != 0;

        private void Repeat(int line)
        {
            if (!Flows().LoopEnds.TryGetValue(line, out int repeat))
            {
                Forget();
                return;
            }
            var writes = Writes(line + 1, repeat - 1);
            After(writes);
            if (writes.Any) Return(line);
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
            private int[]? _nexts, _closes, _afters;
            private Question?[]? _questions;
            private Dictionary<Point, Question>? _changed;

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

            public bool Repeats => Back.Count > 0 || LoopStarts.Count > 0;

            public int AfterBreak(int line) => CommandRules.BreakTarget(_list, line, _maniac) is >= 0 and var end ? end + 1 : -1;

            public int[] Afters => _afters ??= [.. _list.Select((c, line) => c.Code switch
            {
                Cmd.EndEvent or Cmd.GameOver or Cmd.ReturnToTitle => _list.Length,
                Cmd.JumpToLabel => Labels.GetValueOrDefault(c.Arg(0), line + 1),
                Cmd.BreakLoop => AfterBreak(line) is >= 0 and var after ? after : _list.Length,
                var code when Arm(code) => Close(line),
                _ => line + 1,
            })];

            public static bool Arm(int code) => CommandEdit.Continues(code) && CommandRules.Opens(code);

            public int Next(int line) => Skip(_nexts ??= new int[_list.Length], line, closing: false);

            public int Close(int line) => Skip(_closes ??= new int[_list.Length], line, closing: true);

            private int Skip(int[] known, int line, bool closing)
            {
                if (known[line] > 0) return known[line];
                int next = line + 1, indent = _list[line].Indent, head = Arm(_list[line].Code) ? CommandRules.HeadCode(_list[line].Code) : _list[line].Code;
                while (next < _list.Length && (_list[next].Indent > indent || CommandRules.HeadCode(_list[next].Code) != head || closing && Arm(_list[next].Code))) next++;
                return known[line] = next;
            }

            public int Otherwise(int branch)
            {
                int next = Next(branch);
                return next < _list.Length && _list[next].Indent == _list[branch].Indent && Arm(_list[next].Code) ? next + 1 : next;
            }

            public Question? Asked(int branch) => (_questions ??= new Question?[_list.Length])[branch] ??= OwnValues.Asked(_list[branch]);

            public Question Changed(int branch, Own own)
            {
                _changed ??= [];
                var at = new Point(own, branch);
                return _changed.TryGetValue(at, out var known) ? known : _changed[at] = OwnValues.AboutChanged(_list[branch], own);
            }
        }

        private sealed record Snapshot(Dictionary<int, Holding> Held, Run[] Runs, Whereabouts Player);

        private void Hold(int line)
        {
            if (_stopped) return;
            var flow = Flows();
            var here = _held.Count <= shared.Limits.HeldAtJump ? new Snapshot(new Dictionary<int, Holding>(_held), [.. _runs], _player) : new Snapshot([], [], _player);
            if (flow.Ahead.TryGetValue(line, out var before))
            {
                var held = new Dictionary<int, Holding>();
                foreach (var (variable, was) in before.Held)
                    if (here.Held.TryGetValue(variable, out var now) && Meet(was, now) is { } both) held[variable] = both;
                var runs = new List<Run>();
                MeetRuns([before.Runs, here.Runs], runs);
                Bound(runs, shared.Limits.Runs);
                here = new Snapshot(held, [.. runs], before.Player.Or(_player));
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
                (_stopped, _player) = (false, arrived.Player);
                return;
            }
            _player = _player.Or(arrived.Player);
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
