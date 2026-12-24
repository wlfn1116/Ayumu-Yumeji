namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectPart
{
    private enum Slot { None, Wait, Shared, Ability, Switch, Look, Face, Speed, Weather, Sound, Animation, Flash, Call, Teleport }

    private readonly EffectSystem _system;
    private readonly Database _db;
    private readonly EventCommand[] _list;
    private readonly CommandPart? _part;
    private readonly EffectPart? _reversed;
    private readonly (int CommonEvent, int Line, EventCommand Command)[] _played = [];

    internal EffectPart(EffectSystem system, int commonEvent, Func<EventCommand[], CommandPart?> find, CommandRun run, int before, EffectPart? reversed = null)
    {
        (_system, _db, CommonEvent, _list, _reversed) = (system, system.Database, commonEvent, system.Database.Commands(commonEvent), reversed);
        _part = find(_list);
        if (_part is not { } part) return;
        run.Play(commonEvent, _list, part);
        _played = [.. run.Played.Skip(before)];
    }

    public int CommonEvent { get; }

    internal ReadOnlySpan<EventCommand> Commands => _part is { } part ? part.In(_list) : [];

    private Slot SlotOf(EventCommand c) => c.Code switch
    {
        Cmd.Wait => Slot.Wait,
        Cmd.CallEvent when c.Calls(_system.Walking) => Slot.Speed,
        Cmd.CallEvent when c.Arg(0) == 0 => _system.Shared.Contains(c.Arg(1)) ? Slot.Shared : Slot.Call,
        Cmd.Switch when _system.Abilities.Of(c) != Ability.None => Slot.Ability,
        Cmd.Switch when c.Arg(0) == 0 && c.Toggles => Slot.Switch,
        Cmd.HeroSprite => Slot.Look,
        Cmd.HeroFace => Slot.Face,
        Cmd.MoveEvent when WalkingSpeed.IsAll(c) => Slot.Speed,
        Cmd.Weather => Slot.Weather,
        Cmd.PlaySound => Slot.Sound,
        Cmd.BattleAnimation => Slot.Animation,
        Cmd.FlashSprite when c.Arg(0) == MapEvent.Player => Slot.Flash,
        Cmd.Teleport => Slot.Teleport,
        _ => Slot.None,
    };

    private int Line(Slot slot)
    {
        foreach (var (commonEvent, line, command) in _played)
            if (commonEvent == CommonEvent && SlotOf(command) == slot) return line;
        return -1;
    }

    private EventCommand? Held(Slot slot) => Line(slot) is >= 0 and var line ? _list[line] : null;

    private void Put(Slot slot, Func<EffectPart, bool> wanted, Action<CommandWriter> write)
    {
        _reversed?.Put(slot, wanted, write);
        int line = Line(slot), from = line, upTo = line + 1;
        if (_part is not { } part || !wanted(this) && line < 0) return;
        var to = new CommandWriter(_db);
        if (wanted(this)) write(to);
        if (line < 0)
        {
            from = part.From;
            for (int i = part.From; i < Ending(part) && _list[i].Code != Cmd.Teleport; i = CommandEdit.End(_list, i))
                if (SlotOf(_list[i]) is > Slot.None and var other && other < slot) from = CommandEdit.End(_list, i);
            upTo = from;
        }
        int depth = line < 0 ? part.Depth : _list[line].Indent;
        _db.SetCommands(CommonEvent, [.. _list[..from], .. to.Lines.Select(c => c.Moved(depth)), .. _list[upTo..]]);
    }

    public Sound Sound
    {
        get => Held(Slot.Sound) is { } c ? Sound.Of(c, _db.Encoding) : Sound.None;
        set => Put(Slot.Sound, _ => value.Plays, to => to.Play(value));
    }

    public int Animation
    {
        get => Held(Slot.Animation)?.Arg(0) ?? 0;
        set => Put(Slot.Animation, _ => value > 0, to => to.Animate(value, wait: Held(Slot.Animation)?.Arg(2) != 0));
    }

    public bool Flashes
    {
        get => Held(Slot.Flash) != null;
        set => Put(Slot.Flash, _ => value, to => to.Flash());
    }

    public int Runs
    {
        get => Held(Slot.Call)?.Arg(1) ?? 0;
        set => Put(Slot.Call, _ => value > 0, to => to.Call(value));
    }

    public int Speed
    {
        get => ChangedSpeed(_played);
        set => Put(Slot.Speed, part => value > 0 || part.ChangedSpeed(part._played.Where(played => played.CommonEvent != part.CommonEvent)) > 0,
                   value > 0 ? to => to.Walk(value) : _system.WalkNormally);
    }

    private int ChangedSpeed(IEnumerable<(int, int, EventCommand Command)> played) =>
        WalkingSpeed.After(played.Select(line => line.Command), _system.NormalSpeed) is var speed && speed != _system.NormalSpeed ? speed : 0;

    public Weather? Weather
    {
        get => Held(Slot.Weather) is { } c ? new Weather(c.Arg(0), c.Arg(1)) : null;
        set => Put(Slot.Weather, _ => value != null, to => to.SetWeather(value.GetValueOrDefault()));
    }

    internal void AddLook(string graphic, int place) => Put(Slot.Look, _ => true, to => to.Look(graphic, place));

    internal void AddFace(string name, int place) => Put(Slot.Face, _ => true, to => to.Face(name, place));

    public int Toggles
    {
        get => Held(Slot.Switch)?.Arg(1) ?? 0;
        set => Put(Slot.Switch, _ => value > 0, to => to.Toggle(value));
    }

    public int Every
    {
        get => Held(Slot.Wait)?.Arg(0) ?? 0;
        set => Put(Slot.Wait, _ => value > 0, to => to.Wait(value));
    }
}
