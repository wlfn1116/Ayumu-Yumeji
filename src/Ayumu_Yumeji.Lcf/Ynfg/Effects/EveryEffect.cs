namespace Ayumu_Yumeji.Lcf;

public static class EveryEffect
{
    internal const string Count = "Count effects", Every = "Every effect found", FoundSoFar = "Effects found", Counted = "Effects counted";
    internal static readonly string[] Names = [Count, Every, FoundSoFar, Counted];
    private const int Second = 10;

    private readonly record struct Counter(int Keeps, int Tells, int Effects, int Counted, int Found, int All)
    {
        public static Counter? Of(Database db, EventCommand[] list)
        {
            int keeps = Array.FindIndex(list, c => Test.Of(c)?.AboveVariable != null);
            if (keeps < 0 || Test.Of(list[keeps])?.AboveVariable is not var (counted, found)) return null;
            int starts = Array.FindLastIndex(list, keeps, c => c.SetsVariableToNumber && c.Arg(1) == counted && c.Arg(5) == 0);
            int effects = list[(starts + 1)..keeps].Count(c => c.Indent == 0 && Test.Of(c)?.Item > 0);
            if (starts < 0 || effects == 0 && starts < keeps - 1) return null;
            int Rank(int line)
            {
                if (Test.Of(list[line])?.Least is not var (variable, least) || variable != found) return 0;
                if (list.ElementAtOrDefault(line + 1) is not { Code: Cmd.Switch } turns || turns.Arg(3) != 0) return 0;
                return db.SwitchName(turns.Arg(1)) == Every ? int.MaxValue : least == Math.Max(1, effects) ? int.MaxValue - 1 : least;
            }
            int tells = Enumerable.Range(0, list.Length).MaxBy(Rank);
            return Rank(tells) > 0 ? new Counter(keeps, tells, effects, counted, found, list[tells + 1].Arg(1)) : null;
        }
    }

    public static Test Found(NewRecords records) => Test.On(Counting(records).All);

    public static Test Found(NewRecords records, int least) => Test.AtLeast(Counting(records).Found, least);

    internal static int CountingIn(Database db)
    {
        db.Refresh();
        return db.CommonEvents.Values.FirstOrDefault(common => common.Trigger == EventPage.Parallel && Counter.Of(db, common.Commands) != null)?.Id ?? 0;
    }

    private static Counter Counting(NewRecords records)
    {
        var db = records.Database;
        int id = CountingIn(db) is > 0 and var known ? known : StartCounting(records);
        CountToo(db, id, Effects.Find(db).Select(effect => effect.Items));
        return Counter.Of(db, db.Commands(id))!.Value;
    }

    private static int StartCounting(NewRecords records)
    {
        int found = records.SharedVariable(FoundSoFar), every = records.SharedSwitch(Every), counted = records.SharedVariable(Counted);
        var to = new CommandWriter(records.Database);
        to.Note("Counts the found effects. New ones are added here.");
        to.Set(counted, 0);
        to.If(Test.Above(counted, Operand.Variable(found)), () => to.Set(found, Operand.Variable(counted)));
        to.If(Test.AtLeast(found, 1), () => to.Turn(every, true));
        to.Wait(Second);
        return records.CommonEvent(Count, EventPage.Parallel, 0, to.Commands);
    }

    private static void CountToo(Database db, int counting, IEnumerable<int[]> effects)
    {
        var list = db.Commands(counting);
        foreach (int[] items in effects)
        {
            var counter = Counter.Of(db, list)!.Value;
            if (Array.Exists(list[..counter.Keeps], c => Test.Of(c)?.Item is > 0 and var item && items.Contains(item))) continue;
            var tells = list[counter.Tells];
            if (Test.Of(tells)?.Least?.Value == Math.Max(1, counter.Effects))
                list = [.. list[..counter.Tells], tells.With(Test.AtLeast(counter.Found, counter.Effects + 1).Args(otherwise: tells.Arg(5) != 0)), .. list[(counter.Tells + 1)..]];
            var to = new CommandWriter(db);
            CountOne(to, items, counter.Counted);
            list = CommandEdit.InsertAt(list, counter.Keeps, 0, to.Lines);
        }
        if (list != db.Commands(counting)) db.SetCommands(counting, list);
    }

    private static void CountOne(CommandWriter to, int[] items, int counted) =>
        to.If(Test.Has(items[0]), () => to.Raise(counted, 1), items.Length == 1 ? null : () => CountOne(to, items[1..], counted));

    internal static int Losing(NewRecords records)
    {
        int id = SharedEvent.Lose.Of(records);
        LoseToo(records.Database, id, Effects.Find(records.Database).SelectMany(effect => effect.Items));
        return id;
    }

    private static void LoseToo(Database db, int losing, IEnumerable<int> items)
    {
        var to = new CommandWriter(db);
        foreach (int item in items)
            if (!Array.Exists(db.Commands(losing), c => c.TakenItem == item)) to.Take(item);
        if (to.Count > 0) db.AddCommands(losing, to.Lines);
    }

    internal static void Add(Database db, int[] items)
    {
        if (SharedEvent.Lose.In(db) is > 0 and var losing) LoseToo(db, losing, items);
        if (CountingIn(db) is > 0 and var counting) CountToo(db, counting, [items]);
    }
}
