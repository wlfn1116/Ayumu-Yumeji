namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameWeather
{
    private const int Second = 10, Tens = 10;

    private static readonly SharedEvent
        Following = new("Weather", "Keeps track of the weather. New ones are added here.", EventPage.Parallel),
        Counting = new("Weather time", "Counts how many seconds the weather has lasted.", EventPage.Parallel);

    private readonly Database _db;
    private readonly int _event, _change, _now, _kind, _strength, _time;
    private readonly EventCommand[] _list;

    private GameWeather(Database db, int commonEvent, EventCommand[] list, int change)
    {
        (_db, _event, _list, _change) = (db, commonEvent, list, change);
        var changes = Test.Of(list[change])!.Value;
        (_now, _kind) = (changes.Id, changes.DiffersFrom);
        _time = Array.Find(CommandPart.Of(list, change).Then.In(list).ToArray(), c => c.SetsVariableToNumber)?.Arg(1) ?? 0;
        var head = list[..change];
        _strength = Array.Find(head, c => c.Indent == 0 && c.CopiedVariable == _now)?.Arg(1) ?? 0;
        if (_strength == 0) return;
        Area = Array.FindLast(head, c => c.CopiedVariable > 0 && c.Arg(1) == _now)?.CopiedVariable ?? 0;
        Made = head.Where(c => c.Indent == 0).Select(c => Test.Of(c)?.Least?.Variable ?? 0).FirstOrDefault(id => id > 0);
    }

    internal int Area { get; }
    internal int Made { get; }

    internal static GameWeather? In(Database db) =>
        (from common in Following.Named(db)
         let change = Array.FindIndex(common.Commands, c => c.Indent == 0 && Test.Of(c) is { DiffersFrom: > 0 })
         where change >= 0
         select new GameWeather(db, common.Id, common.Commands, change)).FirstOrDefault();

    public static IEnumerable<int> EventsIn(Database db) => Following.Named(db).Concat(Counting.Named(db)).Select(common => common.Id);

    public static Test Active(NewRecords records, WeatherNeed need)
    {
        var known = records.KnownWeather;
        if (Shown(known, need) is { } own) return own;
        var weather = In(records.Database);
        if (weather is not { Area: > 0 } && (need.Least > 0 || known.Variable == 0)) weather = Track(records);
        weather ??= Write(records, null, [], known.Variable, records.OwnVariable("Weather"), time: 0);
        if (need.Seconds > 0 && weather._time == 0) weather = weather.Timed(records);
        return Test.On(weather.Told(records, need));
    }

    private static Test? Shown(KnownWeather known, WeatherNeed need) => need is { Least: 0, Seconds: 0 } ? known.Shown(need.Type) : null;

    public static Test Shape(EffectSystem system, WeatherNeed need) => Shown(system.KnownWeather, need) ?? Test.On(1);

    public static WeatherNeed? Of(EffectSystem system, Test test)
    {
        for (int type = 1; type < Weather.MostTypes; type++)
            if (system.KnownWeather.Shown(type) == test) return new WeatherNeed(type);
        return system.Weather?.Needs.Where(told => told.Switch == test.OnSwitch).Select(told => (WeatherNeed?)told.Need).LastOrDefault();
    }

    public static IEnumerable<int> SwitchesFor(EffectSystem system, Weather weather)
    {
        var told = system.Weather?.Needs.Where(told => told.Need.Fits(weather)).Select(told => told.Switch) ?? [];
        return system.KnownWeather.Shown(weather.Type)?.OnSwitch is > 0 and var known ? told.Prepend(known) : told;
    }

    private static GameWeather Write(NewRecords records, GameWeather? before, EventCommand[] head, int now, int kind, int time)
    {
        var db = records.Database;
        var to = new CommandWriter(db);
        to.Add(head);
        to.If(Test.Differs(now, kind), () =>
        {
            to.Set(kind, Operand.Variable(now));
            if (time > 0) to.Set(time, 0);
        });
        if (before == null) Following.Make(records, to.Lines);
        else db.SetCommands(before._event, [.. to.Lines, .. before._list[CommandEdit.End(before._list, before._change)..]]);
        return In(db)!;
    }

    private static GameWeather Start(NewRecords records)
    {
        var before = In(records.Database);
        if (before is { Area: > 0 }) return before;
        var db = records.Database;
        int area = KeptBeside(records), now = records.OwnVariable("Weather code"), strength = records.OwnVariable("Weather strength");
        if (area == 0) area = records.OwnVariable(AreaName);
        else if (db.VariableName(area).Length == 0) records.Name(switches: false, area, AreaName);
        var to = new CommandWriter(db);
        if (before != null) to.Add(before._list[..before._change]);
        to.Note(db.Is2003 ? ["Weather of the area: 0 clear, 11 to 13 rain,", "21 to 23 snow, 31 to 33 mist, 41 to 43 sandstorm"] : ["Weather of the area: 0 clear, 11 to 13 rain,", "21 to 23 snow"]);
        to.Set(now, Operand.Variable(area));
        to.Set(strength, Operand.Variable(now));
        to.Remainder(strength, Tens);
        to.Divide(now, Tens);
        return Write(records, before, to.Lines, now, before?._kind ?? records.OwnVariable("Weather"), before?._time ?? 0);
    }

    private const string AreaName = "Weather of the area";

    private static int KeptBeside(NewRecords records) =>
        records.Weathers.SelectMany(use => use.Beside.Where(set => set.Kind == NeedKind.Variable).Select(set => (set.Id, set.Value, use.Weather.Code))).GroupBy(set => set.Id)
               .Where(sets => sets.Any(set => set.Code > 0) && sets.All(set => set.Value == set.Code)).Select(sets => sets.Key).FirstOrDefault();

    private GameWeather Timed(NewRecords records)
    {
        int time = records.OwnVariable("Weather time");
        var to = new CommandWriter(_db);
        to.Raise(time, 1);
        to.Wait(Second);
        Counting.Make(records, to.Lines);
        return Write(records, this, _list[.._change], _now, _kind, time);
    }

    private IEnumerable<(WeatherNeed Need, int Switch)> Needs
    {
        get
        {
            foreach (var step in CommandPart.Whole(_list).Steps(_list).Where(step => step.From > _change))
            {
                WeatherNeed? need = new WeatherNeed(WeatherNeed.AnyType);
                int line = step.From;
                for (; Test.Of(_list[line]) is { } test; line++) need = need is { } so ? Asked(so, test) : null;
                if (line > step.From && need is { } asked && _list[line] is { Code: Cmd.Switch, TurnsOff: false, Toggles: false } turn && turn.Arg(1) is > 0 and var id) yield return (asked, id);
            }
        }
    }

    private WeatherNeed? Asked(WeatherNeed need, Test test) =>
        test.Exactly is var (kind, type) ? kind == _kind && type is >= 0 and < Weather.MostTypes ? need with { Type = type } : null
        : test.Least is not var (variable, least) ? null
        : variable == _kind ? need
        : variable == _strength && least is >= 1 and <= Weather.Powers ? need with { Least = least - 1 }
        : variable == _time ? need with { Seconds = least } : null;

    private int Told(NewRecords records, WeatherNeed need)
    {
        if (Needs.FirstOrDefault(told => told.Need == need).Switch is > 0 and var known) return known;
        int made = records.OwnSwitch(need.Name);
        var tests = new List<Test>();
        if (need.Type != WeatherNeed.AnyType) tests.Add(Test.Is(_kind, need.Type));
        else if (need.Least == 0) tests.Add(Test.AtLeast(_kind, 1));
        if (need.Least > 0) tests.Add(Test.AtLeast(_strength, need.Least + 1));
        if (need.Seconds > 0) tests.Add(Test.AtLeast(_time, need.Seconds));
        var to = new CommandWriter(_db);
        to.TurnWhile(made, [.. tests]);
        _db.AddCommands(_event, to.Lines);
        return made;
    }
}
