namespace Ayumu_Yumeji.Lcf;

public enum ProblemGroup { Broken, ProbablyBroken, MayBeIntentional }

public enum ProblemKind
{
    MissingMap, OffMap, MissingFile,
    DeadEnd, Blocked, LandsOnTeleport, UnnoticedWeather,
    OneWay, BlockedChangeable, UnusedSwitch, UnusedVariable, BreakLoop,
}

public readonly record struct GameProblem(ProblemKind Kind, Func<Func<int, string>, string> What, CommandPlace? At = null, int Switch = 0, int Variable = 0, string Where = "");

public static class GameProblems
{
    private static readonly string[] KindNames =
    [
        "Teleport to a missing map", "Teleport off the map", "Missing file",
        "Dead end", "Teleport onto a blocked square", "Teleport onto an Event touch teleport", "Weather that isn't noticed",
        "One-way teleport", "Teleport onto a blocked square", "Unused switch", "Unused variable", "Break loop jumps elsewhere",
    ];

    private static readonly string[] KindKeys =
    [
        "missing_map", "off_map", "missing_file", "dead_end", "blocked", "lands_on_teleport", "unnoticed_weather",
        "one_way", "blocked_changeable", "unused_switch", "unused_variable", "break_loop",
    ];

    private static readonly string[] GroupNames = ["Broken", "Probably broken", "May be intentional"];

    public static string Name(ProblemKind kind) => KindNames[(int)kind];

    public static string Key(ProblemKind kind) => KindKeys[(int)kind];

    public static string Name(ProblemGroup group) => GroupNames[(int)group];

    public static ProblemGroup Group(ProblemKind kind) => kind switch
    {
        ProblemKind.MissingMap or ProblemKind.OffMap or ProblemKind.MissingFile => ProblemGroup.Broken,
        ProblemKind.DeadEnd or ProblemKind.Blocked or ProblemKind.LandsOnTeleport or ProblemKind.UnnoticedWeather or ProblemKind.BreakLoop => ProblemGroup.ProbablyBroken,
        _ => ProblemGroup.MayBeIntentional,
    };

    public static List<GameProblem> Find(GameSnapshot game, GameIndex index, MapGraph? graph, IEnumerable<int> debugRooms, bool maniacLoops,
                                         IEnumerable<GameProblem>? weather = null, CancellationToken cancel = default)
    {
        List<GameProblem> problems = [.. weather ?? []];
        foreach (var (at, exit) in index.LoopBreaks)
            if (exit.Misses(maniacLoops)) problems.Add(new GameProblem(ProblemKind.BreakLoop, _ => CommandRules.BreakText(exit, maniacLoops), at));
        Teleports(game, index, graph ?? MapGraph.Build(game, index, cancel), debugRooms, problems, cancel);
        cancel.ThrowIfCancellationRequested();
        MissingFiles(game, problems, cancel);
        Unused(game, index, problems);
        return [.. problems.OrderBy(problem => problem.Kind)];
    }

    private readonly record struct LinkResult(GameProblem? Early, GameProblem? Landing, bool Stuck, (ArrivalChange Kind, string Who)? Own, (ArrivalChange Kind, string Who)? There);

    private static void Teleports(GameSnapshot game, GameIndex index, MapGraph graph, IEnumerable<int> debugRooms, List<GameProblem> problems, CancellationToken cancel)
    {
        var wayBack = new WayBack(game, index, graph, debugRooms, id => LcfIO.Readable(() => game.LoadMap(id)));
        var arrivals = new Arrivals(game);
        var links = index.Links;
        var results = new LinkResult[links.Count];
        var firstOfPair = new bool[links.Count];
        var oneWay = new HashSet<(int, int)>();
        var arriving = new List<int>();
        for (int i = 0; i < links.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var link = links[i];
            if (!game.MapFiles.ContainsKey(link.ToMap))
            {
                string gone = game.Tree.Maps.TryGetValue(link.ToMap, out var node) && node.Type == 1 ? "has no file" : "doesn't exist";
                results[i] = new LinkResult(new GameProblem(ProblemKind.MissingMap, _ => $"Leads to map {link.ToMap:0000}, which {gone}.", link.At), null, false, null, null);
                continue;
            }
            if (index.MapSizes.TryGetValue(link.ToMap, out var size) && (link.ToX < 0 || link.ToY < 0 || link.ToX >= size.Width || link.ToY >= size.Height))
            {
                results[i] = new LinkResult(new GameProblem(ProblemKind.OffMap, label => $"Leads to ({link.ToX}, {link.ToY}), outside {label(link.ToMap)} ({size.Width} x {size.Height}).", link.At), null, false, null, null);
                continue;
            }
            arriving.Add(i);
            firstOfPair[i] = link.At.Map > 0 && link.ToMap != link.At.Map && oneWay.Add((link.At.Map, link.ToMap));
        }

        void Arrive(int[] group, MapReader maps)
        {
            if (LcfIO.Readable(() => maps.Read(links[group[0]].ToMap)) is not { } target) return;
            bool known = game.Database.Chipsets.TryGetValue(target.ChipsetId, out var chipset);
            var surface = known ? arrivals.SurfaceOf(target, chipset!) : null;
            foreach (int i in group)
            {
                var link = links[i];
                bool stuck = surface != null && link.ToX < target.Width && link.ToY < target.Height && arrivals.Stuck(target, chipset!, surface, link.ToX, link.ToY);
                GameProblem? landing = target.Events.Values.FirstOrDefault(e => (e.X, e.Y) == (link.ToX, link.ToY) &&
                        e.Pages.Any(p => p.Trigger == 2 && p.Commands.Any(c => c.PartyTarget != null || c.PartyMapVariable > 0))) is { Id: var there }
                    ? new GameProblem(ProblemKind.LandsOnTeleport, label => $"Lands on EV{there:0000} of {label(link.ToMap)}, which teleports the player again right away.", link.At)
                    : null;
                results[i] = new LinkResult(null, landing, stuck, null, stuck ? arrivals.There(target, link) : null);
            }
        }

        void Leave(int[] group, MapReader maps)
        {
            var source = links[group[0]].At.Map is > 0 and int from ? LcfIO.Readable(() => maps.Read(from)) : null;
            foreach (int i in group) results[i] = results[i] with { Own = arrivals.Own(links[i], source) };
        }

        Each(game, arriving.GroupBy(i => links[i].ToMap).OrderBy(group => group.Key).Select(group => group.ToArray()), Arrive, cancel);
        Each(game, arriving.Where(i => results[i].Stuck).GroupBy(i => links[i].At.Map).OrderBy(group => group.Key).Select(group => group.ToArray()), Leave, cancel);

        for (int i = 0; i < links.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var (link, result) = (links[i], results[i]);
            if (result.Early is { } early) problems.Add(early);
            if (result.Stuck) problems.Add(Blocked(link, result.Own ?? result.There ?? arrivals.Anywhere()));
            if (result.Landing is { } landing) problems.Add(landing);
            if (firstOfPair[i] && wayBack.Judge(link.At.Map, link.ToMap) is { } judged) problems.Add(new GameProblem(judged.Kind, judged.What, link.At));
        }
    }

