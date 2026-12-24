namespace Ayumu_Yumeji.Lcf;

public enum WeatherEnd { ClearsUp = 1, Returns, UntilLeaving, GoesOn }

public readonly record struct EffectWeather(Weather Weather, WeatherEnd Unequipped, WeatherEnd Switched);

internal readonly record struct WeatherEffect(int CommonEvent, int Equipped, EffectWeather Does);
