namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectDetails
{
    private readonly EffectSystem _system;
    private readonly Database _db;
    private readonly Effect _effect;
    private readonly EffectParts? _parts;
    private readonly int _light, _checks;
    private List<int>? _callable;

    public EffectDetails(EffectSystem system, Effect effect)
    {
        (_system, _db, _effect) = (system, system.Database, effect);
        var list = _db.Commands(effect.CommonEvent);
        List<int> own = [effect.CommonEvent, effect.Look.CommonEvent];
        _parts = EffectParts.Of(list);
        Looks =
        [
            effect.Look, .. EffectLook.In(_db, effect.CommonEvent, list, _parts?.Equipping ?? CommandPart.Whole(list))
                                      .Where(look => look != effect.Look && look.CommonEvent == effect.Look.CommonEvent),
        ];
        if (_parts != null)
        {
            Equipped = _parts.Equipped.OnSwitch;
            Equipping = new EffectPart(system, effect.CommonEvent, list => EffectParts.Of(list)?.Equipping, new CommandRun(_db, effect));
            if (_parts.Unequipping != null) Unequipping = Part(effect.CommonEvent, list => EffectParts.Of(list)?.Unequipping);
        }
        foreach (var (id, common) in _db.CommonEvents)
        {
            if (Equipped == 0 || common.Trigger != EventPage.Parallel || !common.UsesSwitch || common.SwitchId != Equipped) continue;
            own.Add(id);
            if (KeyAt(common.Commands) != null) Action ??= Part(id, list => KeyAt(list) is var (_, branch) ? CommandPart.Of(list, branch).Then : null);
            else if (LightAt(common.Commands) >= 0) _light = id;
            else if (CheckingAt(common.Commands) >= 0) _checks = id;
            else Passive ??= Part(id, list => CommandPart.Whole(list));
        }
        CommonEvents = [.. own.Concat(EffectSystem.Calls(list)).Distinct()];
    }

    private EffectPart Part(int commonEvent, Func<EventCommand[], CommandPart?> find) => new(_system, commonEvent, find, CommandRun.Equipping(_db, _effect));

    public IReadOnlyList<int> CommonEvents { get; }
    public int Equipped { get; }
    public EffectPart? Equipping { get; }
    public EffectPart? Unequipping { get; }
    public EffectPart? Action { get; }
    public EffectPart? Passive { get; }

    public List<int> Callable =>
        _callable ??= [.. _db.CommonEvents.Keys.Except([_effect.CommonEvent, Action?.CommonEvent ?? 0, Passive?.CommonEvent ?? 0, .. _system.Shared])];

    private string Name => _db.ItemName(_effect.Items[0]);

    private int[] Shared => Equipping == null || _parts == null ? []
        : [.. _system.Unequipping(Equipping.Commands.ToArray(), _parts.Equipped).Append(SharedEvent.Unequip.In(_db)).Where(id => id > 0).Distinct()];

    private List<KnownEffect> Others => _system.Known.FindAll(other => other.Effect.CommonEvent != _effect.CommonEvent);

    private void ResetWhatOthersChange()
    {
        if (KnownEffect.Of(_db, _effect) is { } own) _system.StartWith(own, _system.Resets(own.On, Others));
    }

    private void MakeSure(Func<EventCommand, bool> resets, Action<CommandWriter> reset)
    {
        var to = new CommandWriter(_db);
        reset(to);
        foreach (int id in Shared)
            if (!_system.Does(_db.Commands(id), resets)) _db.AddCommands(id, to.Lines);
        foreach (var other in Others)
            if (!_system.Does(other.On, resets)) _system.StartWith(other, to.Lines);
        var list = _db.Commands(_effect.CommonEvent);
        if (EffectParts.Of(list)?.Unequipping is { } off && !_system.Does(off.In(list).ToArray(), resets))
            _db.SetCommands(_effect.CommonEvent, CommandEdit.InsertAt(list, off.To, off.Depth, to.Lines));
    }

    private bool Drops(EventCommand c) => Array.IndexOf(_effect.Items, c.TakenItem) >= 0;

    public bool ThrownAway
    {
        get
        {
            if (Unequipping != null)
                foreach (var c in Unequipping.Commands)
                    if (Drops(c)) return true;
            return false;
        }
        set
        {
            var list = _db.Commands(_effect.CommonEvent);
            if (EffectParts.Of(list)?.Unequipping is not { } off) return;
            var to = new CommandWriter(_db);
            if (value) foreach (int item in _effect.Items) to.Take(item);
            var kept = list[off.From..off.To].Where(c => !Drops(c));
            _db.SetCommands(_effect.CommonEvent, [.. list[..off.From], .. kept, .. to.Lines.Select(c => c.Moved(off.Depth)), .. list[off.To..]]);
        }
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
