namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectPart
{
    private enum Slot { None, Wait, Shared, Ability, Switch, Look, Face, Speed, Weather, Sound, Animation, Flash, Call, Teleport }

    private readonly EffectSystem _system;
    private readonly Database _db;
    private readonly EventCommand[] _list;
    private readonly CommandPart? _part;
    private readonly EffectPart? _reversed;
    private readonly SoundPick? _pick;
    private readonly (int CommonEvent, int Line, EventCommand Command)[] _played = [];

    internal EffectPart(EffectSystem system, int commonEvent, Func<EventCommand[], CommandPart?> find, CommandRun run, int before, EffectPart? reversed = null)
    {
        (_system, _db, CommonEvent, _list, _reversed) = (system, system.Database, commonEvent, system.Database.Commands(commonEvent), reversed);
        _part = find(_list);
        if (_part is not { } part) return;
        run.Play(commonEvent, _list, part);
        _played = [.. run.Played.Skip(before)];
        _pick = SoundPick.In(_list, part, inside => Array.Exists(_played, line => line.CommonEvent == CommonEvent && line.Line >= inside.From && line.Line < inside.To), _db.Encoding);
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

    private Slot SlotAt(CommandPart step) => _pick?.Steps.Contains(step) == true ? Slot.Sound : SlotOf(_list[step.From]);

    private int Line(Slot slot)
    {
        foreach (var (commonEvent, line, command) in _played)
            if (commonEvent == CommonEvent && SlotOf(command) == slot) return line;
        return -1;
    }

    private EventCommand? Held(Slot slot) => Line(slot) is >= 0 and var line ? _list[line] : null;

    private CommandPart[] Steps(Slot slot) =>
        slot == Slot.Sound && _pick != null ? _pick.Steps : Line(slot) is >= 0 and var line ? [new(line, line + 1, _list[line].Indent)] : [];

    private void Put(Slot slot, Func<EffectPart, bool> wanted, Action<CommandWriter> write)
    {
        _reversed?.Put(slot, wanted, write);
        var old = Steps(slot);
        if (_part is not { } part || !wanted(this) && old.Length == 0) return;
        var to = new CommandWriter(_db);
        if (wanted(this)) write(to);
        var (at, depth) = old.Length > 0 ? (old[0].From, old[0].Depth) : (part.From, part.Depth);
        if (old.Length == 0)
            foreach (var step in part.Steps(_list).TakeWhile(step => step.From < Ending(part) && _list[step.From].Code != Cmd.Teleport))
                if (SlotAt(step) is > Slot.None and var other && other < slot) at = step.To;
        bool Stays(int line) => !Array.Exists(old, step => line >= step.From && line < step.To);
        _db.SetCommands(CommonEvent, [.. _list[..at], .. to.Lines.Select(c => c.Moved(depth)), .. _list.Index().Skip(at).Where(line => Stays(line.Index)).Select(line => line.Item)]);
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
        get => Held(Slot.Weather) is { } c ? Lcf.Weather.Of(c) : null;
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
