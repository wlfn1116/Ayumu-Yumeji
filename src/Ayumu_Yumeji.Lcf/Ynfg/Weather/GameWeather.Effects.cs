namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameWeather
{
    private const int Hundreds = 100;

    private static int Made100(WeatherEnd end, int code) => (int)end * Hundreds + code;

    internal WeatherEnd? EndIn(ReadOnlySpan<EventCommand> lines)
    {
        foreach (var c in lines)
            if (SaysEnd(c)) return (WeatherEnd)Math.Min(c.Arg(5) / Hundreds, (int)WeatherEnd.GoesOn);
        return null;
    }

    private bool SaysEnd(EventCommand c) => Made > 0 && Sets(c, Made) && c.Arg(5) >= Hundreds;

    private static bool Sets(EventCommand c, int variable) => c.SetsVariableToNumber && c.Arg(1) == variable;

    private bool TakesArea(EventCommand c) => c.CopiedVariable == Area && c.Arg(1) == _now;

    private bool Notes(EventCommand c) => Sets(c, Area) || Made > 0 && Sets(c, Made);

    internal bool Notes(EventCommand[] step) => Array.TrueForAll(step, Notes);

    internal static GameWeather Track(NewRecords records, WeatherEffect? chosen = null)
    {
        var weather = Start(records);
        weather.Follow(records, chosen);
        return In(records.Database)!;
    }

    internal static void KeepTracking(NewRecords records, WeatherEffect? chosen = null)
    {
        if (In(records.Database) is { Area: > 0 } weather) weather.Follow(records, chosen);
    }

    private void Follow(NewRecords records, WeatherEffect? chosen)
    {
        var system = new EffectSystem(_db);
        var effects = EffectsIn(system).ConvertAll(effect => effect.CommonEvent == chosen?.CommonEvent ? chosen.Value : effect);
        var weather = effects.Count > 0 && Made == 0 ? WithEffects(records) : this;
        if (weather.Made > 0) weather.Ask(effects);
        foreach (int id in _db.CommonEvents.Keys.Where(id => id != _event).ToList())
        {
            var list = _db.Commands(id);
            if (!Array.Exists(list, c => c.Code == Cmd.Weather || weather.SaysEnd(c))) continue;
            var made = weather.Beside(list, effects.Find(effect => effect.CommonEvent == id), Ends(system, effects, list));
            if (!CommandEdit.Same(list, made)) _db.SetCommands(id, made);
        }
        var ending = weather.EndingPages(system, effects, records.Uses);
        foreach (var (map, at, number) in records.Weathers.Where(use => use.At.Map > 0 && weather.Lacks(use, ending.Contains(PageOf(use.At)))).Select(use => PageOf(use.At)).Distinct().ToList())
        {
            if (records.On(map) is not { } change || change.Map.Events.GetValueOrDefault(at) is not { } ev || ev.Page(number) is not { } page) continue;
            change.Edit(ev);
            page.Commands = weather.Beside(page.Commands, default, ending.Contains((map, at, number)));
        }
    }

    private static List<WeatherEffect> EffectsIn(EffectSystem system) => [.. system.Effects.Select(effect => new EffectDetails(system, effect).WeatherEffect).OfType<WeatherEffect>()];

    private static bool Ends(EffectSystem system, List<WeatherEffect> effects, EventCommand[] list) =>
        system.Does(list, c => effects.Exists(effect => EffectParts.Switches(c, effect.Equipped, on: false)));

    private static (int Map, int Event, int Page) PageOf(CommandPlace at) => (at.Map, at.Event, at.Page);

    private HashSet<(int, int, int)> EndingPages(EffectSystem system, List<WeatherEffect> effects, Func<DbSection, int, IEnumerable<Use>> uses) =>
    [
        .. effects.SelectMany(effect => uses(DbSections.Switches, effect.Equipped)).Where(use => use is { Kind: UseKind.Write, Op: 1 }).Select(use => PageOf(use.At)),
        .. system.Enders.Append(SharedEvent.Unequip.In(_db)).SelectMany(id => uses(DbSections.CommonEvents, id)).Select(use => PageOf(use.At)),
    ];

    private bool Lacks(WeatherUse use, bool ends) =>
        !use.Beside.Contains(new Need(NeedKind.Variable, Area, 0, use.Weather.Code)) || ends && Made > 0 && !use.Beside.Contains(new Need(NeedKind.Variable, Made, 0, 0));

    public static List<GameProblem> Unnoticed(EffectSystem system, GameIndex index)
    {
        if (system.Weather is not { Area: > 0 } weather) return [];
        var (db, effects) = (system.Database, EffectsIn(system));
        var ending = weather.EndingPages(system, effects, index.Uses);
        bool Ending(CommandPlace at) => at.InCommonEvent ? Ends(system, effects, db.Commands(at.Event)) : ending.Contains(PageOf(at));
        bool Own(CommandPlace at) => at.InCommonEvent && (at.Event == weather._event || effects.Exists(effect => effect.CommonEvent == at.Event));
        string what = $"Events that react to the weather don't notice it, because the variable \"{db.VariableName(weather.Area)}\" isn't set after it. To fix it, open the command and click OK.";
        return [.. index.Weathers.Where(use => !Own(use.At) && weather.Lacks(use, Ending(use.At))).Select(use => new GameProblem(ProblemKind.UnnoticedWeather, _ => what, use.At))];
    }

    public static (EventCommand[] List, int Line, int Last) Kept(EffectSystem system, EventCommand[] list, int line)
    {
        if (system.Weather is not { Area: > 0 } weather || Array.Exists(list, weather.TakesArea)) return (list, line, line);
        var effects = EffectsIn(system);
        var parts = EffectParts.Of(list);
        var own = parts != null ? effects.Find(effect => effect.Equipped == parts.Equipped.OnSwitch) : default;
        bool ends = Ends(system, effects, list);
        var (command, made) = (list[line], weather.Beside(list, own, ends));
        if (own.CommonEvent > 0 && parts!.Equipping.Holds(line) && !CommandEdit.Same(made, list))
            made = weather.Beside(list, own with { Does = own.Does with { Weather = Weather.Of(command) } }, ends);
        int at = Array.IndexOf(made, command), last = at;
        while (last + 1 < made.Length && weather.Notes(made[last + 1])) last++;
        return (made, at, last);
    }

    private EventCommand[] Beside(EventCommand[] list, WeatherEffect effect, bool ends)
    {
        list = Array.FindAll(list, c => !SaysEnd(c));
        var parts = effect.CommonEvent > 0 ? EffectParts.Of(list) : null;
        var made = new List<EventCommand>(list.Length + 2);
        int at = 0;
        void Set(int variable, int number, int depth)
        {
            var to = new CommandWriter(_db);
            to.Set(variable, number);
            made.Add(to.Lines[0].Moved(depth));
        }
        void Skip()
        {
            while (at < list.Length && Notes(list[at])) at++;
        }
        while (at < list.Length)
        {
            if (parts?.Unequipping is { } off && at == off.From) Set(Made, Made100(effect.Does.Unequipped, effect.Does.Weather.Code), off.Depth);
            var c = list[at++];
            made.Add(c);
            if (c.Code != Cmd.Weather || parts?.Unequipping?.Holds(at - 1) == true) continue;
            Skip();
            int code = Weather.Of(c).Code;
            if (parts?.Equipping.Holds(at - 1) == true) Set(Made, Made100(effect.Does.Switched, code), c.Indent);
            else
            {
                Set(Area, code, c.Indent);
                if (ends && Made > 0) Set(Made, 0, c.Indent);
            }
        }
        return [.. made];
    }

    private GameWeather WithEffects(NewRecords records)
    {
        int made = records.OwnVariable("Weather from an effect"), map = records.OwnVariable("Map the weather stays on"), copies = Array.FindIndex(_list, c => c.CopiedVariable == Area);
        var to = new CommandWriter(_db);
        void Take(int from) => to.Set(_now, Operand.Variable(from));
        void Map(int variable) => to.Set(variable, Operand.Of(MapEvent.Player, Operand.MapId));
        void Stop() => to.Set(made, 0);
        to.If(Test.AtLeast(made, 1), () =>
        {
            to.Note("The first digit says how an effect's weather ends:", "1 clears up, 2 the original weather returns,", "3 goes on until the player leaves, 4 goes on");
            to.Set(_now, 0);
            to.If(Test.Is(_now, 1), () => Map(map), () =>
            {
                to.If(Test.AtMost(made, Made100(WeatherEnd.ClearsUp, Hundreds - 1)), () => to.Set(Area, 0));
                to.If(Test.AtLeast(made, Made100(WeatherEnd.GoesOn, 0)), () =>
                {
                    to.Set(Area, Operand.Variable(made));
                    to.Remainder(Area, Hundreds);
                    Stop();
                });
                to.If(Test.AtMost(made, Made100(WeatherEnd.Returns, Hundreds - 1)), Stop);
                Map(_now);
                to.If(Test.Differs(_now, map), Stop);
            });
            Take(Area);
            to.If(Test.AtLeast(made, 1), () =>
            {
                Take(made);
                to.Remainder(_now, Hundreds);
            });
            Show(to, records.KnownWeather);
        }, () => Take(Area));
        _db.SetCommands(_event, [.. _list[..copies], .. to.Lines.Select(c => c.Moved(_list[copies].Indent)), .. _list[(copies + 1)..]]);
        return In(_db)!;
    }

    private void Show(CommandWriter to, KnownWeather known)
    {
        foreach (int type in Weather.Types(_db.Is2003))
            foreach (var weather in type == Weather.None.Type ? [Weather.None] : Enumerable.Range(0, Weather.Powers).Select(power => new Weather(type, power)))
                to.If(Test.Is(_now, weather.Code), () =>
                {
                    to.SetWeather(weather);
                    known.Set(to, type);
                });
    }

    private void Ask(List<WeatherEffect> effects)
    {
        int from = Array.FindIndex(_list, c => c.Indent == 1 && Sets(c, _now)) + 1, end = Array.FindIndex(_list, from, c => c.Indent == 1 && Test.Of(c) == Test.Is(_now, 1));
        if (from == 0 || end < 0) return;
        var to = new CommandWriter(_db);
        foreach (var step in new CommandPart(from, end, 1).Steps(_list))
            if (!(Test.Of(_list[step.From])?.OnSwitch > 0 && CommandPart.Of(_list, step.From) is (var then, null) && then.In(_list) is [var only] && Sets(only, _now))) to.Add([.. step.In(_list).ToArray().Select(c => c.Moved(-1))]);
        foreach (var effect in effects) to.If(Test.On(effect.Equipped), () => to.Set(_now, 1));
        EventCommand[] made = [.. _list[..from], .. to.Lines.Select(c => c.Moved(1)), .. _list[end..]];
        if (!CommandEdit.Same(_list, made)) _db.SetCommands(_event, made);
    }
}
