namespace Ayumu_Yumeji.Lcf;

public sealed class EffectCounter
{
    internal const string Counted = "Effects counted";
    private const int Second = 10;

    public static readonly EffectCounter Found = new("found", lasts: true), Held = new("held", lasts: false);
    internal static readonly EffectCounter[] All = [Found, Held];

    private readonly SharedEvent _event;
    private readonly bool _lasts;

    private EffectCounter(string what, bool lasts)
    {
        (_event, _lasts) = (new($"Count {what} effects", $"Counts {what} effects. New ones are added here.", EventPage.Parallel), lasts);
        Names = (_event.Name, $"Effects {what}", $"Every effect {what}");
    }

    internal (string Event, string Number, string Every) Names { get; }

    private sealed record Place(int Event, EventCommand[] List, int Stores, int Tells)
    {
        public int Number => List[Stores].Arg(1);
        public int Counted => List[Stores].CopiedVariable;
        public int Every => List[Tells + 1].Arg(1);

        public int Effects => List.Count(c => c is { Code: Cmd.Variable, Indent: 1 } && c.Arg(1) == Counted && c.Arg(3) == 1);

        public bool AsksForAll => Test.Of(List[Tells])!.Value.B == Math.Max(1, Effects);

        public bool Has(int[] items) => Array.FindIndex(List, 0, Stores, c => Test.Of(c)?.Item is > 0 and var item && items.Contains(item)) >= 0;
    }

    private Place? In(Database db) =>
        (from common in _event.Named(db)
         let list = common.Commands
         let stores = Array.FindIndex(list, c => c is { Indent: 0, CopiedVariable: > 0 })
         where stores >= 0
         from tells in Enumerable.Range(stores, list.Length - stores - 1)
         where Test.Of(list[tells])?.Least?.Variable == list[stores].Arg(1) && list[tells + 1].Code == Cmd.Switch
         select new Place(common.Id, list, stores, tells))
        .OrderByDescending(place => db.SwitchName(place.Every) == Names.Every).ThenByDescending(place => place.AsksForAll).FirstOrDefault();

    internal bool Counts(Database db) => In(db) != null;

    internal bool Counts(Database db, int[] items) => In(db)?.Has(items) == true;

    internal static (EffectCounter Counter, int? Least)? Asked(Database db, Test test)
    {
        foreach (var counter in All)
            if (counter.In(db) is { } place)
                if (test == Test.On(place.Every)) return (counter, null);
                else if (test.Least is var (variable, least) && variable == place.Number) return (counter, least);
        return null;
    }

    public static IEnumerable<int> EventsIn(Database db) => All.Select(counter => counter.In(db)?.Event ?? 0).Where(id => id > 0);

    public Test Every(NewRecords records) => Test.On(Counting(records).Every);

    public Test AtLeast(NewRecords records, int least) => Test.AtLeast(Counting(records).Number, least);

    private Place Counting(NewRecords records)
    {
        if (!Counts(records.Database)) Start(records);
        Add(records, new EffectSystem(records.Database).Single.Select(effect => effect.Items));
        return In(records.Database)!;
    }

    private void Start(NewRecords records)
    {
        int number = records.SharedVariable(Names.Number), every = records.SharedSwitch(Names.Every), counted = records.SharedVariable(Counted);
        var to = new CommandWriter(records.Database);
        to.Set(counted, 0);
        to.Set(number, Operand.Variable(counted));
        to.If(Test.AtLeast(number, 1), () => to.Turn(every, true), _lasts ? null : () => to.Turn(every, false));
        to.Wait(Second);
        _event.Make(records, to.Lines);
    }

    internal void Add(NewRecords records, params IEnumerable<int[]> effects)
    {
        var db = records.Database;
        if (In(db) is not { } place) return;
        int[][] missing = [.. effects.Where(items => !place.Has(items))];
        if (missing.Length == 0) return;
        var to = new CommandWriter(db);
        foreach (int[] items in missing) Count(to, records, items, place.Counted);
        if (place.AsksForAll) db.SetCommand(place.Event, place.Tells, place.List[place.Tells].With(Test.AtLeast(place.Number, place.Effects + missing.Length).Args(otherwise: !_lasts)));
        db.SetCommands(place.Event, CommandEdit.InsertAt(db.Commands(place.Event), place.Stores, 0, to.Lines));
    }

    private void Count(CommandWriter to, NewRecords records, int[] items, int counted)
    {
        void One() => to.Raise(counted, 1);
        if (!_lasts)
        {
            WhileHeld(to, items, One);
            return;
        }
        int found = FoundSwitch(records, items);
        WhileHeld(to, items, () => to.Turn(found, true));
        to.If(Test.On(found), One);
    }

    private static void WhileHeld(CommandWriter to, int[] items, Action then) =>
        to.If(Test.Has(items[0]), then, items.Length == 1 ? null : () => WhileHeld(to, items[1..], then));

    internal static string FoundName(Database db, int[] items)
    {
        string name = db.ItemName(items[0]);
        bool twin = db.Items.Values.Any(other => other.Id < items[0] && other.Name == name && !items.Contains(other.Id));
        return $"{name}{(twin ? $" ({items[0]:0000})" : "")} found";
    }

    internal static int FoundSwitch(NewRecords records, int[] items) => records.SharedSwitch(FoundName(records.Database, items));
}
