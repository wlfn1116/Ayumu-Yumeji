using System.Text;

namespace Ayumu_Yumeji.Lcf;

internal sealed class EffectPattern
{
    private const int FewestToCompare = 3, Starts = int.MaxValue, Equipped = Starts - 1, Item = Starts - 2;

    private readonly Database _db;
    private readonly int _normalSpeed;
    private readonly GameWeather? _weather;
    private readonly EventCommand[] _before = [], _on = [], _off = [], _after = [];

    public EffectPattern(Database db, List<KnownEffect> known, int normalSpeed, GameWeather? weather)
    {
        (_db, _normalSpeed, _weather) = (db, normalSpeed, weather);
        if (known.Count < FewestToCompare) return;
        _before = Common(known, effect => effect.Before);
        _on = Common(known, effect => effect.Parts.Equipping, looks: true);
        _off = Common(known, effect => effect.Parts.Unequipping);
        _after = Common(known, effect => effect.After);
    }

    public (EventCommand[] Before, EventCommand[] On, EventCommand[] Off, EventCommand[] After) For(int starts, int equipped, int item, (string Name, int Place) graphic, (string Name, int Place) face)
    {
        var numbers = Numbers(new() { [Starts] = starts, [Equipped] = equipped }, new() { [Item] = item });
        EventCommand[] Filled(EventCommand[] steps) => numbers.Commands(steps, out _);
        return (Filled(_before), [.. Filled(_on).Select(c => Drawn(c, graphic, face))], Filled(_off), Filled(_after));
    }

    private Renumbering Numbers(Dictionary<int, int> switches, Dictionary<int, int> items) =>
        new(new() { ["switches"] = switches, ["items"] = items }, _db.Encoding, _db.Is2003);

    private EventCommand Drawn(EventCommand c, (string Name, int Place) graphic, (string Name, int Place) face) => c.Code switch
    {
        Cmd.HeroSprite => EffectLook.With(_db, c, graphic.Name, graphic.Place),
        Cmd.HeroFace => EffectLook.With(_db, c, face.Name, face.Place),
        _ => c,
    };

    private EventCommand[] Common(List<KnownEffect> known, Func<KnownEffect, CommandPart?> which, bool looks = false)
    {
        var steps = known.ConvertAll(effect => which(effect) is { } part ? Steps(effect, part, looks) : []);
        var common = steps.SelectMany(own => own.Select(step => step.Key).Distinct()).CountBy(key => key).Where(step => step.Value * 2 > known.Count).Select(step => step.Key).ToHashSet();
        return [.. steps.ConvertAll(own => own.FindAll(step => common.Contains(step.Key))).MaxBy(own => (own.DistinctBy(step => step.Key).Count(), -own.Count))!.SelectMany(step => step.Commands)];
    }

    private List<Step> Steps(KnownEffect known, CommandPart part, bool looks)
    {
        var numbers = Numbers(new() { [known.Effect.Switch] = Starts, [known.Parts.Equipped.OnSwitch] = Equipped }, known.Effect.Items.ToDictionary(id => id, _ => Item));
        var steps = new List<Step>();
        foreach (var (from, to, _) in part.Steps(known.List))
        {
            EventCommand[] step = [.. known.List[from..to].Select(c => c.Code == Cmd.Switch && c.Arg(0) != 0 ? c : numbers.Command(c)).Select(c => (looks ? Drawn(c, ("", 0), ("", 0)) : c).Moved(-part.Depth))];
            if (!Own(step)) steps.Add(new(Encoding.Latin1.GetString(EventCommand.WriteList(step)), step));
        }
        return steps;
    }

    private bool Own(EventCommand[] step) =>
        step is [{ Code: Cmd.Weather }] || _weather is { Area: > 0 } weather && weather.Notes(step) || step is [{ Code: Cmd.Switch } turn] && turn.Arg(1) == Starts || WalkingSpeed.After(step) is > 0 and var speed && speed != _normalSpeed || EffectDetails.StartsWithMaps(step, Equipped);

    private sealed record Step(string Key, EventCommand[] Commands);
}
