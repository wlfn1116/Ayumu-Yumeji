using System.Collections.Concurrent;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

public sealed record ScanOptions(int DebugSwitch, int DebugItem, IReadOnlySet<int> SkipMaps, IReadOnlySet<int> SkipCommonEvents,
                                 IReadOnlyList<string> SkipEventNames, string VisitActor, string ScratchVariable, string ScratchSwitch)
{
    public static ScanOptions Yume2kki { get; } = new(Yume2kkiGame.Profile.DebugSwitch, Yume2kkiGame.Profile.DebugItem,
        new HashSet<int> { 1, 191 }, new HashSet<int> { 62, 63 }, ["EDIT INFO", "◆説明", "後方互換"], "マップ到達", "便利変数", "便利スイッチ");

    public bool Skips(CommonEvent ce) => SkipCommonEvents.Contains(ce.Id) || (ce.UsesSwitch && ce.Trigger != 5 && ce.SwitchId == DebugSwitch);
}

public sealed record FlagFinding(int Id, string Name, CommandPlace First, bool InPlay, bool AskedElsewhere);

public sealed record ItemFinding(int Id, string Name, CommandPlace First, bool InPlay);

public sealed record EffectFinding(int Item, int AwakeItem, int Switch, int Actor, string Name, CommandPlace First);

public enum VisitKind { Record, Counter }

public sealed record VisitFinding(VisitKind Kind, int Id, int Map, bool InPlay);

public readonly record struct VariableWrite(int Op, int? Number)
{
    public static VariableWrite Of(EventCommand c) => c.Arg(4) != 0 ? new(c.Arg(3), null) : c.Arg(3) == 2 ? new(1, -c.Arg(5)) : new(c.Arg(3), c.Arg(5));

    public bool LeadsTo(int op, int value) => (Op, Number) switch
    {
        (0, { } set) => EventRun.Compare(set, op, value),
        (1, { } by) => op is 0 or 5 ? by != 0 : op is 1 or 3 ? by > 0 : by < 0,
        _ => true,
    };
}

public sealed partial class ProgressScan
{
    public List<FlagFinding> Flags { get; } = [];
    public List<ItemFinding> Items { get; } = [];
    public List<EffectFinding> Effects { get; } = [];
    public List<VisitFinding> Visits { get; } = [];
    public int Recorder { get; private set; }
    public bool Whole { get; private set; } = true;
    public Dictionary<int, CommandPlace> FirstOn { get; } = [];
    public Dictionary<int, CommandPlace> Learned { get; } = [];
    public Dictionary<int, Dictionary<VariableWrite, CommandPlace>> FirstWrites { get; } = [];
    public HashSet<int> Temporary { get; } = [];
    public HashSet<int> Replays { get; } = [];
    public Dictionary<(int Map, int Event), (int X, int Y)> Squares { get; } = [];

    public static ProgressScan Run(GameSnapshot game, ScanOptions options, Action<int, int>? progress = null, CancellationToken cancel = default,
                                   Action<Map>? each = null)
    {
        var db = game.Database;
        var scan = new ProgressScan();
        scan.Recorder = db.Actors.Values.FirstOrDefault(a => a.Name.Contains(options.VisitActor, StringComparison.Ordinal))?.Id ?? 0;
        var table = scan.ReadTable(db, options);
        var mapIds = game.MapFiles.Keys.ToHashSet();
        bool[] scratch = new bool[db.VariableCount + 2];
        for (int id = 1; id <= db.VariableCount; id++) scratch[id] = db.VariableName(id).Contains(options.ScratchVariable, StringComparison.Ordinal);

        var parts = ReadParts(game, options, mapIds, scratch, progress, cancel, each);
        foreach (var part in parts) scan.Take(part);
        var facts = new FactBook(db, parts, scratch);
        var reach = new Reach(game, options, mapIds, table.Seeds);
        reach.Play(facts);
        var uses = new Uses(facts, reach, scan.Recorder);
        scan.FindTemporary(facts.Lists);
        for (int id = 1; id <= db.SwitchCount; id++)
            if (db.SwitchName(id).Contains(options.ScratchSwitch, StringComparison.Ordinal)) scan.Temporary.Add(id);
        scan.FindFlags(db, options, reach, uses);
        scan.FindEffects(db, facts.Pickups);
        scan.FindVisits(game, table, reach, uses);
        return scan;
    }

