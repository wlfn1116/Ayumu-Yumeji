namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectDetails
{
    private readonly EffectSystem _system;
    private readonly Database _db;
    private readonly Effect _effect;
    private readonly EffectParts? _parts;
    private readonly EffectDetails? _otherWay;
    private readonly int _light, _checks;
    private List<int>? _callable;

    public EffectDetails(EffectSystem system, Effect effect)
    {
        (_system, _db, _effect) = (system, system.Database, effect);
        if (effect.OtherWay is { } way) _otherWay = new EffectDetails(system, way);
        var list = _db.Commands(effect.CommonEvent);
        List<int> own = [effect.CommonEvent, effect.With?.CommonEvent ?? effect.CommonEvent, effect.Look.CommonEvent];
        _parts = KnownEffect.Of(_db, effect)?.Parts;
        Looks =
        [
            effect.Look, .. EffectLook.In(_db, effect.CommonEvent, list, _parts?.Equipping ?? CommandPart.Whole(list))
                                      .Where(look => look != effect.Look && look.CommonEvent == effect.Look.CommonEvent),
        ];
        if (_parts != null)
        {
            var before = effect.With is { } other ? CommandRun.Equipping(_db, other) : new CommandRun(_db, effect);
            Equipping = new EffectPart(system, effect.CommonEvent, _ => _parts.Equipping, before, 0, _otherWay?.Equipping);
            if (effect.With == null) Equipped = _parts.Equipped.OnSwitch;
            if (effect.With == null && _parts.Unequipping != null) Unequipping = Part(effect.CommonEvent, _ => _parts.Unequipping);
        }
        if (Equipped > 0)
        {
            var keyed = new List<int>();
            foreach (var (id, common) in _db.CommonEvents)
            {
                if (common.Trigger != EventPage.Parallel || !common.UsesSwitch || common.SwitchId != Equipped) continue;
                own.Add(id);
                if (KeyAt(common.Commands) != null) keyed.Add(id);
                else if (LightAt(common.Commands) >= 0) _light = id;
                else if (CheckingAt(common.Commands) >= 0) _checks = id;
                else Passive ??= Part(id, list => CommandPart.Whole(list));
            }
            keyed.RemoveAll(id => Does(id, c => effect.Items.Contains(c.TakenItem)));
            if (keyed.Count > 0) Action = Part(keyed.Find(id => !Does(id, c => EffectParts.Switches(c, Equipped, on: false))) is > 0 and var acting ? acting : keyed[0], Pressed);
            own.AddRange(system.Actions.EventsOf(Equipped));
        }
        Switches = [.. system.Actions.SwitchesOf(Equipped).Prepend(Equipping?.AbilitySwitch ?? 0).Prepend(Equipped).Where(id => id > 0).Distinct()];
        CommonEvents = [.. own.Concat(EffectSystem.Calls(list)).Concat(effect.MadeOf == null ? [] : _otherWay!.CommonEvents).Distinct()];
    }

    private static CommandPart? Pressed(EventCommand[] list)
    {
        if (KeyAt(list) is not var (_, branch)) return null;
        var part = CommandPart.Of(list, branch).Then;
        while (part.Steps(list).ToArray() is [var only] && Test.Of(list[only.From]) is { } allows && (allows.OnSwitch > 0 || allows.OffSwitch > 0) && CommandPart.Of(list, only.From) is (var then, null))
            part = then;
        return part;
    }

    private bool Does(int commonEvent, Predicate<EventCommand> what) =>
        _db.Commands(commonEvent) is var list && Pressed(list) is { } part && Array.Exists(list[part.From..part.To], what);

    private EffectPart Part(int commonEvent, Func<EventCommand[], CommandPart?> find)
    {
        var run = CommandRun.Equipping(_db, _effect);
        return new EffectPart(_system, commonEvent, find, run, run.Played.Count);
    }

    public IReadOnlyList<int> CommonEvents { get; }
    public int Equipped { get; }
    public IReadOnlyList<int> Switches { get; }
    public EffectPart? Equipping { get; }
    public EffectPart? Unequipping { get; }
    public EffectPart? Action { get; }
    public EffectPart? Passive { get; }

    public List<int> Callable =>
        _callable ??= [.. _db.CommonEvents.Keys.Except([_effect.CommonEvent, _effect.With?.CommonEvent ?? 0, Action?.CommonEvent ?? 0, Passive?.CommonEvent ?? 0, _system.Walking, .. _system.Shared])];

    private string Name => _db.ItemName(_effect.Items[0]);

    private bool Combined => _effect is not { With: null, MadeOf: null };

    private int[] Shared => Equipping == null || _parts == null ? []
        : [.. _system.Unequipping(Equipping.Commands.ToArray(), _parts.Equipped).Concat(_system.Enders).Append(SharedEvent.Unequip.In(_db)).Where(id => id > 0).Distinct()];

    private List<KnownEffect> Others => _system.Known.FindAll(other => other.Effect.CommonEvent != _effect.CommonEvent);

    private void ResetWhatOthersChange()
    {
        if (KnownEffect.Of(_db, _effect) is { } own) _system.StartWith(own, _system.Resets(own.On, Others));
        _otherWay?.ResetWhatOthersChange();
    }

    private void MakeSure(Func<EventCommand, bool> resets, Action<CommandWriter> reset)
    {
        var to = new CommandWriter(_db);
        reset(to);
        foreach (int id in Shared)
            if (!_system.Does(_db.Commands(id), resets)) AddWhereItEnds(id, to.Lines);
        foreach (var other in Others)
            if (!_system.Does(other.On, resets)) _system.StartWith(other, to.Lines);
        var list = _db.Commands(_effect.CommonEvent);
        if (EffectParts.Of(list)?.Unequipping is { } off && !_system.Does(off.In(list).ToArray(), resets))
            _db.SetCommands(_effect.CommonEvent, CommandEdit.InsertAt(list, off.To, off.Depth, to.Lines));
        _otherWay?.MakeSure(resets, reset);
    }

    private void AddWhereItEnds(int commonEvent, EventCommand[] lines)
    {
        var list = _db.Commands(commonEvent);
        int line = Array.FindLastIndex(list, c => EffectParts.Sets(c, _parts!.Equipped, on: false));
        if (line < 0) _db.AddCommands(commonEvent, lines);
        else _db.SetCommands(commonEvent, CommandEdit.InsertAt(list, line + 1, list[line].Indent, lines));
    }

    private void StopResetting(Predicate<EventCommand> resets)
    {
        foreach (int id in Shared.Concat(_system.Effects.Select(effect => effect.CommonEvent)))
            if (Array.Exists(_db.Commands(id), resets)) _db.SetCommands(id, Array.FindAll(_db.Commands(id), c => !resets(c)));
    }

    private static (int Reading, int Branch)? KeyAt(EventCommand[] list)
    {
        for (int reading = 0; reading < list.Length; reading++)
            if (list[reading].Code == Cmd.KeyInput)
                for (int branch = reading + 1; branch < list.Length; branch++)
                    if (Test.Of(list[branch])?.Exactly?.Variable == list[reading].Arg(0)) return (reading, branch);
        return null;
    }

    public int Key
    {
        get => Action != null && _db.Commands(Action.CommonEvent) is var list && KeyAt(list) is var (_, branch) ? list[branch].Arg(3) : 0;
        set
        {
            if (Action == null || _db.Commands(Action.CommonEvent) is var list && KeyAt(list) is not var (reading, branch)) return;
            var (keys, test) = (list[reading], list[branch]);
            _db.SetCommand(Action.CommonEvent, reading, keys.With(GameKeys.WithKey(keys.Args, value, _db.Is2003)));
            _db.SetCommand(Action.CommonEvent, branch, test.With(Test.Is(keys.Arg(0), value).Args(test.Arg(5) != 0)));
        }
    }

    public void AddAction(NewRecords records)
    {
        int pressed = records.SharedVariable(DreamEvents.KeyPressed);
        var to = new CommandWriter(_db);
        to.ReadKey(pressed, GameKeys.Shift);
        to.If(Test.Is(pressed, GameKeys.Shift), () => { });
        Add(records, "action", to.Commands);
    }

    private const int UsualPause = 50;

    public void AddPassive(NewRecords records)
    {
        var to = new CommandWriter(_db);
        to.Wait(UsualPause);
        Add(records, "while equipped", to.Commands);
    }

    private void Add(NewRecords records, string what, EventCommand[] commands)
    {
        records.CommonEvent($"{Name} {what}", EventPage.Parallel, Equipped, commands);
        _db.Refresh();
    }

    private void Keep(int commonEvent, EventCommand[] rest, params int[] helpers)
    {
        bool Idle(EventCommand c) => c.Code is Cmd.Wait or Cmd.KeyInput or Cmd.EmptyLine || c.Code == Cmd.Variable && c.Arg(0) == 0 && helpers.Contains(c.Arg(1));
        if (Array.TrueForAll(rest, Idle)) _db.Clear(DbSections.CommonEvents, [commonEvent]);
        else _db.SetCommands(commonEvent, rest);
    }

    public void Remove(EffectPart part)
    {
        var list = _db.Commands(part.CommonEvent);
        Keep(part.CommonEvent, part == Action && KeyAt(list) is var (_, branch) ? CommandEdit.Remove(list, branch) : []);
    }
}
