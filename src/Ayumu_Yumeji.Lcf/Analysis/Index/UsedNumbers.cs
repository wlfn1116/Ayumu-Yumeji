namespace Ayumu_Yumeji.Lcf;

internal static class UsedNumbers
{
    public static HashSet<int> Of(GameIndex index, DatabaseLists db, bool switches, int from = 0, int to = int.MaxValue)
    {
        var taken = new HashSet<int>(switches ? index.Switches.Keys : index.Variables.Keys);
        if (switches) taken.UnionWith(RecordUses.Switches(db).Select(use => use.Switch));
        foreach (var range in switches ? index.SwitchRanges : index.VariableRanges)
            if (!NumberRange.Crosses(range.First, range.Last, from, to)) AddRange(taken, range.First, range.Last);
        Pointed(index, taken, Math.Max(switches ? db.SwitchCount : db.VariableCount, taken.Count > 0 ? taken.Max() : 0), from, to);
        return taken;
    }

    private static void Pointed(GameIndex index, HashSet<int> taken, int reach, int from, int to)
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
            if (low <= reach && !NumberRange.Crosses(low, high, from, to)) AddRange(taken, low, Math.Min(high, reach));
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