    private static ConcurrentBag<Part> ReadParts(GameSnapshot game, ScanOptions options, IReadOnlySet<int> mapIds, bool[] scratch, Action<int, int>? progress,
                                                 CancellationToken cancel, Action<Map>? each)
    {
        var travelsBy = TravelVariables(game.Database);
        var parts = new ConcurrentBag<Part>();
        var common = new Part(options, mapIds, travelsBy, scratch);
        foreach (var ce in game.Database.CommonEvents.Values)
            if (!options.Skips(ce)) common.Scan(ce);
        parts.Add(common);

        int[] files = [.. game.MapFiles.Keys.Where(id => !options.SkipMaps.Contains(id)).Order()];
        int done = 0;
        Parallel.ForEach(files, Workers.Options(cancel),
            () => (Part: new Part(options, mapIds, travelsBy, scratch), Maps: new MapReader(game)),
            (id, _, own) =>
            {
                Workers.Enter(cancel);
                try
                {
                    try
                    {
                        var map = own.Maps.Read(id);
                        each?.Invoke(map);
                        own.Part.Scan(id, map);
                    }
                    catch (Exception ex) when (LcfIO.Failed(ex)) { own.Part.Whole = false; }
                    own.Part.End(id, 0);
                    int n = Interlocked.Increment(ref done);
                    if (n % 64 == 0 || n == files.Length) progress?.Invoke(n, files.Length);
                    return own;
                }
                finally { Workers.Leave(); }
            },
            own => parts.Add(own.Part));
        return parts;
    }

    private static Dictionary<int, HashSet<int>> TravelVariables(DatabaseView db)
    {
        var travelsBy = new Dictionary<int, HashSet<int>>();
        for (bool grew = true; grew;)
        {
            grew = false;
            foreach (var ce in db.CommonEvents.Values)
            {
                var written = new HashSet<int>();
                foreach (var c in ce.Commands)
                {
                    if (c.PartyMapVariable is > 0 and int by) Takes(by);
                    else if (c.Code == Cmd.Variable && c.Arg(0) == 0) written.Add(c.Arg(1));
                    else if (c.Code == Cmd.CallEvent && c.Arg(0) == 0 && c.Arg(1) != ce.Id && travelsBy.TryGetValue(c.Arg(1), out var theirs))
                        foreach (int variable in theirs.ToArray()) Takes(variable);
                }

                void Takes(int variable)
                {
                    if (written.Contains(variable)) return;
                    if (!travelsBy.TryGetValue(ce.Id, out var set)) travelsBy[ce.Id] = set = [];
                    grew |= set.Add(variable);
                }
            }
        }
        return travelsBy;
    }

    private void Take(Part part)
    {
        Whole &= part.Whole;
        foreach (var (map, ev, x, y) in part.Squares) Squares[(map, ev)] = (x, y);
        Replays.UnionWith(part.Replays);
        foreach (var (variable, writes) in part.FirstWrites)
            foreach (var (write, at) in writes) Remember(FirstWrites, variable, write, at);
    }

    private static void Remember(Dictionary<int, Dictionary<VariableWrite, CommandPlace>> into, int variable, VariableWrite write, CommandPlace at)
    {
        if (!into.TryGetValue(variable, out var writes)) into[variable] = writes = [];
        writes[write] = writes.TryGetValue(write, out var known) ? Earlier(known, at) : at;
    }

