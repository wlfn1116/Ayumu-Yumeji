using System.Collections.Concurrent;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    public int MapCount { get; private set; }
    public int EventCount { get; private set; }
    public int CommandCount { get; private set; }
    public List<int> Failed { get; } = [];

    public Dictionary<int, List<Use>> Switches { get; } = [];
    public Dictionary<int, List<Use>> Variables { get; } = [];
    public Dictionary<int, List<Use>> Strings { get; } = [];
    public Dictionary<int, List<Use>> Items { get; } = [];
    public Dictionary<int, List<Use>> Actors { get; } = [];
    public Dictionary<int, List<Use>> Skills { get; } = [];
    public Dictionary<int, List<Use>> States { get; } = [];
    public Dictionary<int, List<Use>> CommonEventCalls { get; } = [];
    public Dictionary<int, List<Use>> CommonEventNames { get; } = [];
    public HashSet<DbSection> ByVariable { get; } = [];
    public List<RangeUse> SwitchRanges { get; } = [];
    public List<RangeUse> VariableRanges { get; } = [];
    public List<RangeUse> StringRanges { get; } = [];
    public List<MapLink> Links { get; } = [];
    public List<PickedCall> PickedCalls { get; } = [];
    public List<LoopBreak> LoopBreaks { get; } = [];
    public List<WeatherUse> Weathers { get; } = [];
    public List<VariableTeleport> VariableTeleports { get; } = [];
    public List<CalledTeleport> CalledTeleports { get; } = [];
    public Guard[] Guards { get; private set; } = [Guard.None];
    public List<Assignment> Assignments { get; } = [];
    public HashSet<int> BattleCalls { get; } = [];
    public HashSet<int> PointMaps { get; } = [];
    public HashSet<int> MapPictures { get; } = [];
    public Dictionary<int, (int Events, int Width, int Height)> MapSizes { get; } = [];
    public Dictionary<int, int> MapChipsets { get; } = [];

    public const int EventName = -1;

    internal TextPart[] TextParts { get; private set; } = [];
    public int CommandTexts { get; private set; }

    private Kept? _kept;
    private bool _common = true;

    internal bool Reads(int map) => map > 0 ? MapSizes.ContainsKey(map) : _common;

    public IEnumerable<(TextEntry Entry, TextPart Part)> FindTexts(Func<int, ReadOnlySpan<byte>, bool> wanted)
    {
        var found = new List<TextEntry>();
        foreach (var part in TextParts)
        {
            part.Find(wanted, found);
            foreach (var entry in found) yield return (entry, part);
            found.Clear();
        }
    }

    private readonly record struct BattleLists(int States, int Elements)
    {
        public static BattleLists Of(DatabaseView db) => new(db.Table(DbSections.States).Count, db.Table(DbSections.Elements).Count);
    }

    private sealed record Shared(Dictionary<int, CommandWrites> Commons, CommandWrites Parallel, Switched[] Switched,
                                 HashSet<int> CallSelf, CommandWrites Every, IReadOnlyDictionary<int, CommonEvent> Events,
                                 ReadOnlyMemory<byte>? Troops, Func<int, Map?> Arrive, AnalysisLimits Limits, bool ManiacLoops, BattleLists Lists)
    {
        public static Shared Of(IReadOnlyDictionary<int, CommonEvent> events, ReadOnlyMemory<byte>? troops, AnalysisLimits limits, Func<int, Map?>? arrive = null,
                                bool maniacLoops = false, BattleLists lists = default)
        {
            var (commons, parallel, switched) = CommandWrites.Summaries(events);
            var callSelf = commons.Where(c => c.Value.MapCalls.Any(call => call.Event == MapEvent.This)).Select(c => c.Key).ToHashSet();
            var every = new CommandWrites();
            every.Add(parallel);
            foreach (var (_, writes) in switched) every.Add(writes);
            return new Shared(commons, parallel, [.. switched.Select(item => new Switched([item.Switch], [item.Writes], item.Writes.MapCalls))], callSelf, every, events,
                              troops, arrive ?? (_ => null), limits, maniacLoops, lists);
        }

        public readonly HashSet<int> Starters = [.. Switched.SelectMany(item => item.Switches)];
        public readonly ConcurrentDictionary<int, CommandWrites?> Arrivals = new();
        public readonly ConcurrentDictionary<int, SwitchChanges> SwitchesBy = new();
        public readonly ConcurrentDictionary<byte[], byte[][]> RouteNames = new(BytesComparer.Instance);
        private CommonEffects? _picking;
        private PageCalls? _started;
        private List<TroopPage>? _battlePages;

        public CommonEffects Picking => _picking ??= new CommonEffects(Events, static c => CommonEffects.Picks(c) ? 1 : 0);

        public PageCalls Started => _started ??= PageCalls.OfCommons(this);

        public List<TroopPage> BattlePages => _battlePages ??= [.. (LcfIO.Readable(() => LcfIO.ReadItems(Troops)) ?? [])
            .SelectMany(troop => (LcfIO.Readable(() => LcfIO.ReadItems(troop.Value.Get(0x0B))) ?? [])
                .Select(page => new TroopPage(troop.Key, page.Key, page.Value, EventCommand.ReadList(page.Value.Get(0x0C)))))];

        public IEnumerable<TroopPage> Fought(EventCommand battle) => BattlePages.Where(page => battle.Arg(0) != 0 || page.Troop == battle.Arg(1));

        public bool Transfers(int common) => Commons.TryGetValue(common, out var writes) && writes.Transfers;
    }

    private sealed record TroopPage(int Troop, int Page, ChunkList Chunks, EventCommand[] Commands);

    public static GameIndex Build(GameSnapshot game, Action<int, int>? progress = null, CancellationToken cancel = default)
    {
        var limits = AnalysisLimits.Current;
        var files = Files(game);
        var shared = SharedOf(game, files, limits);
        int[] ids = [.. game.MapFiles.Keys.Order()];
        var parts = Read(game, ids, true, shared, progress, cancel);
        var slots = new Slot[parts.Length];
        for (int i = 0; i < slots.Length; i++) slots[i] = new Slot(i == 0 ? 0 : ids[i - 1], parts[i], -1);
        return new Assembler(slots, null).Assemble(Basis(game, files, limits));
    }

    public static GameIndex Update(GameSnapshot game, GameIndex? before, IEnumerable<int> changed, Action<int, int>? progress = null, CancellationToken cancel = default)
    {
        var limits = AnalysisLimits.Current;
        var was = before?._kept;
        if (was == null || !was.Holds(game.Database.CommonEvents, game.Database.Troops, game.Encoding, game.Is2003) || !limits.Equals(was.Limits) ||
            game.ManiacLoops != was.ManiacLoops || BattleLists.Of(game.Database) != was.Lists)
            return Build(game, progress, cancel);
        var files = Files(game);
        var touched = new HashSet<int>(changed.Concat(was.Parts.Where(info => info.Failed).Select(info => info.Map)));
        foreach (var (id, file) in files)
            if (!was.Files.TryGetValue(id, out var there) || there != file) touched.Add(id);
        foreach (int id in was.Files.Keys)
            if (!game.MapFiles.ContainsKey(id)) touched.Add(id);
        var again = new HashSet<int>();
        foreach (int id in touched)
            if (game.MapFiles.ContainsKey(id)) again.Add(id);
        foreach (var info in was.Parts)
            if (info.Arrived.Length > 0 && game.MapFiles.ContainsKey(info.Map) && info.Arrived.Any(touched.Contains)) again.Add(info.Map);
        if (again.Count * 4 > game.MapFiles.Count) return Build(game, progress, cancel);

        var shared = SharedOf(game, files, limits);
        var position = new Dictionary<int, int>();
        for (int i = 1; i < was.Parts.Length; i++) position[was.Parts[i].Map] = i;
        int[] ids = [.. game.MapFiles.Keys.Order()];
        var parts = Read(game, [.. ids.Where(again.Contains)], false, shared, again.Count > 64 ? progress : null, cancel);
        var slots = new Slot[ids.Length + 1];
        slots[0] = new Slot(0, null, 0);
        for (int i = 0, next = 1; i < ids.Length; i++)
            slots[i + 1] = again.Contains(ids[i]) ? new Slot(ids[i], parts[next++], -1) : new Slot(ids[i], null, position[ids[i]]);
        return new Assembler(slots, before).Assemble(Basis(game, files, limits));
    }

    private static Task<Shared> SharedOf(GameSnapshot game, Dictionary<int, MapFile> files, AnalysisLimits limits) =>
        Task.Run(() => Shared.Of(game.Database.CommonEvents, game.Database.Troops, limits, id => Small(game, files, id, limits.ArrivalBytes), game.ManiacLoops,
                                 BattleLists.Of(game.Database)));

    private static Dictionary<int, MapFile> Files(GameSnapshot game)
    {
        var files = new Dictionary<int, MapFile>(game.MapFiles.Count);
        foreach (var maps in game.MapFiles.GroupBy(map => Path.GetDirectoryName(map.Value)!))
        {
            var stamps = LcfIO.Readable(() => Stamps(maps.Key)) ?? [];
            foreach (var (id, path) in maps) files[id] = new MapFile(path, stamps.GetValueOrDefault(Path.GetFileName(path), FileStamp.None));
        }
        return files;
    }

    private static Dictionary<string, FileStamp> Stamps(string folder)
    {
        var stamps = new Dictionary<string, FileStamp>(StringComparer.FromComparison(OnDisk.PathCase));
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
            if (file.Exists) stamps[file.Name] = new FileStamp(file.Length, file.LastWriteTimeUtc);
        return stamps;
    }

    private static Kept Basis(GameSnapshot game, Dictionary<int, MapFile> files, AnalysisLimits limits) =>
        new(files, game.Database.CommonEvents, game.Database.Troops, game.Encoding, game.Is2003, limits, game.ManiacLoops, BattleLists.Of(game.Database), []);

    private static Findings?[] Read(GameSnapshot game, int[] ids, bool common, Task<Shared> shared, Action<int, int>? progress, CancellationToken cancel)
    {
        var parts = new Findings?[ids.Length + 1];
        int done = 0;
        var each = Partitioner.Create(Enumerable.Range(0, parts.Length).Skip(common ? 0 : 1), EnumerablePartitionerOptions.NoBuffering);
        Parallel.ForEach(each, Workers.Options(cancel), () => (Maps: new MapReader(game), Tables: new Tables()),
            (i, _, own) =>
            {
                if (i == 0)
                {
                    parts[i] = Common(game.Encoding, game.Is2003, shared.Result, own.Tables);
                    return own;
                }
                Workers.Enter(cancel);
                try { parts[i] = Scanned(game, own.Maps, ids[i - 1], shared, own.Tables); }
                finally { Workers.Leave(); }
                int n = Interlocked.Increment(ref done);
                if (n % 64 == 0 || n == ids.Length) progress?.Invoke(n, ids.Length);
                return own;
            }, _ => { });
        return parts;
    }

    private static Findings Scanned(GameSnapshot game, MapReader maps, int id, Task<Shared> shared, Tables tables)
    {
        var map = LcfIO.Readable(() => maps.Read(id));
        var part = new Part(game.Encoding, game.Is2003, shared.Result, tables) { Failed = map == null };
        try { if (map != null) part.Scan(map); }
        catch (Exception ex) when (LcfIO.Failed(ex))
        {
            part.Failed = true;
        }
        return part.Finish(id);
    }

    private static Map? Small(GameSnapshot game, Dictionary<int, MapFile> files, int id, int most) =>
        files.TryGetValue(id, out var file) && file.Stamp.Exists && file.Stamp.Length <= most ? LcfIO.Readable(() => game.LoadMap(id)) : null;

    internal static GameIndex UsesIn(Encoding encoding, bool is2003, IEnumerable<Map> maps, params IEnumerable<EventCommand[]> lists)
    {
        var part = new Part(encoding, is2003, Shared.Of(new Dictionary<int, CommonEvent>(), null, AnalysisLimits.Current), new Tables());
        foreach (var map in maps) part.Uses(map);
        foreach (var commands in lists) part.Uses(commands, default);
        return new Assembler([new Slot(0, part.Finish(0), -1)], null).Assemble(null);
    }

    public static GameIndex Of(IEnumerable<Map> maps, IReadOnlyDictionary<int, CommonEvent> commonEvents, Encoding encoding, bool is2003, ReadOnlyMemory<byte>? troops,
                               GameIndex? beside = null)
    {
        var shared = Shared.Of(commonEvents, troops, AnalysisLimits.Current);
        var tables = new Tables();
        bool common = beside?._kept?.Holds(commonEvents, troops, encoding, is2003) != true;
        var slots = new List<Slot> { new(0, common ? Common(encoding, is2003, shared, tables) : new Part(encoding, is2003, shared, tables).Finish(0), -1) };
        foreach (var map in maps.OrderBy(m => m.Id))
        {
            var part = new Part(encoding, is2003, shared, tables);
            part.Scan(map);
            slots.Add(new Slot(map.Id, part.Finish(map.Id), -1));
        }
        var index = new Assembler([.. slots], null).Assemble(null);
        index._common = common;
        return index;
    }

    private static Findings Common(Encoding encoding, bool is2003, Shared shared, Tables tables)
    {
        var common = new Part(encoding, is2003, shared, tables);
        foreach (var ce in shared.Events.Values)
        {
            common.Name(0, ce.Id, ce.Name);
            if (ce.UsesSwitch) common.Add(common.Switches, ce.SwitchId, new CommandPlace(0, ce.Id, 0, -1), UseKind.PageCondition);
            common.Scan(ce.Commands, new CommandPlace(0, ce.Id, 0, -1), 0, 0, root: ce.Trigger is 3 or 4);
        }
        var battle = new Part(encoding, is2003, shared, new Tables(tables.Texts));
        foreach (var (troop, page, chunks, commands) in shared.BattlePages)
        {
            foreach (var need in LcfIO.Readable(() => TroopNeeds(chunks.Get(2), is2003).ToList()) ?? [])
                common.Add(need.Kind switch { NeedKind.Switch => common.Switches, NeedKind.Variable => common.Variables, _ => common.Actors },
                           need.Id, new CommandPlace(-1, troop, page, -1), UseKind.PageCondition, need.Op, need.Value);
            battle.Scan(commands, new CommandPlace(-1, troop, page, -1), 0, 0, root: false);
            common.Begin(commands);
            for (int line = 0; line < commands.Length; line++)
            {
                common.Land(line);
                common.Track(commands[line], new CommandPlace(-1, troop, page, line));
            }
        }
        common.BattleCalls.AddRange(battle.Calls.Select(call => call.Id));
        common.Take(battle);
        return common.Finish(0);
    }

    private static readonly (string Field, int Bit, NeedKind Kind, string? Value)[] TroopConditions =
    [
        ("switch_a_id", 0, NeedKind.Switch, null), ("switch_b_id", 1, NeedKind.Switch, null), ("variable_id", 2, NeedKind.Variable, "variable_value"),
        ("actor_id", 6, NeedKind.Actor, null), ("turn_actor_id", 8, NeedKind.Actor, null), ("command_actor_id", 9, NeedKind.Actor, null),
    ];

    internal static IEnumerable<Need> TroopNeeds(ChunkList troop, bool is2003) =>
        LcfIO.ReadItems(troop.Get(0x0B)).SelectMany(page => TroopNeeds(page.Value.Get(2), is2003));

    internal static IEnumerable<Need> TroopNeeds(ReadOnlyMemory<byte>? held, bool is2003)
    {
        if (held is not { } data) yield break;
        var condition = LcfIO.ReadStruct(data);
        var def = LcfSchema.Struct("TroopPageCondition");
        foreach (var (field, bit, kind, value) in TroopConditions)
            if (LcfValue.Bit(condition, def.Field("flags")!, bit))
                yield return new(kind, LcfValue.Int(condition, def.Field(field)!, is2003), (byte)(value == null ? 0 : 1),
                                 value == null ? int.MinValue : LcfValue.Int(condition, def.Field(value)!, is2003));
    }

    private readonly record struct MapFile(string Path, FileStamp Stamp);

    private sealed record Kept(Dictionary<int, MapFile> Files, IReadOnlyDictionary<int, CommonEvent> Events, ReadOnlyMemory<byte>? Troops,
                               Encoding Encoding, bool Is2003, AnalysisLimits Limits, bool ManiacLoops, BattleLists Lists, PartInfo[] Parts)
    {
        public bool Holds(IReadOnlyDictionary<int, CommonEvent> events, ReadOnlyMemory<byte>? troops, Encoding encoding, bool is2003) =>
            ReferenceEquals(Events, events) && SameBytes(Troops, troops) && Encoding.Equals(encoding) && Is2003 == is2003;

        private static bool SameBytes(ReadOnlyMemory<byte>? a, ReadOnlyMemory<byte>? b) => a.HasValue == b.HasValue && (!a.HasValue || a.Value.Equals(b!.Value));
    }

    public Dictionary<int, List<Use>> Table(DbSection section) =>
        section == DbSections.Switches ? Switches : section == DbSections.Variables ? Variables : section == DbSections.StringVariables ? Strings
        : section == DbSections.Items ? Items : section == DbSections.Actors ? Actors : section == DbSections.Skills ? Skills : section == DbSections.States ? States
        : section == DbSections.CommonEvents ? CommonEventCalls : [];

    public List<RangeUse> Ranges(DbSection section) =>
        section == DbSections.Switches ? SwitchRanges : section == DbSections.Variables ? VariableRanges : section == DbSections.StringVariables ? StringRanges : [];

    public IEnumerable<Use> Uses(DbSection section, int id)
    {
        if (Table(section).TryGetValue(id, out var list))
            foreach (var use in list) yield return use;
        foreach (var range in Ranges(section))
            if (id >= range.First && id <= range.Last) yield return new Use(range.At, range.Kind, range.Op, range.Value);
        if (section != DbSections.CommonEvents || !CommonEventNames.TryGetValue(id, out var names)) yield break;
        foreach (var use in names) yield return use;
    }

    public static long Hits(int low, int high, IEnumerable<Need> needs) =>
        Part.Hits(needs.Select(need => new Part.Draw(default, need.Id, low, high, need.Op, need.Value)));

    public CommandPlace? OnlySet(int variable)
    {
        static bool Sets(UseKind kind, byte op, int value) => kind == UseKind.Write && (op, value) != (0, 0);
        if (!Variables.TryGetValue(variable, out var uses)) return null;
        CommandPlace? only = null;
        foreach (var use in uses)
        {
            if (!Sets(use.Kind, use.Op, use.Value)) continue;
            if (only != null) return null;
            only = use.At;
        }
        return VariableRanges.Exists(range => Sets(range.Kind, range.Op, range.Value) && range.First <= variable && variable <= range.Last) ? null : only;
    }
}
