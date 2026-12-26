using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed partial class Part
    {
        private sealed partial class Paths
        {
            public struct Spot()
            {
                public int Line = -1, Values = 0, Next = -1, Other = -1, Twin = -1, Asked = -1;
                public Question? Asks = null;
            }

            private readonly EventCommand[] _list;
            private readonly Flow _flow;
            private readonly OwnValues _own;
            private readonly List<Spot> _made;
            private readonly Stack<int> _open = [];
            private readonly int[] _at, _station;
            private Spot[] _spots = [];
            private int[] _above = [];
            private int[]? _seen;
            private int _walk;
            private bool _split;

            public Paths(Paths shape, Ways ways)
            {
                (_shape, _list, _flow, _own, _made) = (shape, shape._list, shape._flow, new OwnValues(ways, shape._own), shape._made);
                (_spots, _at, _station, _above, _split) = (shape._spots, shape._at, shape._station, shape._above, shape._split);
                (_into, _more) = (shape.Into(), shape._more);
            }

            public Paths(EventCommand[] list, Flow flow, OwnValues own, List<Spot> made, int[]? stations)
            {
                (_list, _flow, _own, _made, _at) = (list, flow, own, made, new int[list.Length + 1]);
                _station = stations ?? Stations();
                _made.Clear();
                Array.Fill(_at, -1);
                Enter(0, 0);
                while (_open.TryPop(out int spot)) Leave(spot);
                Order();
                while (_own.Any && Clears()) Order();
            }

            public static bool Turns(EventCommand c) => c.Code switch
            {
                Cmd.Branch or Cmd.BattleBranch or Cmd.EndLoop or Cmd.BreakLoop or Cmd.JumpToLabel or Cmd.EndEvent or Cmd.EraseEvent or Cmd.GameOver or Cmd.ReturnToTitle => true,
                Cmd.Loop => EndsByItself(c),
                var code => Flow.Arm(code),
            };

            public bool[] Behind(List<int> from)
            {
                var ahead = new Stack<int>();
                foreach (int line in from)
                    if (_station[line] != line) ahead.Push(_at[_station[line + 1]]);
                    else if (_at[line] is >= 0 and var spot)
                    {
                        ahead.Push(_spots[spot].Next);
                        ahead.Push(_spots[spot].Other);
                    }
                return Walked(ahead, []);
            }

            public bool[] Until(List<int> ends) => Walked(new Stack<int>([0]), ends);

            private bool[] Walked(Stack<int> ahead, List<int> ends)
            {
                var lines = new bool[_list.Length + 1];
                foreach (int line in ends) lines[line] = true;
                while (ahead.TryPop(out int spot))
                {
                    if (spot < 0 || _spots[spot] is var at && at.Line >= 0 && lines[at.Line]) continue;
                    if (at.Line >= 0) lines[at.Line] = true;
                    ahead.Push(at.Next);
                    ahead.Push(at.Other);
                }
                foreach (int line in ends) lines[line] = false;
                return lines;
            }

            private int[] Unseen()
            {
                _walk++;
                return _seen ??= new int[_spots.Length];
            }

            public Value? At(int line, Own own, out Own? open, out bool several)
            {
                (Value? all, open) = (null, null);
                bool unsure = false;
                for (int spot = _at[line]; spot >= 0; spot = _spots[spot].Twin)
                {
                    var value = _own.Of(own, _spots[spot].Values);
                    if (value.From == Source.Own) open = own with { Id = value.Id };
                    unsure |= value.From == Source.Unsure;
                    all = all?.Or(value, own.Id) ?? value;
                }
                several = !unsure && all is { From: Source.Unsure };
                if (unsure) open = null;
                return all;
            }

            private void Open(Spot from)
            {
                Push(from.Next);
                Push(from.Other);
            }

            private void Push(int spot)
            {
                if (spot >= 0) _open.Push(spot);
            }

            private int[] Stations()
            {
                var stations = new int[_list.Length + 1];
                stations[^1] = _list.Length;
                int[] afters = _flow.Afters;
                for (int line = _list.Length - 1; line >= 0; line--)
                {
                    int after = _own.Erases(_list[line]) ? _list.Length : afters[line];
                    stations[line] = after <= line || after == line + 1 && Stops(line, stations) ? line : stations[after];
                }
                return stations;
            }

            private bool Stops(int line, int[] stations) => _list[line] is var c && c.Code switch
            {
                Cmd.EndLoop or Cmd.ShowChoice or Cmd.EnemyEncounter or Cmd.OpenShop or Cmd.ShowInn or Cmd.BattleCallCommonEvent => true,
                Cmd.Branch or Cmd.BattleBranch => stations[_flow.Otherwise(line)] != stations[line + 1] || _own.Marks(c) || _own.Follows(c, line),
                Cmd.Loop => EndsByItself(c) || _own.Follows(c, line),
                Cmd.CallEvent => _own.Carries(c) || _own.Follows(c, line),
                _ => CommandEdit.Extended(c.Code) || c.PartyTarget != null || c.PartyMapVariable > 0 || _own.Follows(c, line),
            };

            public int Station(int line) => _station[line];

            private int Enter(int line, int values) => Put(_station[line], values);

            private int EnterArm(int line, int head, int values) =>
                line < _list.Length && Flow.Arm(_list[line].Code) && CommandRules.HeadCode(_list[line].Code) == head ? Put(line, values) : Enter(line, values);

            private int Put(int line, int values)
            {
                if (line > _own.Last) values = 0;
                int twins = 0;
                for (int spot = _at[line]; spot >= 0; spot = _made[spot].Twin, twins++)
                    if (_made[spot].Values == values) return spot;
                if (twins >= _own.Most && _own.Together(values, _made[_at[line]].Values) is var both && both != values) return Put(line, both);
                _open.Push(_made.Count);
                return _at[line] = Add(new Spot { Line = line, Values = values, Twin = _at[line] });
            }

            private int Add(Spot spot)
            {
                _made.Add(spot);
                return _made.Count - 1;
            }

            private void Leave(int spot)
            {
                var left = _made[spot];
                int line = left.Line, values = left.Values;
                if (line == _list.Length) return;
                var c = _list[line];
                switch (c.Code)
                {
                    case Cmd.Branch or Cmd.BattleBranch:
                        bool? holds = null;
                        if (c.Code == Cmd.Branch)
                            if (_own.Asks(c)) holds = _own.Ask(c, values, out left.Asks);
                            else
                            {
                                left.Asks = _flow.Asked(line);
                                if (_own.Any && left.Asks is { } asked && _own.Moved(asked.About, values) is { } own) left.Asks = _flow.Changed(line, own);
                            }
                        values = _own.After(c, line, values);
                        if (holds != false) left.Next = Enter(line + 1, values);
                        if (holds != true) left.Other = Enter(_flow.Otherwise(line), values);
                        if (left.Asks != null) (left.Next, left.Other) = (Add(new Spot { Next = left.Next, Asked = spot }), Add(new Spot { Next = left.Other, Asked = spot }));
                        break;
                    case Cmd.JumpToLabel:
                        left.Next = Enter(_flow.Afters[line], values);
                        break;
                    case Cmd.EndLoop when _flow.LoopStarts.TryGetValue(line, out int start):
                        values = _own.After(_list[start], start, values);
                        left.Next = Enter(start + 1, values);
                        if (EndsByItself(_list[start]) || EndsByItself(c)) left.Other = Enter(line + 1, values);
                        break;
                    case var code when Flow.Arm(code):
                        left.Next = Enter(line + 1, values);
                        left.Other = EnterArm(_flow.Next(line), CommandRules.HeadCode(code), values);
                        break;
                    default:
                        values = _own.After(c, line, values);
                        left.Next = EnterArm(line + 1, c.Code, values);
                        if (c.Code == Cmd.Loop && EndsByItself(c) && _flow.LoopEnds.TryGetValue(line, out int end)) left.Other = Enter(end + 1, values);
                        break;
                }
                _made[spot] = left;
            }

            private void Order()
            {
                var made = CollectionsMarshal.AsSpan(_made);
                var places = new int[made.Length];
                int first = made.Length + 1;
                _open.Push(0);
                while (_open.TryPop(out int spot))
                    if (spot < 0) places[~spot] = --first;
                    else if (places[spot] == 0)
                    {
                        places[spot] = -1;
                        _open.Push(~spot);
                        Push(made[spot].Other);
                        Push(made[spot].Next);
                    }
                _spots = new Spot[made.Length + 1 - first];
                for (int spot = 0; spot < made.Length; spot++)
                    if (places[spot] > 0)
                        _spots[places[spot] - first] = made[spot] with { Next = Placed(made[spot].Next), Other = Placed(made[spot].Other), Twin = Kept(made[spot].Twin), Asked = Placed(made[spot].Asked) };
                foreach (ref int spot in _at.AsSpan()) spot = Kept(spot);
                _split = Array.Exists(_spots, spot => spot.Twin >= 0);
                Rule();

                int Placed(int spot) => spot < 0 || places[spot] == 0 ? -1 : places[spot] - first;

                int Kept(int spot)
                {
                    while (spot >= 0 && places[spot] == 0) spot = _made[spot].Twin;
                    return Placed(spot);
                }
            }

            private void Rule()
            {
                _above = new int[_spots.Length];
                Array.Fill(_above, -1, 1, _spots.Length - 1);
                for (bool more = true; more; )
                {
                    more = false;
                    for (int spot = 0; spot < _spots.Length; spot++) more = Rule(spot, _spots[spot].Next) | Rule(spot, _spots[spot].Other) | more;
                }
            }

            private bool Rule(int spot, int next)
            {
                if (next <= 0) return false;
                int above = _above[next] < 0 ? spot : Shared(spot, _above[next]);
                if (above == _above[next]) return false;
                _above[next] = above;
                return next <= spot;
            }

            private bool Clears()
            {
                int[] below = new int[_spots.Length], beside = new int[_spots.Length];
                for (int spot = _spots.Length - 1; spot > 0; spot--) (beside[spot], below[_above[spot]]) = (below[_above[spot]], spot);
                var (known, clashing) = (new Dictionary<Own, List<int>>(), new List<int>());
                _open.Push(0);
                while (_open.TryPop(out int spot))
                {
                    if (spot < 0)
                    {
                        Note(known, ~spot, holds: false);
                        continue;
                    }
                    if (IsSide(spot))
                    {
                        if (Clashes(spot, known))
                        {
                            clashing.Add(spot);
                            continue;
                        }
                        Note(known, spot, holds: true);
                        _open.Push(~spot);
                    }
                    for (int next = below[spot]; next > 0; next = beside[next]) _open.Push(next);
                }
                if (clashing.Count == 0) return false;
                foreach (int side in clashing)
                {
                    ref var asked = ref _spots[_spots[side].Asked];
                    if (asked.Next == side) asked.Next = -1;
                    else asked.Other = -1;
                    asked.Asks = null;
                }
                _made.Clear();
                _made.AddRange(_spots);
                return true;
            }

            private void Note(Dictionary<Own, List<int>> known, int side, bool holds)
            {
                if (Asked(side).Roll is { } roll) Note(known, new Own(false, roll.Variable), side, holds);
                foreach (var need in Asked(side).Needs)
                    if (_own.Lasts(need)) Note(known, new Own(need.Kind == NeedKind.Switch, need.Id), side, holds);
            }

            private static void Note(Dictionary<Own, List<int>> known, Own about, int side, bool holds)
            {
                if (!known.TryGetValue(about, out var sides)) known[about] = sides = [];
                if (holds) sides.Add(side);
                else sides.RemoveAt(sides.Count - 1);
            }

            private bool Clashes(int side, Dictionary<Own, List<int>> known)
            {
                if (Asked(side).Roll is { } roll)
                    return known.TryGetValue(new Own(false, roll.Variable), out var sides) && sides.FindAll(other => Asked(other).Roll?.SameRoll(roll) == true) is { Count: > 0 } rolls &&
                           Hits([Rolled(side), .. rolls.Select(Rolled)]) == 0;
                foreach (var need in Answer(side, Asked(side)))
                {
                    if (!_own.Lasts(need)) continue;
                    var denied = need.Not();
                    if (_own.Given(denied) && !Asks(side).Made) return true;
                    if (!known.TryGetValue(new Own(need.Kind == NeedKind.Switch, need.Id), out var others)) continue;
                    foreach (int other in others)
                        if (Grants(other, denied) && !Asks(side).Made && !Asks(other).Made) return true;
                }
                return false;
            }

            private bool Grants(int side, Need need)
            {
                Need[] needs = Asked(side).Needs;
                if (Asker(side).Next != side) return needs is [var only] && only.Not().Implies(need);
                foreach (var known in needs)
                    if (known.Implies(need)) return true;
                return false;
            }

            private int Shared(int a, int b)
            {
                while (a != b)
                    if (a > b) a = _above[a];
                    else b = _above[b];
                return a;
            }
        }
    }
}
