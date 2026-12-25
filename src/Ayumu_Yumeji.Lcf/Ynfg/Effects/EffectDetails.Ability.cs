namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectDetails
{
    public Ability Ability => Equipping?.Ability ?? Ability.None;
    public bool TakesAbility => Equipping != null && _system.Abilities.Of(Equipped) == Ability.None;
    public bool Attacks => TakesAbility && Equipped > 0 && Ability == Ability.Kill;

    public Ability ActionAbility => Action == null ? Ability.None
        : _system.Actions.SwitchesOf(Equipped).Prepend(Action.AbilitySwitch).Select(_system.Abilities.Of).FirstOrDefault(ability => ability != Ability.None);
    public bool TakesActionAbility => Action is { ActsDirectly: true } && Action.Ability == ActionAbility;

    internal IEnumerable<Ability> Abilities => Switches.Select(_system.Abilities.Of).Where(ability => ability != Ability.None).Distinct();

    public void SetAbility(NewRecords records, Ability ability) => SetAbility(records, Equipping, ability, (part, id) => part.TurnOn(id));

    public void SetAction(NewRecords records, Ability ability, int lasts) => SetAbility(records, Action, ability, (part, id) =>
        part.Act(id, lasts, ability != Ability.Hide ? null : to => to.If(Test.On(id), () => Look(to, transparent: true), () => Look(to, transparent: false))));

    private void Look(CommandWriter to, bool transparent) => to.Look(_effect.Look.Graphic, _effect.Look.Place, transparent);

    private void SetAbility(NewRecords records, EffectPart? part, Ability ability, Action<EffectPart, int> put)
    {
        if (part == null) return;
        int old = part.AbilitySwitch, id = ability == Ability.None ? 0 : _system.Abilities.For(records, ability);
        put(part, id);
        if (id > 0) MakeSure(c => EffectParts.Switches(c, id, on: false), to => to.Turn(id, false));
        if (old > 0 && !TurnedOn(records, old)) StopResetting(c => EffectParts.Switches(c, old, on: false));
    }

    private bool TurnedOn(NewRecords records, int id) =>
        _db.CommonEvents.Keys.Any(common => Array.Exists(_db.Commands(common), c => EffectParts.Switches(c, id, on: true) || EffectActions.TurnedOn(c).Contains(id))) ||
        records.Uses(DbSections.Switches, id).Any(use => use is { At.InCommonEvent: false, Kind: UseKind.Write, Op: not 1 });
}
