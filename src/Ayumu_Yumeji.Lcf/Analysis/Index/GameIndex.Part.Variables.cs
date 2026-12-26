using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed partial class Part
    {
        private readonly record struct Holding(Numbers? Maps, int Variable)
        {
            public static Holding Anything { get; } = Of(Numbers.Any());

            public static Holding Of(Numbers maps) => new(maps, 0);
        }

        private Dictionary<int, Holding> _held = [];
        private List<Run> _runs = [];
        private bool _along;
        private readonly long _most = RuntimeLimits.Official(Measure.Variable, is2003);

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
            _forks.Clear();
            _undo.Clear();
            _stopped = false;
            (_list, _flow) = (list, null);
        }

        public void Track(EventCommand c, CommandPlace at)
        {
            foreach (var uses in CommandExpressions.Of(c))
            {
                foreach (int variable in uses.WriteVariables) Put(Assignment.To(variable, at));
                foreach (var run in uses.Runs)
                    if (run is { Written: true, Kind: ExpressionKind.Variable }) Put(Assignment.To(run.First, run.Last, at));
                if (uses.WrittenByNumber.Contains(ExpressionKind.Variable)) Put(Assignment.ToAny(at));
            }
            switch (c.Code)
            {
                case Cmd.Comment or Cmd.CommentLine or Cmd.EmptyLine or Cmd.End or Cmd.PlaySound or Cmd.PlayBgm or Cmd.FadeOutBgm or Cmd.MemorizeBgm or
                     Cmd.PlayMemorizedBgm or Cmd.MessageLine: return;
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
                    Assign(c, at);
                    Repeat(at.Line);
                    return;
                case Cmd.Label:
                    if (!Flows().Back.Contains(at.Line)) return;
                    Forget();
                    Return(at.Line);
                    _stopped = false;
                    return;
                case Cmd.CallEvent:
                    var calls = c.Arg(0) is 0 or 1 ? CallWrites(c, Home, _event) : null;
                    Start(calls ?? AnySwitch);
                    if (calls is not { Transfers: false }) _player = _player.OrAnywhere;
                    if (calls is not { Any: false, Transfers: false }) break;
                    After(calls);
                    return;
                case var code when CommandEdit.Extended(code):
                    Assign(c, at);
                    break;
            }
            if (c.PartyTarget != null || c.PartyMapVariable > 0)
            {
                int to = c.PartyTarget?.Map ?? (Held(c.PartyMapVariable).Maps is { } maps && maps.Single(out int known) ? known : Whereabouts.Anywhere);
                Waited();
                if (!Home || to != _map!.Id) _player = new Whereabouts(false, to);
                Waited();
                return;
            }
            if (c.Code == Cmd.CallCommand) _player = _player.OrAnywhere;
            else if (c.Code >= 20000) Lose(at.Line);
            if (CommandWrites.Unknown(c.Code) || c.Code >= 20000 || c.Code is Cmd.CallEvent or Cmd.EnemyEncounter or Cmd.EraseEvent) Forget();
            else Waited();
        }

        private void Assign(EventCommand c, CommandPlace at)
        {
            if (c.Code != Cmd.Variable)
            {
                foreach (var written in Written(c, at)) Put(written);
                return;
            }
            int target = c.Arg(0);
            Put(new Assignment(at, target > 2 ? -1 : c.Arg(1), target == 1 ? c.Arg(2) : c.Arg(1), target >= 2, (byte)c.Arg(3), Assignment.OperandOf(c), c.Arg(5), c.Arg(6)));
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

        private Numbers Here() => _map == null ? new() : Home ? Numbers.Of(_map.Id, _map.Id) : _player.Home ? Numbers.Perhaps(_map.Id) : _player.Away is > 0 and var away ? Numbers.Of(away, away) : new();

        private Holding Result(int variable, Assignment a)
        {
            Holding written = a.Operand switch
            {
                0 => Holding.Of(Numbers.Of(a.X, a.X)),
                Assignment.Rolled => Holding.Of(new Numbers.Rolled(a.X, a.Y, a.At, a.First == a.Last ? variable : 0)),
                1 => Held(a.X),
                2 => Held(a.X).Maps is { } pointer && pointer.Single(out int from) ? Held(from) : Holding.Anything,
                Assignment.Here => Holding.Of(Here()),
                _ => Holding.Anything,
            };
            if (a.Op == 0) return written;
            if (Held(variable).Maps is { } was && was.Single(out int left) && written.Maps is { } by && by.Single(out int right)
                && Arithmetic(a.Op, left, right) is int result)
                return Holding.Of(Numbers.Of(result, result));
            return Holding.Anything;
        }

        private int? Arithmetic(byte op, long left, long right)
        {
            long? result = op switch
            {
                1 => left + right,
                2 => left - right,
                3 => left * right,
                4 when right != 0 => left / right,
                5 when right != 0 => left % right,
                _ => null,
            };
            return Math.Abs(left) <= _most && result is { } value && Math.Abs(value) <= _most ? (int)value : null;
        }
    }
}
