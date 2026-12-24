namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectDetails
{
    private WeatherEnd? _afterSwitching;
    private bool? _picksUnequipped;

    private bool ActsOnWeather => CommonEvents.Any(id => id != _effect.CommonEvent && _system.Does(_db.Commands(id), c => c.Code == Cmd.Weather && !Lcf.Weather.Clears(c)));

    public EffectWeather? Weather => Equipping?.Weather is { } weather ? new EffectWeather(weather, WhenUnequipped, WhenSwitched) : null;

    private WeatherEnd WhenUnequipped => Unequipping is not { } off ? WeatherEnd.GoesOn
        : !PicksUnequipped ? WeatherEnd.ClearsUp
        : _system.Weather?.EndIn(off.Commands) ?? (off.Commands.ToArray().Any(Lcf.Weather.Clears) ? WeatherEnd.ClearsUp : WeatherEnd.GoesOn);

    private WeatherEnd WhenSwitched => PicksSwitched ? _system.Weather?.EndIn(Equipping!.Commands) ?? WeatherEnd.GoesOn : AfterSwitching;

    private WeatherEnd AfterSwitching => _afterSwitching ??= _system.AfterSwitching(Others);

    public bool PicksUnequipped => _picksUnequipped ??= Unequipping is { } off && !Array.Exists(EffectSystem.Calls(off.Commands), id => _system.Does(_db.Commands(id), Lcf.Weather.Clears));

    public bool PicksSwitched => AfterSwitching == WeatherEnd.GoesOn;

    public bool EndsWeather => Equipped > 0 && Unequipping != null;

    internal WeatherEffect? WeatherEffect => Weather is { } weather ? Follows(weather) : null;

    private WeatherEffect? Follows(EffectWeather weather) => EndsWeather && weather.Weather.Type > 0 ? new(_effect.CommonEvent, Equipped, weather) : null;

    public void SetWeather(NewRecords records, EffectWeather? wanted)
    {
        if (Equipping == null || _parts == null) return;
        Equipping.Weather = wanted?.Weather;
        var unequipping = Part(_effect.CommonEvent, list => EffectParts.Of(list)?.Unequipping);
        if (wanted is { Weather.Type: > 0 } does)
        {
            if (does.Unequipped != WeatherEnd.ClearsUp) unequipping.Weather = null;
            else if (!_system.Does(unequipping.Commands.ToArray(), Lcf.Weather.Clears)) unequipping.Weather = Lcf.Weather.None;
            var to = new CommandWriter(_db);
            to.SetWeather(Lcf.Weather.None);
            foreach (int waking in _system.Waking(_parts.Equipped))
                if (!_system.Does(_db.Commands(waking), Lcf.Weather.Clears)) DreamEvents.BeforeWaking(_db, waking, to.Lines);
        }
        else if (!ActsOnWeather) unequipping.Weather = null;
        var effect = wanted is { } weather ? Follows(weather) : null;
        if (effect?.Does is { } ends && (ends.Unequipped is WeatherEnd.Returns or WeatherEnd.UntilLeaving || ends.Switched != _system.AfterSwitching(Others))) GameWeather.Track(records, effect);
        else GameWeather.KeepTracking(records, effect);
    }
}
