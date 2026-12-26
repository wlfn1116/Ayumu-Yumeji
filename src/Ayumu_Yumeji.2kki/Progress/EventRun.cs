using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

internal sealed class CountLimitException() : Exception("The count did not finish.");

internal sealed class EventRun(GameCode code, RunState state)
{
    public const int Least = -999999, Most = 999999;
    private const int StepLimit = 30_000_000, DeepestCall = 64;

    public static readonly int[] Unexpected = [Cmd.ShowChoice, Cmd.InputNumber, Cmd.Timer, Cmd.Teleport, Cmd.KeyInput, Cmd.GameOver, Cmd.ReturnToTitle];

    public HashSet<int> Reached { get; } = [];
    public Action<EventCommand, int, int>? Added { get; init; }

    private long _steps;
    private readonly Random _random = new(1);

    public void Common(int id)
    {
        if (code.Db.CommonEvents.TryGetValue(id, out var ce)) Run(ce.Commands);
    }

    public void Run(EventCommand[] commands) => Run(commands, 0, 0);

    private int Operand(int kind, int a, int b) => kind switch
    {
        0 => a,
        1 => state.Variable(a),
        2 => state.Variable(state.Variable(a)),
        3 => (int)_random.NextInt64(Math.Min(a, b), Math.Max(a, b) + 1L),
        4 => b == 0 ? state.Item(a) : 0,
        5 => b == 0 ? state.Hero(a).Level : b == 2 ? state.Hero(a).Hp : 0,
        7 => a == 0 ? state.Gold : a == 2 ? state.Party.Count : 0,
        _ => 0,
    };

    public static bool Compare(int left, int op, int right) => op switch
    {
        0 => left == right,
        1 => left >= right,
        2 => left <= right,
        3 => left > right,
        4 => left < right,
        _ => left != right,
    };

    public bool Holds(EventCommand c)
    {
        switch (c.Arg(0))
        {
            case 0: return state.Switch(c.Arg(1)) == (c.Arg(2) == 0);
            case 1: return Compare(state.Variable(c.Arg(1)), c.Arg(4), c.Arg(2) == 0 ? c.Arg(3) : state.Variable(c.Arg(3)));
            case 3: return c.Arg(2) == 0 ? state.Gold >= c.Arg(1) : state.Gold <= c.Arg(1);
            case 4: return state.Item(c.Arg(1)) > 0 == (c.Arg(2) == 0);
            case 5:
                var hero = state.Hero(c.Arg(1));
                return c.Arg(2) switch
                {
                    0 => state.Party.Contains(c.Arg(1)),
                    1 => hero.Name == code.Text(c),
                    2 => hero.Level >= c.Arg(3),
                    3 => hero.Hp >= c.Arg(3),
                    4 => hero.Skills.Contains(c.Arg(3)),
                    _ => false,
                };
            default: return false;
        }
    }

    private IEnumerable<int> Targets(EventCommand c, int most)
    {
        var (first, last) = (Math.Max(1, c.Arg(1)), Math.Clamp(c.Arg(2), 0, most));
        return c.Arg(0) switch
        {
            0 => [c.Arg(1)],
            1 => Enumerable.Range(first, Math.Max(0, last - first + 1)),
            _ => [state.Variable(c.Arg(1))],
        };
    }

    private IEnumerable<int> Actors(EventCommand c) => c.Arg(0) switch
    {
        0 => state.Party.ToArray(),
        1 => [c.Arg(1)],
        _ => [state.Variable(c.Arg(1))],
    };

    private int Value(EventCommand c, int kind, int value) => c.Arg(kind) == 0 ? c.Arg(value) : state.Variable(c.Arg(value));

    private static int Skip(EventCommand[] cmds, int line, int code, int other)
    {
        int at = line + 1;
        while (at < cmds.Length && !(cmds[at].Indent <= cmds[line].Indent && (cmds[at].Code == code || cmds[at].Code == other))) at++;
        return at;
    }

    private static int LoopOf(EventCommand[] cmds, int end)
    {
        int at = end;
        while (at >= 0 && !(cmds[at].Indent == cmds[end].Indent && cmds[at].Code == Cmd.Loop)) at--;
        return at;
    }

    private static int LabelOf(EventCommand[] cmds, int jump)
    {
        int number = cmds[jump].Arg(0), at = Array.FindIndex(cmds, x => x.Code == Cmd.Label && x.Args.Length > 0 && x.Arg(0) == number);
        return at >= 0 ? at : jump;
    }

