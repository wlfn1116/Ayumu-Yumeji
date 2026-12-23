namespace Ayumu_Yumeji.Lcf;

public sealed class NumberAllocator
{
    private readonly HashSet<int> _variables = [];

    public int Variable(Database db, GameIndex index, IEnumerable<Map> unsaved, NumberRange? range = null) => Free(db, switches: false, index, unsaved, range, _variables);

    public void UseVariable(int id) => _variables.Add(id);

    public static int Free(Database db, bool switches, GameIndex index, IEnumerable<Map> unsaved, NumberRange? range, params IEnumerable<int> given)
    {
        string[] names = switches ? db.SwitchNames : db.VariableNames;
        var live = GameIndex.Of(unsaved, db.CommonEvents, db.Encoding, db.Is2003, db.Raw.Get(DbSections.Troops.Chunk));
        HashSet<int> taken = [.. Used(index, db, switches), .. Used(live, db, switches), .. given];
        bool Open(int id) => names.At(id, "").Length == 0 && !taken.Contains(id);
        if (range?.Of(switches) is var (from, to))
            for (int own = Math.Max(1, from); own <= to; own++)
                if (Open(own)) return own;
        int free = 1;
        while (!Open(free)) free++;
        return free;
    }

    internal static HashSet<int> Used(GameIndex index, DatabaseLists db, bool switches)
    {
        var taken = new HashSet<int>(switches ? index.Switches.Keys : index.Variables.Keys);
        if (switches) taken.UnionWith(RecordUses.Switches(db).Select(use => use.Switch));
        foreach (var range in switches ? index.SwitchRanges : index.VariableRanges) AddRange(taken, range.First, range.Last);
        Pointed(index, taken, Math.Max(switches ? db.SwitchCount : db.VariableCount, taken.Count > 0 ? taken.Max() : 0));
        return taken;
    }

    private static void Pointed(GameIndex index, HashSet<int> taken, int reach)
    {
        var pointers = new HashSet<int>();
        foreach (var (variable, uses) in index.Variables)
            if (uses.Exists(use => use.Kind == UseKind.Pointer)) pointers.Add(variable);
        if (pointers.Count == 0) return;
        foreach (var a in index.Assignments)
        {
            if (a.ByPointer || a.Op != 0 || a.Operand is not (0 or 3)) continue;
            int first = Math.Min(a.First, a.Last), last = Math.Max(a.First, a.Last);
            bool points = false;
            if ((long)last - first < 1000)
                for (int variable = first; !points && variable <= last; variable++) points = pointers.Contains(variable);
            else points = pointers.Any(p => first <= p && p <= last);
            if (!points) continue;
            int low = Math.Min(a.X, a.Operand == 3 ? a.Y : a.X), high = Math.Max(a.X, a.Operand == 3 ? a.Y : a.X);
            if (low <= reach) AddRange(taken, low, Math.Min(high, reach));
        }
    }

    private static void AddRange(HashSet<int> taken, int from, int to)
    {
        if (from > to) (from, to) = (to, from);
        from = Math.Max(from, 1);
        to = Math.Min(to, from + 100_000);
        for (int id = from; id <= to; id++) taken.Add(id);
    }
}
