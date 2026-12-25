namespace Ayumu_Yumeji.Lcf;

internal sealed class KnownWeather
{
    private const int FewestTimes = 3;

    private readonly int[] _switches = new int[Weather.MostTypes];
    private readonly int _highest;

    public KnownWeather(IReadOnlyCollection<WeatherUse> uses)
    {
        var most = new int[_switches.Length];
        _highest = uses.Select(use => use.Weather.Type).DefaultIfEmpty().Max();
        foreach (var sets in uses.SelectMany(use => use.Beside.Select(set => (set.Kind, set.Id, set.Value, use.Weather.Type))).GroupBy(set => (set.Kind, set.Id)))
        {
            var (kind, id) = sets.Key;
            if (kind == NeedKind.Variable)
            {
                if (sets.Count(set => set.Type > 0 && set.Value == set.Type) >= FewestTimes && sets.Count(set => set.Value != set.Type) * 10 <= sets.Count() && sets.Count() * 3 >= uses.Count) Variable = id;
                continue;
            }
            for (int type = 1; type < _switches.Length; type++)
            {
                int on = sets.Count(set => set.Value == 1 && set.Type == type), wrong = sets.Count(set => set.Value == 1 && set.Type != type);
                if (on >= FewestTimes && on > most[type] && on * 2 >= uses.Count(use => use.Weather.Type == type) && wrong * 4 <= on && sets.Any(set => set.Value == 0 && set.Type != type))
                    (most[type], _switches[type]) = (on, id);
            }
        }
    }

    public int Variable { get; }

    public Test? Shown(int type) =>
        _switches.ElementAtOrDefault(type) is > 0 and var id ? Test.On(id) : type > 0 && type == _highest && Variable > 0 ? Test.AtLeast(Variable, type) : null;

    public void Set(CommandWriter to, int type)
    {
        if (Variable > 0) to.Set(Variable, type);
        foreach (var (of, id) in _switches.Index().Where(known => known.Item > 0)) to.Turn(id, of == type);
    }
}
