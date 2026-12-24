namespace Ayumu_Yumeji.Lcf;

public enum EffectKind { Look, Faster, Slower, Weather, Kills, Fits, Calls, Scares, Stops, Hides, Sounds, Returns }

public sealed record NewEffect(string Name, string Graphic, int Place, EffectKind Kind, SoundSet Sounds, EffectWeather Weather, (int Map, int X, int Y) To)
{
    public static NewEffect Empty(EffectSystem system) => new("", "", 0, EffectKind.Look, SoundSet.None, system.UsualWeather, default);

    public bool HasSound => Kind == EffectKind.Kills || HasAction;

    public bool HasAction => Kind >= EffectKind.Calls;

    public string? Problem =>
        Name.Length == 0 || Graphic.Length == 0 ? "Needs a name and a graphic."
        : Kind == EffectKind.Returns && To.Map == 0 ? "Pick where the player goes." : null;
}

public sealed partial class EffectSystem
{
    private static Ability AbilityOf(EffectKind kind) => kind switch
    {
        EffectKind.Kills => Ability.Kill,
        EffectKind.Calls => Ability.Call,
        EffectKind.Scares => Ability.Scare,
        EffectKind.Stops => Ability.Stop,
        EffectKind.Hides => Ability.Hide,
        EffectKind.Fits => Ability.Fit,
        _ => Ability.None,
    };

    public int Make(NewRecords records, NewEffect wanted)
    {
        int item = Make(records, wanted.Name, wanted.Graphic, wanted.Place);
        var ability = AbilityOf(wanted.Kind);
        int faster = wanted.Kind switch { EffectKind.Faster => 1, EffectKind.Slower => -2, _ => 0 };
        if (faster != 0) Change(details => details.Speed = Math.Clamp(NormalSpeed + faster, WalkingSpeed.Slowest, WalkingSpeed.Fastest));
        if (wanted.Kind == EffectKind.Weather) Change(details => details.SetWeather(records, wanted.Weather));
        if (wanted.Kind is EffectKind.Kills or EffectKind.Fits) Change(details => details.SetAbility(records, ability));
        if (wanted.Kind == EffectKind.Kills) Change(details => details.SetAttack(records, details.Attack with { Sound = wanted.Sounds.Sounds[0].Sound }));
        if (!wanted.HasAction) return item;
        Change(details => details.AddAction(records));
        Change(details => details.SetAction(records, ability, Abilities.UsualTime(ability)));
        Change(details => details.Action!.SetSounds(wanted.Sounds, records));
        if (wanted.Kind == EffectKind.Returns) Change(details => details.Action!.Teleport = wanted.To);
        return item;

        void Change(Action<EffectDetails> change)
        {
            Database.Refresh();
            var system = new EffectSystem(Database, _index);
            change(new EffectDetails(system, system.Of(item)!));
        }
    }
}
