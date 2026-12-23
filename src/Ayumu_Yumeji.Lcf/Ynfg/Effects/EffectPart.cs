namespace Ayumu_Yumeji.Lcf;

public sealed class EffectPart
{
    private const int Toggling = 2;

    private enum Slot { None, Wait, Shared, Switch, Look, Face, Speed, Sound, Animation, Call }

    private readonly EffectSystem _system;
    private readonly Database _db;
    private readonly EventCommand[] _list;
    private readonly CommandPart? _part;
    private readonly (int CommonEvent, int Line, EventCommand Command)[] _played = [];

    internal EffectPart(EffectSystem system, int commonEvent, Func<EventCommand[], CommandPart?> find, CommandRun run)
    {
        (_system, _db, CommonEvent, _list) = (system, system.Database, commonEvent, system.Database.Commands(commonEvent));
        _part = find(_list);
        if (_part is not { } part) return;
        int before = run.Played.Count;
        run.Play(commonEvent, _list, part);
        _played = [.. run.Played.Skip(before)];
    }

    public int CommonEvent { get; }

    internal ReadOnlySpan<EventCommand> Commands => _part is { } part ? part.In(_list) : [];

    private Slot SlotOf(EventCommand c) => c.Code switch
    {
        Cmd.Wait => Slot.Wait,
        Cmd.CallEvent when c.Arg(0) == 0 => _system.Shared.Contains(c.Arg(1)) ? Slot.Shared : Slot.Call,
        Cmd.Switch when c.Arg(0) == 0 && c.Arg(3) == Toggling => Slot.Switch,
        Cmd.HeroSprite => Slot.Look,
        Cmd.HeroFace => Slot.Face,
        Cmd.MoveEvent when WalkingSpeed.IsAll(c) => Slot.Speed,
        Cmd.PlaySound => Slot.Sound,
        Cmd.BattleAnimation => Slot.Animation,
        _ => Slot.None,
    };

    private int Line(Slot slot)
    {
        foreach (var (commonEvent, line, command) in _played)
            if (commonEvent == CommonEvent && SlotOf(command) == slot) return line;
        return -1;
    }

    private EventCommand? Held(Slot slot) => Line(slot) is >= 0 and var line ? _list[line] : null;

    private void Put(Slot slot, bool wanted, Action<CommandWriter> write)
    {
        int line = Line(slot), from = line, upTo = line + 1;
        if (_part is not { } part || !wanted && line < 0) return;
        var to = new CommandWriter(_db);
        if (wanted) write(to);
        if (line < 0)
        {
            from = part.From;
            for (int i = part.From; i < part.To; i = CommandEdit.End(_list, i))
                if (SlotOf(_list[i]) is > Slot.None and var other && other < slot) from = CommandEdit.End(_list, i);
            upTo = from;
        }
        int depth = line < 0 ? part.Depth : _list[line].Indent;
        _db.SetCommands(CommonEvent, [.. _list[..from], .. to.Lines.Select(c => c.Moved(depth)), .. _list[upTo..]]);
    }

    public Sound Sound
    {
        get => Held(Slot.Sound) is { } c ? Sound.Of(c, _db.Encoding) : Sound.None;
        set => Put(Slot.Sound, value.Plays, to => to.Play(value));
    }

    public int Animation
    {
        get => Held(Slot.Animation)?.Arg(0) ?? 0;
        set => Put(Slot.Animation, value > 0, to => to.Animate(value, wait: Held(Slot.Animation)?.Arg(2) != 0));
    }

    public int Runs
    {
        get => Held(Slot.Call)?.Arg(1) ?? 0;
        set => Put(Slot.Call, value > 0, to => to.Call(value));
    }

    public int Speed
    {
        get => ChangedSpeed(_played);
        set => Put(Slot.Speed, value > 0 || ChangedSpeed(_played.Where(played => played.CommonEvent != CommonEvent)) > 0,
                   to => to.Walk(value > 0 ? value : _system.NormalSpeed));
    }

    private int ChangedSpeed(IEnumerable<(int, int, EventCommand Command)> played) =>
        WalkingSpeed.After(played.Select(line => line.Command), _system.NormalSpeed) is var speed && speed != _system.NormalSpeed ? speed : 0;

    internal void AddLook(string graphic, int place) => Put(Slot.Look, wanted: true, to => to.Look(graphic, place));

    internal void AddFace(string name, int place) => Put(Slot.Face, wanted: true, to => to.Face(name, place));

    public int Toggles
    {
        get => Held(Slot.Switch)?.Arg(1) ?? 0;
        set => Put(Slot.Switch, value > 0, to => to.Toggle(value));
    }

    public int Every
    {
        get => Held(Slot.Wait)?.Arg(0) ?? 0;
        set => Put(Slot.Wait, value > 0, to => to.Wait(value));
    }
}
