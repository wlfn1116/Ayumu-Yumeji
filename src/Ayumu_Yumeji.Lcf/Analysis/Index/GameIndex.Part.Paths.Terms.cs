using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed partial class Part
    {
        private sealed record Terms(List<(Need Need, bool Around)> Needs, List<Need[]> Unless, List<Draw> Rolls, HashSet<Own> Open)
        {
            public static readonly Terms None = new([], [], [], []);
            private List<Chance>? _chances;

            public List<Chance> Chances => _chances ??= [.. Rolls.Where((roll, i) => Rolls.FindIndex(roll.SameRoll) == i).Select(roll => new Chance(roll, ChanceOf(About(roll, Rolls))))];
        }

        private sealed partial class Paths
        {
            private int[]? _into, _circle, _taken;
            private int[] _more = [];
            private int _asked;
            private Paths? _plain;
            private readonly Paths? _shape;

            public Terms? To(int line)
            {
                if (_at[line] < 0) return null;
                bool[] leads = Before(line);
                var terms = new Terms([], [], [], []);
                _taken ??= new int[_spots.Length];
                _asked++;
                foreach (int[] sides in Always(line))
                {
                    bool around = Around(sides[0], line), again = Array.TrueForAll(sides, RollsAgain);
                    if (again || Decides(sides, leads) || around && Asks(sides[0]) is not { Made: true, Open: null }) Take(terms, sides[0], around, again);
                    foreach (int side in sides) _taken[side] = _asked;
                }
                for (int spot = 0; spot < _spots.Length; spot++)
                    if (leads[spot] && _spots[spot] is { Asks: not null } asked)
                    {
                        if (!leads[asked.Next] && _taken[asked.Other] != _asked) Shut(terms, spot, asked.Next, leads, line);
                        if (!leads[asked.Other] && _taken[asked.Next] != _asked) Shut(terms, spot, asked.Other, leads, line);
                    }
                foreach (var (need, _) in terms.Needs)
                    if (_own.Unfollowed(need) is { } own && Holds(terms, need.Not())) terms.Open.Add(own);
                foreach (Need[] exit in terms.Unless)
                    if (Array.TrueForAll(exit, part => part.Checkable && Holds(terms, part)))
                        foreach (var part in exit)
                            if (_own.Unfollowed(part) is { } own) terms.Open.Add(own);
                return terms;
            }

            private bool Holds(Terms terms, Need need)
            {
                foreach (var (known, _) in terms.Needs)
                    if (known.Implies(need)) return true;
                return _own.Given(need);
            }

            private bool Decides(int[] sides, bool[] leads)
            {
                foreach (int side in sides)
                    if (leads[side] && leads[Opposite(side)]) return false;
                return true;
            }

            private List<int[]> Always(int line)
            {
                var always = new List<int[]>();
                foreach (int side in Sides(_at[line]))
                    if (InAll(side, line) is { } same) always.Add(same);
                return WithPlain(always, line);
            }

            private int[]? InAll(int side, int line)
            {
                if (_spots[_at[line]].Twin < 0) return [side];
                var same = new List<int> { side };
                for (int twin = _spots[_at[line]].Twin; twin >= 0; twin = _spots[twin].Twin)
                {
                    int other = twin;
                    while (other > 0 && !(IsSide(other) && Same(side, other))) other = _above[other];
                    if (other == 0) return null;
                    same.Add(other);
                }
                return [.. same];
            }

            private bool Same(int side, int other)
            {
                var (a, b) = (Asker(side), Asker(other));
                return side == other || a.Line == b.Line && a.Next == side == (b.Next == other) && a.Asks!.Same(b.Asks!);
            }

            private List<int[]> WithPlain(List<int[]> always, int line)
            {
                if (!_split) return always;
                var plain = Plain;
                int own = always.Count;
                foreach (int side in plain.Sides(plain._at[line]))
                {
                    int asked = plain.Asker(side).Line;
                    bool holds = plain.Asker(side).Next == side;
                    if (!Has(always, asked, holds) && Everywhere(asked, holds) is { } everywhere) always.Add(everywhere);
                }
                return always.Count == own ? always : [.. always.OrderBy(sides => Asker(sides[0]).Line)];
            }

            private Paths Plain => _shape?.Plain ?? (_plain ??= _own.Plain(_station));

            private bool Has(List<int[]> always, int line, bool holds)
            {
                foreach (int[] sides in always)
                    if (Asker(sides[0]) is var asked && asked.Line == line && asked.Next == sides[0] == holds) return true;
                return false;
            }

            private int[]? Everywhere(int line, bool holds)
            {
                var sides = new List<int>();
                for (int spot = _at[line]; spot >= 0; spot = _spots[spot].Twin)
                {
                    int side = holds ? _spots[spot].Next : _spots[spot].Other;
                    if (side < 0) continue;
                    if (_spots[spot].Asks == null || sides.Count > 0 && !Same(sides[0], side)) return null;
                    sides.Add(side);
                }
                return [.. sides];
            }

            private int[] Into()
            {
                if (_into != null) return _into;
                (_into, _more) = (new int[_spots.Length], new int[_spots.Length * 2]);
                Array.Fill(_into, -1);
                for (int spot = 0; spot < _spots.Length; spot++)
                {
                    if (_spots[spot].Next is >= 0 and var next) (_more[spot * 2], _into[next]) = (_into[next], spot * 2);
                    if (_spots[spot].Other is >= 0 and var other) (_more[spot * 2 + 1], _into[other]) = (_into[other], spot * 2 + 1);
                }
                return _into;
            }

            private int[] Circles()
            {
                var (into, circle) = (Into(), new int[_spots.Length]);
                for (int first = 0; first < circle.Length; first++)
                {
                    if (circle[first] != 0) continue;
                    circle[first] = first + 1;
                    _open.Push(first);
                    while (_open.TryPop(out int spot))
                        for (int edge = into[spot]; edge >= 0; edge = _more[edge])
                            if (circle[edge / 2] == 0)
                            {
                                circle[edge / 2] = first + 1;
                                _open.Push(edge / 2);
                            }
                }
                return circle;
            }

            private int[] Circle => _shape?.Circle ?? (_circle ??= Circles());

            private bool[] Before(int line)
            {
                var (into, leads) = (Into(), new bool[_spots.Length]);
                for (int spot = _at[line]; spot >= 0; spot = _spots[spot].Twin)
                {
                    leads[spot] = true;
                    _open.Push(spot);
                }
                while (_open.TryPop(out int spot))
                    for (int edge = into[spot]; edge >= 0; edge = _more[edge])
                        if (!leads[edge / 2])
                        {
                            leads[edge / 2] = true;
                            _open.Push(edge / 2);
                        }
                return leads;
            }

            private List<int> Sides(int spot)
            {
                var sides = new List<int>();
                for (; spot > 0; spot = _above[spot])
                    if (IsSide(spot)) sides.Add(spot);
                sides.Reverse();
                return sides;
            }

            private bool IsSide(int spot) => _spots[spot].Asked is >= 0 and var asked && _spots[asked].Asks != null;

            private Spot Asker(int side) => _spots[_spots[side].Asked];

            private int Opposite(int side) => Asker(side) is var asked && asked.Next == side ? asked.Other : asked.Next;

            private Question Asked(int side) => Asker(side).Asks!;

            private Question Asks(int side)
            {
                var asked = Asker(side);
                foreach (var own in asked.Asks!.About)
                    if (_own.Changed(own, asked.Line)) return _flow.Changed(asked.Line, own);
                return asked.Asks;
            }

            private bool Around(int side, int line)
            {
                var asked = Asker(side);
                int otherwise = _flow.Otherwise(asked.Line);
                return asked.Next == side ? asked.Line < line && line < otherwise : otherwise <= line && line < _flow.Close(asked.Line);
            }

            private bool RollsAgain(int side)
            {
                if (Asked(side).Roll is not { } roll || !_own.RolledHere(roll)) return false;
                int[] seen = Unseen();
                int first = roll.At.Line, last = first;
                Push(Opposite(side));
                while (_open.TryPop(out int spot))
                {
                    if (seen[spot] == _walk || _spots[spot].Line == roll.At.Line) continue;
                    seen[spot] = _walk;
                    if (_spots[spot] is { Next: < 0, Other: < 0 })
                    {
                        _open.Clear();
                        return false;
                    }
                    if (_spots[spot].Line is >= 0 and var line) (first, last) = (Math.Min(first, BackTo(line)), Math.Max(last, line));
                    Open(_spots[spot]);
                }
                return Array.TrueForAll(_list[first..(last + 1)], c => c.Code == Cmd.Variable || CommandWrites.Still(c.Code) || CommandEdit.Continues(c.Code));
            }

            private int BackTo(int line) => _list[line].Code switch
            {
                Cmd.JumpToLabel => _flow.Labels.GetValueOrDefault(_list[line].Arg(0), line),
                Cmd.EndLoop => _flow.LoopStarts.GetValueOrDefault(line, line),
                _ => line,
            };

            private void Take(Terms terms, int side, bool around, bool again)
            {
                var asks = Asks(side);
                if (asks.Open is { } open) terms.Open.Add(open);
                if (asks.Roll != null) terms.Rolls.Add(Rolled(side) with { Again = again });
                else if (Asker(side).Next != side && asks.Needs.Length > 1) terms.Unless.Add(asks.Needs);
                else
                    foreach (var need in Answer(side, asks)) terms.Needs.Add((need, around));
            }

            private Draw Rolled(int side) => Asked(side).Roll! is var roll && Asker(side).Next == side ? roll : roll with { Op = (byte)Need.Opposite(roll.Op) };

            private Need[] Answer(int side, Question asks) => Asker(side).Next == side ? asks.Needs : asks.Denied;

            private void Shut(Terms terms, int asked, int side, bool[] leads, int line)
            {
                if (Asked(side).Roll != null || OnTheWay(asked, side) is not { } sides || Slips(asked, sides, leads, line)) return;
                List<List<Need>> pages = [[]];
                foreach (int[] same in sides)
                {
                    var asks = Asks(same[0]);
                    if (asks.Open is { } open) terms.Open.Add(open);
                    if (Asker(same[0]).Next == same[0]) foreach (var page in pages) page.AddRange(asks.Needs);
                    else if (asks.Needs is [var only]) foreach (var page in pages) page.Add(only.Not());
                    else if (pages.Count > 1) foreach (var page in pages) page.Add(Need.Unknown);
                    else pages = [.. asks.Needs.Select(need => (List<Need>)[.. pages[0], need.Not()])];
                }
                foreach (var page in pages) terms.Unless.Add([.. page]);
            }

            private List<int[]>? OnTheWay(int asked, int side)
            {
                var sides = new List<int[]>();
                foreach (int other in Sides(asked)) sides.Add([other]);
                var kept = new List<int[]>(sides.Count + 1);
                foreach (int[] same in WithPlain(sides, _spots[asked].Line))
                {
                    if (_taken![same[0]] == _asked || !Stay(same, _spots[asked].Line)) continue;
                    if (Asked(same[0]).Roll != null) return null;
                    kept.Add(same);
                }
                kept.Add([side]);
                return kept;
            }

            private bool Stay(int[] sides, int line)
            {
                int[] circle = Circle;
                foreach (int side in sides)
                    if (circle[Opposite(side)] == circle[_spots[side].Asked] && !Around(side, line)) return false;
                return true;
            }

            private bool Against(List<Need> held, int spot)
            {
                if (held.Count > 0 && IsSide(spot))
                    foreach (var need in Answer(spot, Asks(spot)))
                        if (need.Checkable && Need.Implied(CollectionsMarshal.AsSpan(held), need.Not())) return true;
                return false;
            }

            private bool Slips(int past, List<int[]> sides, bool[] leads, int line)
            {
                int from = past;
                for (int spot = _at[line]; spot >= 0; spot = _spots[spot].Twin) from = Shared(from, spot);
                var (held, seen) = (new List<Need>(), Unseen());
                seen[past] = _walk;
                foreach (int[] same in sides)
                {
                    foreach (int side in same) seen[Opposite(side)] = _walk;
                    foreach (var need in Answer(same[0], Asks(same[0])))
                        if (need.Checkable) held.Add(need);
                }
                _open.Push(from);
                while (_open.TryPop(out int spot))
                {
                    if (!leads[spot] || seen[spot] == _walk || Against(held, spot)) continue;
                    if (_spots[spot].Line == line)
                    {
                        _open.Clear();
                        return true;
                    }
                    seen[spot] = _walk;
                    Open(_spots[spot]);
                }
                return false;
            }
        }
    }
}
