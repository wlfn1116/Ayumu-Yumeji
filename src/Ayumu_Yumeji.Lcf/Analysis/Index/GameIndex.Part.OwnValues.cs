namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed partial class Part
    {
        private readonly record struct Own(bool IsSwitch, int Id)
        {
            public static readonly Own Any = new(false, int.MinValue);
        }

        private sealed record Question(Need[] Needs, Draw? Roll = null, Own? Open = null, bool Made = false, EventCommand? By = null)
        {
            private Need[]? _denied;
            private Own[]? _about;

            public Need[] Denied => _denied ??= Needs is [var only] ? [only.Not()] : [];

            public Own[] About => _about ??= By == null ? [] : OwnValues.ReadBy(By);

            public bool Same(Question other) => (Roll, Open, Made) == (other.Roll, other.Open, other.Made) && Needs.AsSpan().SequenceEqual(other.Needs);
        }

        private enum Source : byte { Game, Number, Roll, Player, Unsure, Own }

        private readonly record struct Value(Source From, int Id, long By = 0, Draw? Roll = null, bool Read = false)
        {
            public static Value Of(long number) => new(Source.Number, 0, number);

            public Value Or(Value other, int id) => other with { Read = Read } == this ? this with { Read = Read || other.Read } : new Value(Source.Unsure, id);
        }

        private sealed class OwnValues
        {
            private readonly Ways _ways;
            private readonly Scene _scene;
            private readonly Own[] _followed;
            private readonly bool _alone;
            private readonly List<Value[]> _sets;
            private Dictionary<Value[], int>? _known;

            public int Last { get; }

            public int Most => _scene.Limits.OwnValues;

            public bool Any => _followed.Length > 0;

            public OwnValues(Ways ways, Own[] followed, bool alone, int last)
            {
                (_ways, _scene, _followed, _alone, Last) = (ways, ways.Scene, followed, alone, last);
                _sets = [Array.ConvertAll(followed, own => ways.Start(own, alone))];
            }

            public OwnValues(Ways ways, OwnValues like) => (_ways, _scene, _followed, _alone, _sets, Last) = (ways, ways.Scene, like._followed, like._alone, like._sets, like.Last);

            public Value Of(Own own, int values) => _sets[values][Array.IndexOf(_followed, own)];

            private int Known(Value[] values)
            {
                _known ??= new(SameValues.Instance) { [_sets[0]] = 0 };
                if (_known.TryGetValue(values, out int known)) return known;
                _sets.Add(values);
                return _known[values] = _sets.Count - 1;
            }

            public bool Follows(EventCommand c, int line)
            {
                foreach (var own in _followed)
                    if (_scene.Writes(c, line, own) || MayChange(c, line, own)) return true;
                return false;
            }

            public bool Erases(EventCommand c) => _scene.Erases(c);

            public bool Carries(EventCommand c) => _scene.Carries(c);

            public Paths Plain(int[] stations) => _scene.Walk(_ways, [], alone: true, stations);

            public bool RolledHere(Draw roll) => roll.At == _scene.Place with { Line = roll.At.Line };

            private bool MayChange(EventCommand c, int line, Own own) => Scene.Reaches(c, own) || !_alone && _scene.MayChange(c, line, own);

            public int Together(int a, int b)
            {
                Value[] both = [.. _sets[a]];
                for (int i = 0; i < both.Length; i++) both[i] = both[i].Or(_sets[b][i], _followed[i].Id);
                return Known(both);
            }

            public int After(EventCommand c, int line, int values)
            {
                var was = _sets[values];
                Value[]? now = null;
                for (int i = 0; i < was.Length; i++)
                    if (After(c, line, _followed[i], was[i], was) is var value && value != was[i]) (now ??= [.. was])[i] = value;
                return Read(c, now == null ? values : Known(now));
            }

            private Value After(EventCommand c, int line, Own own, Value held, Value[] was)
            {
                var unsure = new Value(Source.Unsure, own.Id);
                if (!_scene.Writes(c, line, own)) return held.From is Source.Number or Source.Roll or Source.Game && held != new Value(Source.Game, own.Id) && MayChange(c, line, own) ? unsure : held;
                switch (c.Code)
                {
                    case Cmd.Switch when c.Arg(3) is 0 or 1: return Value.Of(1 - c.Arg(3));
                    case Cmd.Switch: return held.From is Source.Number or Source.Game ? held with { By = 1 - held.By } : held;
                    case Cmd.Variable when Covers(c, own.Id): return Calculated((byte)c.Arg(3), own.Id, held, Operand(c, line, own.Id, was));
                    case Cmd.KeyInput or Cmd.InputNumber or Cmd.KeyInputEx or Cmd.GetMousePosition: return new Value(Source.Player, own.Id);
                    case Cmd.MemorizeLocation: return own.Id != c.Arg(0) ? new Value(Source.Player, own.Id) : _scene.Here(line) is { } map ? Value.Of(map) : unsure;
                    default: return unsure;
                }
            }

            private Value Operand(EventCommand c, int line, int id, Value[] was) => Assignment.OperandOf(c) switch
            {
                0 => Value.Of(c.Arg(5)),
                1 => Array.IndexOf(_followed, new Own(false, c.Arg(5))) is >= 0 and var at ? was[at] : new Value(Changed(new Own(false, c.Arg(5)), line) ? Source.Own : Source.Game, c.Arg(5)),
                Assignment.Rolled => Rolled(new Draw(_scene.Place with { Line = line }, id, Math.Min(c.Arg(5), c.Arg(6)), Math.Max(c.Arg(5), c.Arg(6)))),
                Assignment.Here when _scene.Here(line) is { } map => Value.Of(map),
                _ when c.Arg(4) == 6 && c.Arg(6) != 0 && c.Arg(5) == MapEvent.Player && Mode(c, 7, 0) == 0 => new Value(Source.Player, id),
                _ => new Value(Source.Unsure, id),
            };

            private static Value Rolled(Draw roll) => roll.Low == roll.High ? Value.Of(roll.Low) : new Value(Source.Roll, roll.Variable, 0, roll);

            private Value Calculated(byte op, int id, Value held, Value by)
            {
                if (op == 0 || by.From == Source.Own) return by;
                if (held.From == Source.Own) return held;
                bool plain = by.From == Source.Number;
                if (plain && held.From == Source.Number) return _scene.Arithmetic(op, held.By, by.By) is { } result ? Value.Of(result) : new Value(Source.Unsure, id);
                if (plain && op is 1 or 2 && held.From is Source.Game or Source.Roll) return held with { By = held.By + (op == 1 ? by.By : -by.By) };
                if (held.From == Source.Player || by.From == Source.Player) return new Value(Source.Player, id);
                return new Value(Source.Unsure, plain && held.From is Source.Game or Source.Unsure ? held.Id : id);
            }

            private static Own? Compared(EventCommand c) => c.Arg(0) == 0 || c.Arg(0) == 1 && c.Arg(2) == 0 ? new Own(c.Arg(0) == 0, c.Arg(1)) : null;

            public bool Asks(EventCommand c) => Compared(c) is { } own && Array.IndexOf(_followed, own) >= 0;

            public bool Marks(EventCommand c) => !_alone && Reads(c, _followed);

            private int Read(EventCommand c, int values)
            {
                if (_alone) return values;
                foreach (var own in Reads(c))
                    if (Array.IndexOf(_followed, own) is >= 0 and var at && _sets[values][at] is { From: Source.Game } held)
                    {
                        Value[] now = [.. _sets[values]];
                        now[at] = held with { Read = true };
                        values = Known(now);
                    }
                return values;
            }

            private static Own[] Reads(EventCommand c) => c.Code == Cmd.Branch ? ReadBy(c) : c.Code == Cmd.Variable && Assignment.OperandOf(c) == 1 ? [new Own(false, c.Arg(5))] : [];

            public static bool Reads(EventCommand c, Own[] followed) => Array.Exists(Reads(c), own => Array.IndexOf(followed, own) >= 0);

            public Own? Moved(Own[] about, int values)
            {
                foreach (var own in about)
                    if (Array.IndexOf(_followed, own) >= 0 && Of(own, values) with { Read = false } != new Value(Source.Game, own.Id)) return own;
                return null;
            }

            public Own? Unfollowed(Need need) =>
                need.Kind is NeedKind.Switch or NeedKind.Variable && new Own(need.Kind == NeedKind.Switch, need.Id) is var own && Array.IndexOf(_followed, own) < 0 ? own : null;

            public bool Lasts(Need need) => need.Kind is NeedKind.Switch or NeedKind.Variable && (_alone || Unfollowed(need) == null);

            public bool Given(Need need) => _ways.Grants(need);

            public bool Changed(Own own, int line) => _ways.Changed(own, line);

            public static Question? Asked(EventCommand c) => Need.Of(c) is { Length: > 0 } needs ? new Question(needs, By: c) : null;

            public static Own[] ReadBy(EventCommand branch)
            {
                if (Compared(branch) is { } own) return [own];
                var owns = Need.Of(branch).SelectMany(need => need.Reads()).Where(read => read.Kind is NeedKind.Switch or NeedKind.Variable).Select(read => new Own(read.Kind == NeedKind.Switch, read.Id));
                return [.. Points(branch) ? owns.Append(Own.Any) : owns];
            }

            private static bool Points(EventCommand branch) => branch.Arg(0) switch
            {
                1 => branch.Arg(2) == 2,
                13 or 14 => true,
                _ => Array.Exists(CommandExpressions.Of(branch), uses => uses.ByNumber.Any(kind => kind is ExpressionKind.Switch or ExpressionKind.Variable)),
            };

            public static Question AboutChanged(EventCommand branch, Own own) =>
                new([own == Own.Any ? Need.Unknown : Need.Changed(own.IsSwitch, own.Id)], null, Compared(branch) != null ? own : null, Made: true);

            public bool? Ask(EventCommand c, int values, out Question? asks)
            {
                asks = null;
                bool sw = c.Arg(0) == 0;
                var held = Of(new Own(sw, c.Arg(1)), values);
                byte op = sw ? (byte)0 : (byte)Math.Clamp(c.Arg(4), 0, 5);
                long to = (sw ? c.Arg(2) == 0 ? 1 : 0 : c.Arg(3)) - held.By;
                switch (held.From)
                {
                    case Source.Player: return null;
                    case Source.Number: return Need.Compare(0, op, to);
                    case Source.Roll:
                        var roll = held.Roll! with { Op = op, Value = to };
                        long hits = Hits([roll]);
                        if (hits == 0 || hits == (long)roll.High - roll.Low + 1) return hits > 0;
                        asks = new Question([], roll);
                        return null;
                    case Source.Game when sw: asks = new Question([new Need(NeedKind.Switch, held.Id, 0, held.By == 0 ? (int)to : 1 - (int)(to + held.By))]); return null;
                    case Source.Game when to is >= int.MinValue and <= int.MaxValue: asks = new Question([new Need(NeedKind.Variable, held.Id, op, (int)to)]); return null;
                }
                asks = new Question([Need.Changed(sw, held.Id)], null, held.From == Source.Own ? new Own(sw, held.Id) : null, Made: true);
                return null;
            }

            private sealed class SameValues : IEqualityComparer<Value[]>
            {
                public static readonly SameValues Instance = new();

                public bool Equals(Value[]? a, Value[]? b) => a.AsSpan().SequenceEqual(b);

                public int GetHashCode(Value[] values)
                {
                    var hash = new HashCode();
                    foreach (var value in values) hash.Add(value);
                    return hash.ToHashCode();
                }
            }
        }
    }
}
