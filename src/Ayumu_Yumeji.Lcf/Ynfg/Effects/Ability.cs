namespace Ayumu_Yumeji.Lcf;

public enum Ability { None, Kill, Call, Scare, Stop, Hide, Fit }

public sealed class Abilities
{
    private const int Moment = 10, FewestPages = 10, LeastShare = 20;
    private static readonly string[] Names =
        ["", "NPCs can be killed", "NPCs are called", "NPCs are scared", "NPCs are stopped", "Player is invisible", "Player fits through gaps"];

    private readonly Database _db;
    private readonly HashSet<int> _equipped;
    private readonly int[] _learned, _named;

    internal Abilities(Database db, GameIndex? index, HashSet<int> equipped, IEnumerable<int> turnedOn)
    {
        (_db, _equipped, _learned, _named) = (db, equipped, new int[Names.Length], [0, .. Names.Skip(1).Select(name => db.Find(DbSections.Switches, name))]);
        if (index == null) return;
        var most = new int[Names.Length];
        foreach (int id in equipped.Concat(turnedOn))
        {
            var pages = new int[Names.Length];
            foreach (var use in index.Switches.GetValueOrDefault(id) ?? [])
                if (use.Kind == UseKind.PageCondition && use.At.Map > 0) pages[use.Op]++;
            int reacting = pages.Sum() - pages[0], ability = Array.IndexOf(pages, pages.Skip(1).Max(), 1);
            if (pages[ability] * 2 > reacting && pages[ability] > most[ability]) (most[ability], _learned[ability]) = (pages[ability], id);
        }
        for (int i = 0; i < most.Length; i++)
            if (most[i] < Math.Max(FewestPages, most.Max() / LeastShare)) _learned[i] = 0;
    }

    private Abilities(Abilities of, Database db) => (_db, _equipped, _learned, _named) = (db, of._equipped, of._learned, [.. of._named]);

    internal Abilities On(Database db) => db == _db ? this : new(this, db);

    public bool Learned => Array.Exists(_learned, id => id > 0);

    public static int UsualTime(Ability ability) => ability is Ability.Call or Ability.Scare ? Moment : 0;

    private int Named(NewRecords records, Ability ability) => _named[(int)ability] = records.SharedSwitch(Names[(int)ability]);

    public int[] Known(Ability ability) => [.. new[] { _learned[(int)ability], _named[(int)ability] }.Where(id => id > 0).Distinct()];

    internal int[] Needed(NewRecords records, Ability ability) => Known(ability) is { Length: > 0 } known ? known : [Named(records, ability)];

    public Test Active(NewRecords records, Ability ability) => Test.On(Needed(records, ability)[0]);

    internal int For(NewRecords records, Ability ability) =>
        _named[(int)ability] == 0 && _learned[(int)ability] is > 0 and var known && !_equipped.Contains(known) ? known : Named(records, ability);

    public Ability Of(int id) =>
        id == 0 ? Ability.None : (Ability)Math.Max(0, Array.IndexOf(_learned, id) is > 0 and var learned ? learned : Array.IndexOf(Names, _db.SwitchName(id), 1));

    internal Ability Of(EventCommand c) => c.Code == Cmd.Switch && c.Arg(0) == 0 ? Of(c.Arg(1)) : Ability.None;
}
