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
    public List<RangeUse> SwitchRanges { get; } = [];
    public List<RangeUse> VariableRanges { get; } = [];
    public List<RangeUse> StringRanges { get; } = [];
    public List<MapLink> Links { get; } = [];
    public List<CommandPlace> VariableLinks { get; } = [];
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

    private sealed record Shared(Dictionary<int, CommandWrites> Commons, CommandWrites Parallel, Switched[] Switched,
                                 HashSet<int> CallSelf, CommandWrites Every, IReadOnlyDictionary<int, CommonEvent> Events, Func<int, Map?> Arrive,
                                 AnalysisLimits Limits, bool ManiacLoops)
    {
        public static Shared Of(IReadOnlyDictionary<int, CommonEvent> events, AnalysisLimits limits, Func<int, Map?>? arrive = null, bool maniacLoops = false)
        {
            var (commons, parallel, switched) = CommandWrites.Summaries(events);
            var callSelf = commons.Where(c => c.Value.MapCalls.Any(call => call.Event == MapEvent.This)).Select(c => c.Key).ToHashSet();
            var every = new CommandWrites();
            every.Add(parallel);
            foreach (var (_, writes) in switched) every.Add(writes);
            return new Shared(commons, parallel, [.. switched.Select(item => new Switched([item.Switch], [item.Writes], item.Writes.MapCalls))], callSelf, every, events, arrive ?? (_ => null), limits, maniacLoops);
        }

        public readonly ConcurrentDictionary<int, CommandWrites?> Arrivals = new();

        public bool Transfers(int common) => Commons.TryGetValue(common, out var writes) && writes.Transfers;
        public bool ByVariables(int common) => Commons.TryGetValue(common, out var writes) && writes.ByVariables;
    }

    public static GameIndex Build(GameSnapshot game, Action<int, int>? progress = null, CancellationToken cancel = default)
    {
        var limits = AnalysisLimits.Current;
        var shared = Shared.Of(game.Database.CommonEvents, limits, id => Small(game, id, limits.ArrivalBytes), game.ManiacLoops);
        int[] ids = [.. game.MapFiles.Keys.Order()];
        var parts = Read(game, ids, true, shared, progress, cancel);
        var slots = new Slot[parts.Length];
        for (int i = 0; i < slots.Length; i++) slots[i] = new Slot(i == 0 ? 0 : ids[i - 1], parts[i], -1);
        return new Assembler(slots, null).Assemble(Basis(game, limits));
    }

    public static GameIndex Update(GameSnapshot game, GameIndex? before, IEnumerable<int> changed, Action<int, int>? progress = null, CancellationToken cancel = default)
    {
        var limits = AnalysisLimits.Current;
        var was = before?._kept;
        if (was == null || !was.Holds(game.Database.CommonEvents, game.Database.Troops, game.Encoding, game.Is2003) || !limits.Equals(was.Limits) || game.ManiacLoops != was.ManiacLoops)
            return Build(game, progress, cancel);
        var touched = new HashSet<int>(changed);
        foreach (var (id, path) in game.MapFiles)
            if (!was.Files.TryGetValue(id, out string? there) || there != path) touched.Add(id);
        foreach (int id in was.Files.Keys)
            if (!game.MapFiles.ContainsKey(id)) touched.Add(id);
        var again = new HashSet<int>();
        foreach (int id in touched)
            if (game.MapFiles.ContainsKey(id)) again.Add(id);
        foreach (var info in was.Parts)
            if (info.Arrived.Length > 0 && game.MapFiles.ContainsKey(info.Map) && info.Arrived.Any(touched.Contains)) again.Add(info.Map);
        if (again.Count * 4 > game.MapFiles.Count) return Build(game, progress, cancel);

        var shared = Shared.Of(game.Database.CommonEvents, limits, id => Small(game, id, limits.ArrivalBytes), game.ManiacLoops);
        var position = new Dictionary<int, int>();
        for (int i = 1; i < was.Parts.Length; i++) position[was.Parts[i].Map] = i;
        int[] ids = [.. game.MapFiles.Keys.Order()];
        var parts = Read(game, [.. ids.Where(again.Contains)], false, shared, again.Count > 64 ? progress : null, cancel);
        var slots = new Slot[ids.Length + 1];
        slots[0] = new Slot(0, null, 0);
        for (int i = 0, next = 1; i < ids.Length; i++)
            slots[i + 1] = again.Contains(ids[i]) ? new Slot(ids[i], parts[next++], -1) : new Slot(ids[i], null, position[ids[i]]);
        return new Assembler(slots, before).Assemble(Basis(game, limits));
    }

    private static Kept Basis(GameSnapshot game, AnalysisLimits limits) =>
        new(game.MapFiles, game.Database.CommonEvents, game.Database.Troops, game.Encoding, game.Is2003, limits, game.ManiacLoops, []);

    private static Part?[] Read(GameSnapshot game, int[] ids, bool common, Shared shared, Action<int, int>? progress, CancellationToken cancel)
    {
        var parts = new Part?[ids.Length + 1];
        int done = 0;
        Parallel.For(common ? 0 : 1, parts.Length, Workers.Options(cancel), () => (Maps: new MapReader(game), Texts: new TextPart.Collector()),
            (i, _, own) =>
            {
                if (i == 0)
                {
                    parts[i] = Common(game.Database.CommonEvents, game.Database.Troops, game.Encoding, game.Is2003, shared, own.Texts);
                    return own;
                }
                Workers.Enter(cancel);
                var part = parts[i] = new Part(game.Encoding, game.Is2003, shared, own.Texts);
                try { part.Scan(own.Maps.Read(ids[i - 1])); }
                catch (Exception ex) when (LcfIO.Failed(ex))
                {
                    part.Failed = true;
                }
                finally { Workers.Leave(); }
                part.Finish();
                int n = Interlocked.Increment(ref done);
                if (n % 64 == 0 || n == ids.Length) progress?.Invoke(n, ids.Length);
                return own;
            }, _ => { });
        return parts;
    }

    private static Map? Small(GameSnapshot game, int id, int most) =>
        LcfIO.Readable(() => game.MapFiles.TryGetValue(id, out string? path) && new FileInfo(path).Length <= most ? game.LoadMap(id) : null);

    internal static GameIndex UsesIn(Encoding encoding, bool is2003, IEnumerable<Map> maps, params IEnumerable<EventCommand[]> lists)
    {
        var part = new Part(encoding, is2003, Shared.Of(new Dictionary<int, CommonEvent>(), AnalysisLimits.Current), new TextPart.Collector());
        foreach (var map in maps) part.Uses(map);
        foreach (var commands in lists) part.Uses(commands, default);
        return new Assembler([new Slot(0, part, -1)], null).Assemble(null);
    }

    public static GameIndex Of(IEnumerable<Map> maps, IReadOnlyDictionary<int, CommonEvent> commonEvents, Encoding encoding, bool is2003, ReadOnlyMemory<byte>? troops,
                               GameIndex? beside = null)
    {
        var shared = Shared.Of(commonEvents, AnalysisLimits.Current);
        var texts = new TextPart.Collector();
        bool common = beside?._kept?.Holds(commonEvents, troops, encoding, is2003) != true;
        var slots = new List<Slot> { new(0, common ? Common(commonEvents, troops, encoding, is2003, shared, texts) : new Part(encoding, is2003, shared, texts), -1) };
        foreach (var map in maps.OrderBy(m => m.Id))
        {
            var part = new Part(encoding, is2003, shared, texts);
            part.Scan(map);
            part.Finish();
            slots.Add(new Slot(map.Id, part, -1));
        }
        var index = new Assembler([.. slots], null).Assemble(null);
        index._common = common;
        return index;
    }

    private static Part Common(IReadOnlyDictionary<int, CommonEvent> commonEvents, ReadOnlyMemory<byte>? troops, Encoding encoding, bool is2003, Shared shared,
                               TextPart.Collector texts)
    {
        var common = new Part(encoding, is2003, shared, texts);
        foreach (var ce in commonEvents.Values)
        {
            common.Name(0, ce.Id, ce.Name);
            if (ce.UsesSwitch) common.Add(common.Switches, ce.SwitchId, new CommandPlace(0, ce.Id, 0, -1), UseKind.PageCondition);
            common.Scan(ce.Commands, 0, ce.Id, 0, 0, 0, root: ce.Trigger is 3 or 4);
        }
        var battle = new Part(encoding, is2003, shared, texts);
        foreach (var (troop, fields) in LcfIO.Readable(() => LcfIO.ReadItems(troops)) ?? [])
            foreach (var (page, chunks) in LcfIO.Readable(() => LcfIO.ReadItems(fields.Get(0x0B))) ?? [])
            {
                var commands = EventCommand.ReadList(chunks.Get(0x0C));
                foreach (var need in LcfIO.Readable(() => TroopNeeds(chunks.Get(2), is2003).ToList()) ?? [])
                    common.Add(need.Kind switch { NeedKind.Switch => common.Switches, NeedKind.Variable => common.Variables, _ => common.Actors },
                               need.Id, new CommandPlace(-1, troop, page, -1), UseKind.PageCondition, need.Op, need.Value);
                battle.Scan(commands, -1, troop, page, 0, 0, root: false);
                common.Begin(commands);
                for (int line = 0; line < commands.Length; line++)
                {
                    common.Land(line);
                    common.Track(commands[line], new CommandPlace(-1, troop, page, line));
                }
            }
        common.BattleCalls.AddRange(battle.Calls.Select(call => call.Id));
        common.Take(battle);
        common.Finish();
        return common;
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

    private sealed record Kept(Dictionary<int, string> Files, IReadOnlyDictionary<int, CommonEvent> Events, ReadOnlyMemory<byte>? Troops,
                               Encoding Encoding, bool Is2003, AnalysisLimits Limits, bool ManiacLoops, PartInfo[] Parts)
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
