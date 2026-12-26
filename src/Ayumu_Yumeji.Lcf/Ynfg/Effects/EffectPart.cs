namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectPart
{
    private enum Slot { None, Wait, Reset, Ability, Switch, Look, Face, Speed, Weather, Sound, Animation, Flash, Call, Teleport }

    private readonly EffectSystem _system;
    private readonly Database _db;
    private readonly EventCommand[] _list;
    private readonly CommandPart? _part;
    private readonly EffectPart? _otherWay;
    private readonly SoundPick? _pick;
    private readonly (int CommonEvent, int Line, EventCommand Command)[] _played = [];
    private readonly int _own;

    internal EffectPart(EffectSystem system, int commonEvent, Func<EventCommand[], CommandPart?> find, CommandRun run, int before, EffectPart? otherWay = null)
    {
        (_system, _db, CommonEvent, _list, _otherWay) = (system, system.Database, commonEvent, system.Database.Commands(commonEvent), otherWay);
        _part = find(_list);
        if (_part is not { } part) return;
        _own = run.Played.Count - before;
        run.Play(commonEvent, _list, part);
        _played = [.. run.Played.Skip(before)];
        _pick = SoundPick.In(_list, part, inside => Array.Exists(_played, line => line.CommonEvent == CommonEvent && inside.Holds(line.Line)), _db.Encoding);
    }

    public int CommonEvent { get; }

    internal ReadOnlySpan<EventCommand> Commands => _part is { } part ? part.In(_list) : [];

    private Slot SlotOf(EventCommand c) => c.Code switch
    {
        Cmd.Wait => Slot.Wait,
        Cmd.CallEvent when c.Calls(_system.Walking) => Slot.Speed,
        Cmd.CallEvent when c.Arg(0) == 0 => _system.Shared.Contains(c.Arg(1)) ? Slot.Reset : Slot.Call,
        Cmd.Switch when _system.Abilities.Of(c) != Ability.None => c.TurnsOff ? Slot.Reset : Slot.Ability,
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

    private CommandPart[] Steps(Slot slot)
    {
        if (slot == Slot.Sound && _pick != null) return _pick.Steps;
        int line = Line(slot), to = line + 1;
        while (slot == Slot.Weather && to < _list.Length && _system.Weather?.Notes([_list[to]]) == true) to++;
        return line < 0 ? [] : [new(line, to, _list[line].Indent)];
    }

    private CommandPart[] Played(Slot slot) =>
        [.. _played.Where(line => line.CommonEvent == CommonEvent && SlotOf(line.Command) == slot).Select(line => new CommandPart(line.Line, line.Line + 1, line.Command.Indent))];

    private void Put(Slot slot, Func<EffectPart, bool> wanted, Action<CommandWriter> write, bool everyWay = true, bool anew = false)
    {
        if (everyWay) _otherWay?.Put(slot, wanted, write, anew: anew);
        var old = anew ? Played(slot) : Steps(slot);
        if (_part is not { } part || !wanted(this) && old.Length == 0) return;
        var to = new CommandWriter(_db);
        if (wanted(this)) write(to);
        anew |= old.Length == 0;
        var (at, depth) = anew ? (part.From, part.Depth) : (old[0].From, old[0].Depth);
        if (anew)
            foreach (var step in part.Steps(_list).TakeWhile(step => step.From < Ending(part) && _list[step.From].Code != Cmd.Teleport))
                if (SlotAt(step) is > Slot.None and var other && other < slot) at = step.To;
        IEnumerable<EventCommand> Rest(Range lines) => _list.Index().Take(lines).Where(line => !Array.Exists(old, step => step.Holds(line.Index))).Select(line => line.Item);
        _db.SetCommands(CommonEvent, [.. Rest(..at), .. to.Lines.Select(c => c.Moved(depth)), .. Rest(at..)]);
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
                   value > 0 ? to => to.Walk(value) : _system.WalkNormally, anew: value > 0 && Speed == 0);
    }

    private int ChangedSpeed(IEnumerable<(int, int, EventCommand Command)> played) =>
        WalkingSpeed.After(played.Select(line => line.Command), _system.NormalSpeed) is var speed && speed != _system.NormalSpeed ? speed : 0;

    public Weather? Weather
    {
        get => Held(Slot.Weather) is { } c ? Lcf.Weather.Of(c) : null;
        set => Put(Slot.Weather, _ => value != null, to => to.SetWeather(value.GetValueOrDefault()), everyWay: false);
    }

    internal void AddLook(string graphic, int place) => Put(Slot.Look, _ => true, to => to.Look(graphic, place));

    internal void AddFace(string name, int place) => Put(Slot.Face, _ => true, to => to.Face(name, place), anew: true);

    internal IEnumerable<EffectLook> Faces =>
        _played.Skip(_own).Where(line => line.Command.Code == Cmd.HeroFace).Select(line => EffectLook.At(_db, line.CommonEvent, line.Line, line.Command));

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