    private int? Jump(EventCommand[] cmds, int line) => cmds[line].Code switch
    {
        Cmd.Branch => Holds(cmds[line]) ? line + 1 : Skip(cmds, line, Cmd.Else, Cmd.EndBranch) + 1,
        Cmd.Else or Cmd.ChoiceCase => Skip(cmds, line, Cmd.EndBranch, Cmd.ChoiceEnd),
        Cmd.EndLoop => LoopOf(cmds, line) + 1,
        Cmd.BreakLoop => CommandRules.BreakTarget(cmds, line, maniac: false) is >= 0 and var end ? end + 1 : cmds.Length,
        Cmd.JumpToLabel => LabelOf(cmds, line) + 1,
        _ => null,
    };

    private void Run(EventCommand[] cmds, int thisEvent, int depth)
    {
        if (depth > DeepestCall) throw new CountLimitException();
        int line = 0;
        while (line < cmds.Length)
        {
            if (++_steps > StepLimit) throw new CountLimitException();
            if (cmds[line].Code == Cmd.EndEvent) return;
            if (Jump(cmds, line) is { } to)
            {
                line = to;
                continue;
            }
            Do(cmds[line], thisEvent, depth);
            line++;
        }
    }

    private void Do(EventCommand c, int thisEvent, int depth)
    {
        switch (c.Code)
        {
            case Cmd.CallEvent:
                Call(c, thisEvent, depth);
                break;
            case Cmd.Switch:
                foreach (int id in Targets(c, state.Switches.Length - 1))
                    state.SetSwitch(id, c.Arg(3) == 2 ? !state.Switch(id) : c.Arg(3) == 0);
                break;
            case Cmd.Variable:
                SetVariables(c);
                break;
            case Cmd.HeroName:
                state.SetName(c.Arg(0), code.Text(c));
                break;
            case Cmd.Skills:
                int skill = Value(c, 3, 4);
                foreach (int actor in Actors(c)) state.SetSkill(actor, skill, c.Arg(2) == 0);
                break;
            case Cmd.Level:
                int levels = c.Arg(2) == 0 ? Value(c, 3, 4) : -Value(c, 3, 4), top = code.Db.Is2003 ? 99 : 50;
                foreach (int actor in Actors(c)) state.SetLevel(actor, Math.Clamp(state.Hero(actor).Level + levels, 1, top));
                break;
            case Cmd.Item:
                int item = Value(c, 1, 2), count = Value(c, 3, 4);
                state.SetItem(item, state.Item(item) + (c.Arg(0) == 0 ? count : -count));
                break;
            case Cmd.MemorizeLocation:
                state.SetVariable(c.Arg(0), state.Map);
                state.SetVariable(c.Arg(1), 0);
                state.SetVariable(c.Arg(2), 0);
                break;
            case Cmd.SetVehicleLocation when c.Arg(0) == -1:
                state.SetMap(Value(c, 1, 2));
                break;
            default:
                if (Array.IndexOf(Unexpected, c.Code) >= 0) Reached.Add(c.Code);
                break;
        }
    }

    private void Call(EventCommand c, int thisEvent, int depth)
    {
        if (c.Arg(0) == 0)
        {
            if (code.Db.CommonEvents.TryGetValue(c.Arg(1), out var common)) Run(common.Commands, 0, depth + 1);
            return;
        }
        if (c.Arg(0) is not (1 or 2)) return;
        var (ev, number) = c.Arg(0) == 1 ? (c.Arg(1), c.Arg(2)) : (state.Variable(c.Arg(1)), state.Variable(c.Arg(2)));
        int id = ev == MapEvent.This ? thisEvent : ev;
        if (code.Map(state.Map) is { } map && map.Events.TryGetValue(id, out var called) && called.Page(number) is { } page)
            Run(page.Commands, id, depth + 1);
    }

    private void SetVariables(EventCommand c)
    {
        foreach (int id in Targets(c, state.Variables.Length - 1))
        {
            int value = Operand(c.Arg(4), c.Arg(5), c.Arg(6));
            long was = state.Variable(id);
            state.SetVariable(id, c.Arg(3) switch
            {
                0 => value,
                1 => was + value,
                2 => was - value,
                3 => was * value,
                4 => value != 0 ? was / value : was,
                5 => value != 0 ? was % value : 0,
                _ => was,
            });
            if (c.Arg(3) == 1) Added?.Invoke(c, id, value);
        }
    }
}
