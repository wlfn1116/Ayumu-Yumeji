using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed partial class Part
    {
        private readonly record struct Run(int First, int Last, Holding Held);

        private sealed class Arm
        {
            public readonly Dictionary<int, (bool Has, Holding Held)> Changed = [];
            public Run[] Runs = [];
            public Whereabouts Player;
        }

        private sealed class Fork
        {
            private readonly List<Arm> _arms = [];
            private int _ended;
            public int Indent { get; private set; }
            public int Mark { get; private set; }
            public bool Choice { get; private set; }
            public Run[] Runs { get; private set; } = [];
            public Whereabouts Player { get; private set; }
            public bool Split;

            public ReadOnlySpan<Arm> Ends => CollectionsMarshal.AsSpan(_arms)[.._ended];

            public Fork Begin(int indent, bool choice, int mark, Run[] runs, Whereabouts player)
            {
                (Indent, Choice, Mark, Runs, Player, Split, _ended) = (indent, choice, mark, runs, player, false, 0);
                return this;
            }

            public Arm End(Run[] runs, Whereabouts player)
            {
                if (_ended == _arms.Count) _arms.Add(new Arm());
                var arm = _arms[_ended++];
                arm.Changed.Clear();
                (arm.Runs, arm.Player) = (runs, player);
                return arm;
            }
        }

        private List<Fork> _forks = [];
        private List<(int Variable, bool Had, Holding Was)> _undo = [];
        private readonly Stack<Fork> _spare = [];
        private readonly HashSet<int> _changed = [];
        private readonly List<(int Variable, Holding Held)> _joins = [];
        private bool _stopped;

        private void Split(EventCommand c)
        {
            bool choice = c.Code is Cmd.ShowChoice or Cmd.ChoiceCase or Cmd.ChoiceEnd;
            if (c.Code == Cmd.ShowChoice) Waited();
            if (c.Code is Cmd.Branch or Cmd.ShowChoice) _forks.Add((_spare.TryPop(out var spare) ? spare : new Fork()).Begin(c.Indent, choice, _undo.Count, [.. _runs], _player));
            else if (ForkOf(c, choice) is { } fork)
            {
                bool split = fork.Split;
                if (split || !choice) EndArm(fork);
                fork.Split = true;
                if (c.Code is Cmd.Else or Cmd.ChoiceCase) return;
                if (choice || !split) fork.End(fork.Runs, fork.Player);
                Join(fork);
                _spare.Push(fork);
            }
        }

        private Fork? ForkOf(EventCommand c, bool choice)
        {
            if (_forks.Count > 0 && _forks[^1].Indent == c.Indent && _forks[^1].Choice == choice) return _forks[^1];
            Forget();
            _player = _player.OrAnywhere;
            _forks.Clear();
            _undo.Clear();
            return null;
        }

        private void EndArm(Fork fork)
        {
            if (!_stopped)
            {
                var changed = fork.End([.. _runs], _player).Changed;
                for (int i = fork.Mark; i < _undo.Count; i++) changed[_undo[i].Variable] = (_held.TryGetValue(_undo[i].Variable, out var now), now);
            }
            (_stopped, _player) = (false, fork.Player);
            for (int i = _undo.Count - 1; i >= fork.Mark; i--)
            {
                var (variable, had, was) = _undo[i];
                if (had) _held[variable] = was;
                else _held.Remove(variable);
            }
            _undo.RemoveRange(fork.Mark, _undo.Count - fork.Mark);
            _runs.Clear();
            _runs.AddRange(fork.Runs);
        }

        private void Join(Fork fork)
        {
            _forks.RemoveAt(_forks.Count - 1);
            var ends = fork.Ends;
            if (ends.IsEmpty)
            {
                Forget();
                _stopped = true;
                return;
            }
            _changed.Clear();
            _joins.Clear();
            bool ran = false;
            _player = ends[0].Player;
            foreach (var arm in ends)
            {
                _player = _player.Or(arm.Player);
                foreach (int variable in arm.Changed.Keys) _changed.Add(variable);
                ran |= arm.Runs.Length > 0;
            }
            foreach (int variable in _changed)
            {
                Holding? joined = null;
                foreach (var arm in ends)
                {
                    var held = arm.Changed.TryGetValue(variable, out var change) ? change.Has ? change.Held : InRuns(arm.Runs, variable)
                             : _held.TryGetValue(variable, out var before) ? before : InRuns(arm.Runs, variable);
                    joined = joined is { } so ? Meet(so, held) : held;
                    if (joined == null) break;
                }
                _joins.Add((variable, joined ?? new Holding(null, variable)));
            }
            if (ran)
            {
                var ways = new Run[ends.Length][];
                for (int i = 0; i < ways.Length; i++) ways[i] = ends[i].Runs;
                MeetRuns(ways, _runs);
                Bound();
            }
            else _runs.Clear();
            foreach (var (variable, held) in _joins) SetHeld(variable, held);
        }

        private static void MeetRuns(ReadOnlySpan<Run[]> ways, List<Run> into)
        {
            into.Clear();
            if (ways.IsEmpty) return;
            int prefix = int.MaxValue;
            foreach (var runs in ways) prefix = Math.Min(prefix, runs.Length);
            for (int i = 0; i < prefix; i++)
            {
                bool same = true;
                foreach (var runs in ways) same = same && Same(runs[i], ways[0][i]);
                if (same) continue;
                prefix = i;
                break;
            }
            for (int i = 0; i < prefix; i++) into.Add(ways[0][i]);
            List<(int First, int Last)>? extra = null;
            foreach (var runs in ways)
                for (int i = prefix; i < runs.Length; i++) (extra ??= []).Add((Math.Min(runs[i].First, runs[i].Last), Math.Max(runs[i].First, runs[i].Last)));
            if (extra == null) return;
            extra.Sort();
            for (int i = 0; i < extra.Count; i++)
            {
                var (first, last) = extra[i];
                while (i + 1 < extra.Count && (long)extra[i + 1].First <= (long)last + 1) last = Math.Max(last, extra[++i].Last);
                into.Add(new Run(first, last, Holding.Anything));
            }
        }

        private static bool Same(Run a, Run b) =>
            a.First == b.First && a.Last == b.Last && (a.Held.Maps, b.Held.Maps) switch
            {
                (null, null) => a.Held.Variable == b.Held.Variable,
                ({ } x, { } y) => ReferenceEquals(x, y) || (x.Anything && y.Anything),
                _ => false,
            };

        private void Bound() => Bound(_runs, shared.Limits.Runs);

        private static void Bound(List<Run> runs, int most)
        {
            if (runs.Count <= most) return;
            int first = int.MaxValue, last = int.MinValue;
            foreach (var run in runs) (first, last) = (Math.Min(first, Math.Min(run.First, run.Last)), Math.Max(last, Math.Max(run.First, run.Last)));
            runs.Clear();
            runs.Add(new Run(first, last, Holding.Anything));
        }

        private static Holding InRuns(ReadOnlySpan<Run> runs, int variable)
        {
            for (int i = runs.Length - 1; i >= 0; i--)
                if (runs[i].First <= variable && variable <= runs[i].Last) return runs[i].Held;
            return new Holding(null, variable);
        }
    }
}
