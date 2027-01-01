namespace Ayumu_Yumeji.Lcf;

internal sealed class CommandRun(Database db, Effect effect) : IPageState
{
    private readonly PageOverlay _start = PageOverlay.From(db.NewGame, [(NeedKind.Switch, effect.Switch, 1), .. effect.Items.Select(id => (NeedKind.Item, id, 1))]);
    private readonly List<EventCommand> _changes = [];
    private readonly HashSet<int> _running = [];

    public List<(int CommonEvent, int Line, EventCommand Command)> Played { get; } = [];

    public static CommandRun Equipping(Database db, Effect effect)
    {
        var run = new CommandRun(db, effect);
        var list = db.Commands(effect.CommonEvent);
        run.Play(effect.CommonEvent, list, EffectParts.Of(list)?.Equipping ?? CommandPart.Whole(list));
        return run;
    }

    public void Play(int commonEvent, EventCommand[] list, CommandPart part)
    {
        var jumps = new HashSet<int>();
        for (int i = part.From, next; i >= part.From && i < part.To; i = next)
        {
            var c = list[i];
            next = CommandEdit.End(list, i);
            Played.Add((commonEvent, i, c));
            switch (c.Code)
            {
                case Cmd.Switch or Cmd.Variable:
                    _changes.Add(c);
                    break;
                case Cmd.CallEvent when c.Arg(0) == 0 && db.CommonEvents.TryGetValue(c.Arg(1), out var called) && _running.Add(called.Id):
                    Play(called.Id, called.Commands, CommandPart.Whole(called.Commands));
                    _running.Remove(called.Id);
                    break;
                case Cmd.Branch:
                    var (then, otherwise) = CommandPart.Of(list, i);
                    bool holds = Array.TrueForAll(Need.Of(c), need => need.Status(this) == true);
                    next = (holds ? then : otherwise)?.From ?? next;
                    break;
                case Cmd.JumpToLabel when jumps.Add(i) && Array.FindIndex(list, at => at.Code == Cmd.Label && at.Arg(0) == c.Arg(0)) is >= 0 and var label:
                    next = label;
                    break;
                case Cmd.Loop:
                    next = i + 1;
                    break;
                case Cmd.BreakLoop when Array.FindIndex(list, i, at => at.Code == Cmd.EndLoop) is >= 0 and var ends:
                    next = ends + 1;
                    break;
                case Cmd.EndEvent:
                    return;
            }
        }
    }

    public EffectLook? Last(Func<int, EventCommand, bool> which) =>
        Played.FindLast(line => which(line.CommonEvent, line.Command)) is { Command: { } c } line ? EffectLook.At(db, line.CommonEvent, line.Line, c) : null;

    public EffectLook? Face(int commonEvent) =>
        Last((_, c) => c.Code == Cmd.HeroFace) is var last && last == Last((_, c) => EffectLook.Changes(db, c, Cmd.HeroFace)) ? last : Last((id, c) => id == commonEvent && c.Code == Cmd.HeroFace);

    public bool Equips(KnownEffect known) =>
        known.Parts.Equipped.Exactly is var (variable, value) ? Variable(variable) == value : Switch(known.Parts.Equipped.OnSwitch);

    public bool Switch(int id)
    {
        for (int i = _changes.Count - 1; i >= 0; i--)
            if (EffectParts.Switches(_changes[i], id, on: true)) return true;
            else if (EffectParts.Switches(_changes[i], id, on: false)) return false;
        return _start.Switch(id);
    }

    public int Variable(int id)
    {
        for (int i = _changes.Count - 1; i >= 0; i--)
            if (_changes[i].SetsVariableToNumber && _changes[i].Arg(1) == id) return _changes[i].Arg(5);
        return _start.Variable(id);
    }

    public bool Held(int item) => _start.Held(item);
    public bool Carries(int item) => _start.Carries(item);
    public IReadOnlyList<int> Party => _start.Party;
    public int TimerSeconds(int timer) => _start.TimerSeconds(timer);
}