    private static void Each(GameSnapshot game, IEnumerable<int[]> groups, Action<int[], MapReader> work, CancellationToken cancel) =>
        Parallel.ForEach(groups, Workers.Options(cancel), () => new MapReader(game), (group, _, maps) =>
        {
            Workers.Enter(cancel);
            try { work(group, maps); }
            finally { Workers.Leave(); }
            return maps;
        }, _ => { });

    private static GameProblem Blocked(MapLink link, (ArrivalChange Kind, string Who)? changed)
    {
        string place = $"({link.ToX}, {link.ToY})";
        if (changed is not { } change)
            return new GameProblem(ProblemKind.Blocked, label => $"Leads to {place} on {label(link.ToMap)}, a blocked square.", link.At);
        string then = change.Kind switch
        {
            ArrivalChange.Moves => $"{change.Who} can move the player",
            _ => $"{change.Who} can change the map's tiles",
        };
        return new GameProblem(ProblemKind.BlockedChangeable, label => $"Leads to {place} on {label(link.ToMap)}, a blocked square, but {then}.", link.At);
    }

    private static void MissingFiles(GameSnapshot game, List<GameProblem> problems, CancellationToken cancel)
    {
        var files = new Dictionary<(string Folder, ResourceKind Kind), HashSet<string>>();
        var missing = new Dictionary<(string Folder, string Name), FileUses>(FileKey.Comparer);
        var named = ResourceUses.InMaps(game, cancel).Values.Concat(ResourceUses.InDatabase(game.Database.Parts, game.Encoding, game.Is2003)
                                                          .Concat(ResourceUses.InTree(game.Tree)).Select(use => new FileUses(use, 1)));
        foreach (var uses in named)
        {
            var (folder, name) = (uses.First.Folder, uses.First.Name);
            if (folder == ResourceUses.FontFolder) continue;
            if (Resources.Place(folder, name) is { } place)
            {
                var kind = (Folder: place.Folder.ToUpperInvariant(), Kind: Resources.KindOf(folder));
                if (!files.TryGetValue(kind, out var names)) files[kind] = names = game.FileNames(place.Folder, kind.Kind);
                if (names.Contains(place.Name)) continue;
            }
            missing[(folder, name)] = missing.TryGetValue((folder, name), out var seen) ? seen with { Count = seen.Count + uses.Count } : uses;
        }
        foreach (var ((folder, name), (first, count)) in missing)
            problems.Add(new GameProblem(ProblemKind.MissingFile, _ => $"{folder}\\{name} is missing" + (count > 1 ? $"; {count} places name it." : "."),
                                         first.At, Where: first.Where));
    }

    private static void Unused(GameSnapshot game, GameIndex index, List<GameProblem> problems)
    {
        var db = game.Database;
        var (switches, variables) = (UsedNumbers.Of(index, db, switches: true), UsedNumbers.Of(index, db, switches: false));
        string unused = $"Has a name, but nothing {(index.Failed.Count > 0 || db.ReadInPart ? "that could be read" : "in the game")} uses it.";
        foreach (int id in Unused(db.SwitchNames, switches)) problems.Add(new GameProblem(ProblemKind.UnusedSwitch, _ => unused, Switch: id));
        foreach (int id in Unused(db.VariableNames, variables)) problems.Add(new GameProblem(ProblemKind.UnusedVariable, _ => unused, Variable: id));
    }

    private static IEnumerable<int> Unused(string[] names, HashSet<int> used)
    {
        for (int id = 1; id < names.Length; id++)
            if (names[id].Length > 0 && !used.Contains(id)) yield return id;
    }
}
