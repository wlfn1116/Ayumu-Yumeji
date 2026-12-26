namespace Ayumu_Yumeji.Lcf;

public enum ConditionKind { None, Switch, Variable, Item, Weather, Strength, Lasts, Effect, Ability, EveryFound, EveryHeld, SomeFound, SomeHeld, Other }

public readonly record struct EventCondition(ConditionKind Kind, int Id = 0, int Value = 0)
{
    private Test Own { get; init; }

    private WeatherNeed Weather => Kind switch
    {
        ConditionKind.Strength => new(Id == Lcf.Weather.None.Type ? WeatherNeed.AnyType : Id, Value),
        ConditionKind.Lasts => new(Id, 0, Value),
        _ => new(Id),
    };

    private EffectCounter Counter => Kind is ConditionKind.EveryFound or ConditionKind.SomeFound ? EffectCounter.Found : EffectCounter.Held;

    public Test? Shape(EffectSystem system) => Kind switch
    {
        ConditionKind.Switch when Id > 0 => Test.On(Id),
        ConditionKind.Variable when Id > 0 => Test.AtLeast(Id, Value),
        ConditionKind.Item when Id > 0 => Test.Has(Id),
        ConditionKind.Effect when system.SwitchOf(Id) is > 0 and var equipped => Test.On(equipped),
        ConditionKind.Weather or ConditionKind.Strength or ConditionKind.Lasts => GameWeather.Shape(system, Weather),
        ConditionKind.Ability or ConditionKind.EveryFound or ConditionKind.EveryHeld => Test.On(1),
        ConditionKind.SomeFound or ConditionKind.SomeHeld => Test.AtLeast(1, Value),
        ConditionKind.Other => Own,
        _ => null,
    };

    public Test? Of(NewRecords records, EffectSystem system) => Kind switch
    {
        ConditionKind.Weather or ConditionKind.Strength or ConditionKind.Lasts => GameWeather.Active(records, Weather),
        ConditionKind.Ability => system.Abilities.On(records.Database).Active(records, (Ability)Id),
        ConditionKind.EveryFound or ConditionKind.EveryHeld => Counter.Every(records),
        ConditionKind.SomeFound or ConditionKind.SomeHeld => Counter.AtLeast(records, Value),
        _ => Shape(system),
    };

    internal EventCondition Turned() => new(ConditionKind.Switch, Id + 1);

    internal static EventCondition In(EffectSystem system, Database db, Test test)
    {
        if (EffectCounter.Asked(db, test) is var (counter, least))
            return counter == EffectCounter.Found ? new(least != null ? ConditionKind.SomeFound : ConditionKind.EveryFound, 0, least ?? 0) : new(least != null ? ConditionKind.SomeHeld : ConditionKind.EveryHeld, 0, least ?? 0);
        if (GameWeather.Of(system, test) is { } need)
            return need.Seconds > 0 ? new(ConditionKind.Lasts, need.Type, need.Seconds)
                : need.Least > 0 ? new(ConditionKind.Strength, Math.Max(need.Type, Lcf.Weather.None.Type), need.Least) : new(ConditionKind.Weather, need.Type);
        if (test.OnSwitch is not (> 0 and var id))
            return test.Item > 0 ? new(ConditionKind.Item, test.Item) : test.Least is var (variable, value) ? new(ConditionKind.Variable, variable, value) : new(ConditionKind.Other) { Own = test };
        if (system.WithSwitch.Find(item => system.SwitchOf(item) == id) is > 0 and var effect) return new(ConditionKind.Effect, effect);
        return system.Abilities.Of(id) is not Ability.None and var ability ? new(ConditionKind.Ability, (int)ability) : new(ConditionKind.Switch, id);
    }
}