    private void FindFlags(DatabaseView db, ScanOptions options, Reach reach, Uses uses)
    {
        foreach (var (skill, seen) in uses.Learned) Learned[skill] = seen.First;
        foreach (var (id, seen) in uses.Switches.OrderBy(s => s.Key))
        {
            if (seen.Gained == 0) continue;
            FirstOn[id] = seen.First;
            if (seen.Lost == 0 && id != options.DebugSwitch && !Temporary.Contains(id) && !uses.Resets(id))
                Flags.Add(new FlagFinding(id, db.SwitchName(id), seen.First, reach.TurnsOn(id), reach.AskedElsewhere(id, uses.Setters[id])));
        }
        foreach (var (id, seen) in uses.Items.OrderBy(i => i.Key))
            if (seen.Gained > 0 && seen.Lost == 0 && db.Items.ContainsKey(id))
                Items.Add(new ItemFinding(id, db.ItemName(id), seen.First, reach.Obtains(id)));
    }

    private void FindTemporary(IEnumerable<List<Fact>> lists)
    {
        var kept = new HashSet<int>();
        foreach (var page in lists.SelectMany(list => list).Where(f => f.Kind is Kind.SwitchOn or Kind.SwitchOff).GroupBy(f => (f.At.Map, f.At.Event, f.At.Page)))
        {
            var facts = page.ToList();
            foreach (var on in facts.Where(f => f.Kind == Kind.SwitchOn && f.A == f.B))
            {
                if (facts.Any(f => f.Kind == Kind.SwitchOff && f.A <= on.A && on.A <= f.B && f.At.Line > on.At.Line)) Temporary.Add(on.A);
                else kept.Add(on.A);
            }
        }
        Temporary.ExceptWith(kept);
    }

    private static Dictionary<int, int> AwakeForms(DatabaseView db, IReadOnlySet<int> handedOut)
    {
        var swaps = new List<Dictionary<int, int>>();
        foreach (var ce in db.CommonEvents.Values)
        {
            var pairs = new Dictionary<int, int>();
            var commands = ce.Commands;
            for (int i = 0; i < commands.Length; i++)
            {
                var c = commands[i];
                if (c.Code != Cmd.Branch || c.Arg(0) != 4 || c.Arg(2) != 0) continue;
                for (int j = i + 1; j < commands.Length && commands[j].Indent > c.Indent; j++)
                    if (commands[j].Code == Cmd.Item && commands[j].Arg(0) == 0 && commands[j].Arg(1) == 0 && commands[j].Arg(2) != c.Arg(1))
                        pairs[c.Arg(1)] = commands[j].Arg(2);
            }
            if (pairs.Count >= 5) swaps.Add(pairs);
        }
        var awake = new Dictionary<int, int>();
        foreach (var one in swaps)
            foreach (var (from, to) in one)
                if (handedOut.Contains(from) && swaps.Any(other => other != one && other.GetValueOrDefault(to) == from)) awake[from] = to;
        return awake;
    }

    private void FindEffects(DatabaseView db, List<Pickup> pickups)
    {
        var awake = AwakeForms(db, pickups.Select(p => p.Item).ToHashSet());
        foreach (var group in pickups.GroupBy(p => p.Item).OrderBy(g => g.Key))
        {
            var first = group.MinBy(p => p.At, MapsFirst);
            int flag = group.GroupBy(p => p.Switch).MaxBy(g => g.Count())!.Key;
            Effects.Add(new EffectFinding(group.Key, awake.GetValueOrDefault(group.Key), flag, first.Actor, db.ItemName(group.Key), first.At));
        }
    }

    private static readonly Comparer<CommandPlace> MapsFirst = Comparer<CommandPlace>.Create((a, b) => (a.Map <= 0, a).CompareTo((b.Map <= 0, b)));

    private static CommandPlace Earlier(CommandPlace a, CommandPlace b) => MapsFirst.Compare(a, b) <= 0 ? a : b;
}
