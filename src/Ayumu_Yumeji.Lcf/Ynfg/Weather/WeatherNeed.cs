namespace Ayumu_Yumeji.Lcf;

public readonly record struct WeatherNeed(int Type, int Least = 0, int Seconds = 0)
{
    public const int AnyType = -1;
    private static readonly string[] Types = ["Clear weather", "Rain", "Snow", "Mist", "Sandstorm"], Powers = ["", ", at least medium", ", strong"];

    internal string Name => $"{(Type == AnyType ? "Any weather" : Types[Type])}{Powers[Least]}{(Seconds > 0 ? $" for {Seconds} sec" : "")}";

    internal bool Fits(Weather weather) => (Type == AnyType ? weather.Type > 0 : Type == weather.Type) && weather.Power >= Least;
}
