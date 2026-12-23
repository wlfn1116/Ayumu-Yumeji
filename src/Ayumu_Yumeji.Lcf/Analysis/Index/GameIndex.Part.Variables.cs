using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed partial class Part
    {
        private readonly record struct Holding(Numbers? Maps, int Variable)
        {
            public static Holding Anything => Of(Numbers.Any());

            public static Holding Of(Numbers maps) => new(maps, 0);
        }

        private Dictionary<int, Holding> _held = [];
        private List<Run> _runs = [];
        private bool _along;
        private readonly Dictionary<Numbers, CommandPlace> _rolls = new(ReferenceEqualityComparer.Instance);

        private Holding Held(int variable) => _held.TryGetValue(variable, out var held) ? held : InRuns(CollectionsMarshal.AsSpan(_runs), variable);

        private void SetHeld(int variable, Holding held)
        {
            if (_forks.Count > 0) _undo.Add((variable, _held.TryGetValue(variable, out var was), was));
            _held[variable] = held;
        }

        private void RemoveHeld(int variable)
        {
            if (_held.Remove(variable, out var was) && _forks.Count > 0) _undo.Add((variable, true, was));
        }

        private void Forget()
        {
            if (_forks.Count > 0)
                foreach (var (variable, was) in _held) _undo.Add((variable, true, was));
            _held.Clear();
            _runs.Clear();
        }

        public void Begin(EventCommand[] list)
        {
            Forget();
            _rolls.Clear();
            _forks.Clear();
            _undo.Clear();
            _stopped = false;
            (_list, _flow) = (list, null);
        }

        public void Track(EventCommand c, CommandPlace at)
        {
            switch (c.Code)
            {
                case Cmd.Comment or Cmd.CommentLine or Cmd.EmptyLine or Cmd.End or Cmd.PlaySound or Cmd.PlayBgm or Cmd.MessageLine: return;
                case Cmd.Variable or Cmd.MemorizeLocation or Cmd.StoreTerrainId or Cmd.StoreEventId:
                    Assign(c, at);
                    return;
                case Cmd.InputNumber or Cmd.KeyInput or Cmd.SimulatedAttack:
                    Assign(c, at);
                    break;
                case Cmd.Switch:
                    Start(c);
                    return;
                case Cmd.MoveEvent:
                    foreach (var step in MoveRoute.Switches(c))
                        if (step.Code == MoveStep.SwitchOn) Start(step.A);
                    break;
                case Cmd.Branch or Cmd.Else or Cmd.EndBranch or Cmd.ShowChoice or Cmd.ChoiceCase or Cmd.ChoiceEnd:
                    Split(c);
                    return;
                case Cmd.EndEvent or Cmd.JumpToLabel or Cmd.BreakLoop or Cmd.EndLoop:
                    Jump(c, at.Line);
                    return;
                case Cmd.Loop:
                    Repeat(at.Line);
                    return;
                case Cmd.Label:
                    if (!Flows().Back.Contains(at.Line)) return;
                    Forget();
                    _stopped = false;
                    return;
                case Cmd.CallEvent:
                    var calls = c.Arg(0) is 0 or 1 ? CallWrites(c) : null;
                    Start(calls ?? AnySwitch);
                    if (calls is not { Any: false, Transfers: false }) break;
                    After(calls);
                    return;
            }
            bool moves = c.PartyTarget != null || c.PartyMapVariable > 0;
            if (c.PartyTarget is { } to && _along)
            {
                Waited();
                (_moved, _away) = (true, to.Map);
                Waited();
                return;
            }
            if (moves) (_moved, _away) = (true, 0);
            if (moves || CommandWrites.Unknown(c.Code) || c.Code >= 20000 || c.Code is Cmd.CallEvent or Cmd.EnemyEncounter or Cmd.EraseEvent) Forget();
            else Waited();
        }

        private void Assign(EventCommand c, CommandPlace at)
        {
            if (c.Code != Cmd.Variable)
            {
                foreach (var param in CommandWrites.Written(c))
                    Put(Assignment.To(param.Read(c.Args), at, c.Code == Cmd.MemorizeLocation && param.Index == 0 ? Assignment.Here : Assignment.Unknown));
                return;
            }
            int target = c.Arg(0), operand = c.Arg(4);
            byte kind = operand switch
            {
                >= 0 and <= 3 => (byte)operand,
                6 when c.Arg(6) == 0 && c.Arg(5) is not (>= 10002 and <= 10004) => Assignment.Here,
                _ => Assignment.Unknown,
            };
            Put(new Assignment(at, target > 2 ? -1 : c.Arg(1), target == 1 ? c.Arg(2) : c.Arg(1), target >= 2, (byte)c.Arg(3), kind, c.Arg(5), c.Arg(6)));
        }

        private void Put(Assignment a)
        {
            if (!a.ByPointer)
            {
                if (!_quiet) Assignments.Add(a);
                Wrote(a.First, a.Last, a);
                return;
            }
            if (a.First > 0 && Held(a.First).Maps is { Anything: false, Runs.Count: > 0 } targets && targets.Size <= shared.Limits.PointerWrites)
            {
                if (!_quiet)
                    foreach (var (from, to) in targets.Runs) Assignments.Add(a with { First = from, Last = to, ByPointer = false });
                if (targets.Single(out int variable)) Wrote(variable, variable, a with { First = variable, Last = variable, ByPointer = false });
                else Forget();
                return;
            }
            if (!_quiet) Assignments.Add(a);
            Forget();
        }

        private void Wrote(int first, int last, Assignment a)
        {
            if (first == last)
            {
                SetHeld(first, Result(first, a));
                return;
            }
            if (first > last) (first, last) = (last, first);
            foreach (int variable in _held.Keys)
                if (first <= variable && variable <= last) _dropped.Add(variable);
            foreach (int variable in _dropped) RemoveHeld(variable);
            _dropped.Clear();
            _runs.Add(new Run(first, last, a.Op == 0 ? Result(first, a) : Holding.Anything));
            Bound();
        }

        private int? Here() => _map == null ? null : !_moved ? _map.Id : _away > 0 ? _away : null;

        private Holding Result(int variable, Assignment a)
        {
            Holding written = a.Operand switch
            {
                0 => Holding.Of(Numbers.Of(a.X, a.X)),
                3 => Holding.Of(Rolled(Numbers.Of(a.X, a.Y), a.At)),
                1 => Held(a.X),
                2 => Held(a.X).Maps is { } pointer && pointer.Single(out int from) ? Held(from) : Holding.Anything,
                Assignment.Here => Holding.Of(Here() is int here ? Numbers.Of(here, here) : new Numbers()),
                _ => Holding.Anything,
            };
            if (a.Op == 0) return written;
            if (Held(variable).Maps is { } was && was.Single(out int left) && written.Maps is { } by && by.Single(out int right)
                && Arithmetic(a.Op, left, right) is int result)
                return Holding.Of(Numbers.Of(result, result));
            return Holding.Anything;
        }

        private Numbers Rolled(Numbers values, CommandPlace at)
        {
            _rolls[values] = at;
            return values;
        }

        private static int? Arithmetic(byte op, int left, int right) => op switch
        {
            1 => (int)Math.Clamp((long)left + right, -9999999, 9999999),
            2 => (int)Math.Clamp((long)left - right, -9999999, 9999999),
            3 => (int)Math.Clamp((long)left * right, -9999999, 9999999),
            4 when right != 0 => left / right,
            5 when right != 0 => left % right,
            _ => null,
        };
    }
}
